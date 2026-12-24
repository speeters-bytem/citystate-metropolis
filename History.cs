using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ClaudeBridge
{
    // The main figures of the city at the end of every month, in one small file per city that outlives the game: history-<city>.json
    static class CityHistory
    {
        const int Kept = 1200;              // Months: a hundred years
        static readonly EstateType[] groups = { EstateType.LC, EstateType.MC, EstateType.UC, EstateType.BR, EstateType.AR, EstateType.BO, EstateType.AO, EstateType.BI, EstateType.AI };

        static readonly List<int> months = new List<int>();
        static readonly List<Dictionary<string, double?>> rows = new List<Dictionary<string, double?>>(); // Never changed once added: the file is written on another thread
        static string path;

        public static string FileName => path == null ? null : Path.GetFileName(path);

        public static string CityFile(string kind, string cityName)
        {
            string name = new string((cityName ?? "").Where(char.IsLetterOrDigit).ToArray());
            return kind + "-" + (name == "" ? "city" : name) + ".json";
        }

        // An older save goes on from its own month. What the file has beyond that is kept in a copy
        public static void Load(string folder, string cityName, int month)
        {
            months.Clear();
            rows.Clear();
            path = Path.Combine(folder, CityFile("history", cityName));
            if (!File.Exists(path)) return;
            JObject file = JObject.Parse(File.ReadAllText(path));
            string[] fields = file["fields"].ToObject<string[]>();
            int[] was = file["months"].ToObject<int[]>();
            double?[][] values = file["values"].ToObject<double?[][]>();
            int count = Math.Min(was.Length, values.Length);
            for (int i = 0; i < count; i++)
            {
                if (was[i] >= month || values[i].Length != fields.Length) continue;
                months.Add(was[i]);
                rows.Add(fields.Select((field, k) => (field, value: values[i][k])).ToDictionary(pair => pair.field, pair => pair.value));
            }
            if (count > 0 && was[count - 1] >= month) File.Copy(path, path.Substring(0, path.Length - 5) + "-until-" + was[count - 1] + ".json", true);
        }

        // month: the one that ended
        public static void Record(int month, SGCodeMod mod)
        {
            TipFacts facts = Overview.Read();
            if (facts.ready) Add(month, Figures(facts), mod);
        }

        public static void Add(int month, Dictionary<string, double?> row, SGCodeMod mod)
        {
            if (path == null || months.Count > 0 && months[months.Count - 1] >= month) return;
            months.Add(month);
            rows.Add(row);
            int old = months.Count(one => one <= month - Kept);
            months.RemoveRange(0, old);
            rows.RemoveRange(0, old);
            int[] monthsNow = months.ToArray();
            Dictionary<string, double?>[] rowsNow = rows.ToArray();
            string[] fields = rowsNow.SelectMany(one => one.Keys).Distinct().ToArray(); // A newer version may add some
            BridgeFiles.Write(path, new { protocol = 1, month, fields, months = monthsNow, values = rowsNow.Select(one => fields.Select(field => one.TryGetValue(field, out double? value) ? value : null).ToArray()) }, mod);
        }

        // The oldest known value of the last months, with the month at the start of which it was taken
        public static (int month, double value)? Before(string field, int now, int within)
        {
            for (int i = 0; i < months.Count; i++)
                if (months[i] + 1 >= now - within && months[i] + 1 < now && rows[i].TryGetValue(field, out double? value) && value != null) return (months[i] + 1, value.Value);
            return null;
        }

        // The known values of the last months, the oldest first
        public static List<(int month, double value)> Series(string field, int count)
        {
            List<(int month, double value)> points = new List<(int month, double value)>();
            for (int i = 0; i < months.Count; i++)
                if (months[i] > months[months.Count - 1] - count && rows[i].TryGetValue(field, out double? value) && value != null) points.Add((months[i], value.Value));
            return points;
        }

        // The newest known value
        public static double? Now(string field)
        {
            for (int i = rows.Count - 1; i >= 0; i--)
                if (rows[i].TryGetValue(field, out double? value) && value != null) return value;
            return null;
        }

        // All figures at the end of the month that is closest to this one, within a year after it
        public static (int month, Dictionary<string, double?> row)? At(int month)
        {
            int i = months.FindIndex(one => one >= month);
            return i < 0 || months[i] > month + 12 ? ((int, Dictionary<string, double?>)?)null : (months[i], rows[i]);
        }

        static Dictionary<string, double?> Figures(TipFacts facts)
        {
            World world = World._;
            Economy economy = world.economy;
            Budget budget = Budget._;
            Dictionary<string, double?> row = new Dictionary<string, double?>();
            void Put(string field, double? value, int digits = 1) => row[field] = value == null || double.IsNaN(value.Value) || double.IsInfinity(value.Value) ? (double?)null : Math.Round(value.Value, digits);

            Put("population", world.population); Put("workforce", world.activeWorkforce); Put("jobs", world.businessJobs); Put("unemployment", economy.unemployment, 2);
            Put("balance", budget.balance, 0); Put("monthly", budget.monthlyCashFlow, 0); Put("taxes", budget.totalTaxRevenue, 0); Put("expenses", budget.totalExpenses, 0); Put("debt", budget.debtTotal, 0); Put("landTax", budget.landTax);
            Put("demandHomes", economy.residentialDemand, 0); Put("demandBusiness", economy.commercialDemand, 0); Put("demandIndustry", economy.industrialDemand, 0);
            foreach (Indicator score in new[] { Indicator.QoL, Indicator.LandValue, Indicator.Traffic, Indicator.Commute, Indicator.Health, Indicator.Education, Indicator.Employment, Indicator.Productivity, Indicator.Security, Indicator.Pollution, Indicator.Wealth })
                Put("score" + score, World.GetIndicator(score));
            Put("power", MainInterface._.powerLoad, 3); Put("water", MainInterface._.waterLoad, 3); Put("waste", MainInterface._.wasteLoad, 3);
            Put("metresToWork", facts.metresToWork, 0); Put("jammedRoads", facts.jammed); Put("busyRoads", facts.busy);
            Put("buildings", facts.buildings); Put("emptyBuildings", facts.empty.Count);
            Put("fullestService", facts.services.Count == 0 ? (double?)null : facts.services.Max(one => one.load), 3);
            Put("stars", facts.stars);
            foreach (Estate estate in world.estateManager.estates.Where(estate => groups.Contains(estate.estate)))
            {
                Put("people" + estate.estate, estate.population); // Residents of a home group, workers of a business group
                Put("tax" + estate.estate, estate.taxRate);
            }
            return row;
        }
    }
}
