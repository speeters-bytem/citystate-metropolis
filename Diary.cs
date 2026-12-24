using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ClaudeBridge
{
    // What happened in the city, month by month, in diary-<city>.json beside the history: the yearly report looks there for causes.
    // The game doesn't say who did something. What went through the bridge is marked as the AI's, the rest is only "in the city"
    static class Diary
    {
        public class Entry { public int month, count = 1; public string what; public double? from, to; public bool ai; }

        const int Kept = 240;               // Months
        static readonly List<Entry> entries = new List<Entry>();
        static Dictionary<string, double> levels;           // Taxes and funding at the start of this month
        static readonly HashSet<string> touched = new HashSet<string>(); // Those of them the AI changed this month
        static string path;
        static int now;

        public static string FileName => path == null ? null : Path.GetFileName(path);

        public static void Load(string folder, string cityName, int month)
        {
            entries.Clear();
            touched.Clear();
            now = month;
            path = Path.Combine(folder, CityHistory.CityFile("diary", cityName));
            levels = Levels();
            if (!File.Exists(path)) return;
            // An older save goes on from its own month
            foreach (JToken one in (JArray)JObject.Parse(File.ReadAllText(path))["entries"])
                if ((int)one["month"] < month) entries.Add(one.ToObject<Entry>());
        }

        // Counted together within a month: "elementary school built", 3
        public static void Note(string what, bool ai, int count = 1)
        {
            if (path == null) return;
            Entry same = entries.LastOrDefault(one => one.month == now && one.what == what && one.ai == ai && one.from == null);
            if (same != null) same.count += count; else entries.Add(new Entry { month = now, what = what, ai = ai, count = count });
        }

        // An order that was carried out. Taxes and funding are compared at the end of the month, so that several steps give one line
        public static void Did(JObject command, Dictionary<string, object> data)
        {
            if (path == null || ((bool?)command["quote"] ?? false)) return;
            string type = (string)command["type"];
            switch (type)
            {
                case "set_tax": if (Enum.TryParse((string)command["estate"], out EstateType estate)) touched.Add(TaxOn(estate)); break;
                case "set_land_tax": touched.Add("land tax"); break;
                case "set_funding": touched.Add("funding"); break;
                case "add_road": Note("roads built", true); break;
                case "change_road": Note("roads changed", true); break;
                case "remove_road": Note("roads removed", true); break;
                case "zone": case "zone_row": Note("plots zoned", true); break;
                case "remove_lot": Note("buildings removed", true); break;
                case "expand_service": Note("services expanded", true); break;
                case "add_bus_line": Note("bus lines added", true); break;
                case "remove_bus_line": Note("bus lines removed", true); break;
                case "edit_lot": Note("plots changed", true); break;
                case "set_signals": case "set_lanes": case "set_roundabout": Note("crossings changed", true); break;
                case "add_park": case "add_plaza": case "add_pond": case "add_trees": case "add_props": Note("greenery added", true); break;
                case "remove_park": case "remove_plaza": case "remove_pond": case "remove_trees": case "remove_props": Note("greenery removed", true); break;
                case "swap_jobs": case "rethink_trips": Note(type == "swap_jobs" ? "job swaps" : "new routes for people", true); break;
                case "move_fund": Note("money moved to or from the fund", true); break;
                case "repay_loan": Note("loan repaid", true); break;
            }
        }

        public static void Built(LotUnit lot) => Note(Overview.Name(lot) + " built", false);
        public static void Removed(LotUnit lot) => Note(Overview.Name(lot) + " removed", false);

        // month: the one that begins
        public static void MonthStarted(int month, SGCodeMod mod)
        {
            if (path == null) return;
            Dictionary<string, double> next = Levels();
            entries.AddRange(Changes(levels ?? next, next, touched, now));
            if (FairPlay.settledMonth == now) entries.Add(new Entry { month = now, what = "fair play settlement", from = 0, to = FairPlay.settled });
            levels = next;
            touched.Clear();
            now = month;
            entries.RemoveAll(one => one.month <= month - Kept);
            Save(mod);
        }

        public static IEnumerable<Entry> Changes(Dictionary<string, double> before, Dictionary<string, double> after, ICollection<string> byAI, int month) =>
            after.Where(pair => before.TryGetValue(pair.Key, out double was) && Math.Abs(was - pair.Value) >= 0.05).Select(pair => new Entry
                { month = month, what = pair.Key, from = before[pair.Key], to = pair.Value, ai = byAI.Contains(pair.Key) || pair.Key.EndsWith(" funding") && byAI.Contains("funding") }).ToList();

        // Those of the months from up to and including to
        public static List<Entry> Between(int from, int to) => entries.Where(one => one.month >= from && one.month <= to).ToList();

        static string TaxOn(EstateType estate) => "tax on " + Overview.Name(estate);

        // "tax on basic shops 16% to 19%", "elementary school built x3"
        public static string Told(Entry one)
        {
            string N(double? value) => value.Value.ToString("#,0.##", System.Globalization.CultureInfo.InvariantCulture) + (one.what.StartsWith("tax ") || one.what.EndsWith(" funding") ? "%" : "");
            return one.what + (one.from != null ? " " + N(one.from) + " to " + N(one.to) : one.count > 1 ? " x" + one.count.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture) : "") + (one.ai ? " (by the AI)" : "");
        }

        static Dictionary<string, double> Levels()
        {
            Dictionary<string, double> all = new Dictionary<string, double> { ["land tax"] = Math.Round(Budget._.landTax, 2) };
            foreach (Estate estate in World._.estateManager.estates)
                if (Overview.Name(estate.estate) != null) all[TaxOn(estate.estate)] = Math.Round(estate.taxRate, 2);
            foreach (var kind in City.Lots().Where(lot => lot.rci == RCI.S && lot.data.state == LotState.Built && !lot.data.IsPrivateSchool()).GroupBy(lot => Overview.Name(lot)))
                all[kind.Key + " funding"] = Math.Round(kind.Average(lot => (double)lot.data.budget), 1);
            return all;
        }

        public static void Save(SGCodeMod mod)
        {
            if (path != null) BridgeFiles.Write(path, new { protocol = 1, entries = entries.Select(one => new Entry { month = one.month, count = one.count, what = one.what, from = one.from, to = one.to, ai = one.ai }).ToArray() }, mod);
        }
    }
}
