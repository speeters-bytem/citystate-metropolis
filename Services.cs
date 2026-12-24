using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ClaudeBridge
{
    // The Expand button and the funding slider of a service building's window
    static class Services
    {
        static readonly MethodInfo expansion = AccessTools.Method(typeof(Census), "GetExpansion");
        static readonly FieldInfo chosen = AccessTools.Field(typeof(Census), "expansionLot");

        public static void Expand(LotUnit lot, JObject command, double balance, bool mayBorrow, Dictionary<string, object> data, out string error)
        {
            if (!IsService(lot, out error)) return;
            if (lot.data.IsPrivateSchool()) { error = "A private school grows by itself when it is full."; return; }
            if (Census._ == null || expansion == null || chosen == null) { error = "This game version has no expansion the mod knows."; return; }
            object[] result = { lot, (byte)0, 0f, 0d };
            bool possible = (bool)expansion.Invoke(Census._, result);
            byte floors = (byte)result[1];
            double price = (double)result[3];
            float staffed = lot.data.jobs > 0 ? (float)lot.data.workers / lot.data.jobs : 1;
            data["floors"] = new[] { (int)lot.data.floorsReal, floors };
            data["capacity"] = new[] { Math.Round(lot.GetServiceExpectedCapacity(), 1), Math.Round((float)result[2], 1) };
            data["price"] = Math.Round(price);
            float cost = EstateUtils.ServiceCapacityPerWorker(lot.data.service) * Math.Max(lot.realtime.layoutYield, 0.01f);
            data["extraMonthly"] = Math.Round(((float)result[2] - lot.GetServiceExpectedCapacity()) / cost * EstateUtils.ServiceCostPerWorker(lot.data.service) * Budget._.WageIndex());
            data["staffed"] = Math.Round(staffed, 2);
            if (floors > EstateUtils.ServiceMaxFloors(lot.data.service)) { error = "It is already at its largest."; return; }
            double? limit = (double?)command["maxCost"];
            if (limit != null && price > limit) { error = "It costs " + Math.Round(price) + ", more than the maxCost of " + limit + "."; return; }
            if (!mayBorrow && price > balance) { error = "It costs " + Math.Round(price) + " and the balance is " + Math.Round(balance) + "."; return; }
            if (!possible) { error = "The game doesn't allow it: the building may still be under construction."; return; }
            if ((bool?)command["quote"] ?? false) return;
            chosen.SetValue(Census._, lot);
            Census._.ExpandServiceBuilding();
            if (lot.data.floorsReal != floors) error = "The game refused it.";
            else data["built"] = true;
        }

        // Funding changes the cost and the quality of one building in the same proportion
        public static void SetFunding(LotUnit lot, JObject command, Dictionary<string, object> data, out string error)
        {
            if (!IsService(lot, out error)) return;
            if (lot.data.IsPrivateSchool() && lot.data.privateSchoolMode != 2) { error = "The city pays only for vouchers: set_school with mode vouchers first."; return; }
            if (PowerWaterWaste.IsUtility(lot.estate)) { error = "Power, water and waste have no funding of their own."; return; }
            float low = 0, high = 100;
            if (Census._ != null && Census._.sliderBudget_S != null) { low = Census._.sliderBudget_S.minValue; high = Census._.sliderBudget_S.maxValue; }
            float percent = (float?)command["percent"] ?? -1;
            if (!(percent >= low && percent <= high)) { error = "percent must be " + low + " to " + high + "."; return; }
            byte was = lot.data.budget;
            data["was"] = (int)was;
            data["monthlyBefore"] = Math.Round(lot.data.GetServiceCost(lot.data.workers));
            lot.data.budget = (byte)Mathf.RoundToInt(percent);
            data["monthly"] = Math.Round(lot.data.GetServiceCost(lot.data.workers));
            if ((bool?)command["quote"] ?? false) { lot.data.budget = was; data["quote"] = 0; }
        }

        static readonly string[] schoolModes = { "taxed", "exempt", "vouchers" };
        public static string SchoolMode(LotUnit lot) => lot.data.IsPrivateSchool() ? schoolModes[Mathf.Clamp(lot.data.privateSchoolMode, 0, 2)] : null;

        // taxed: it pays taxes. exempt: it pays none and teaches better. vouchers: the city pays it, and a third of its places is for low incomes
        public static void SetSchool(LotUnit lot, JObject command, Dictionary<string, object> data, out string error)
        {
            if (!IsService(lot, out error)) return;
            if (!lot.data.IsPrivateSchool()) { error = "That is not a private school."; return; }
            int mode = Array.IndexOf(schoolModes, (string)command["mode"]);
            if (mode < 0) { error = "mode must be taxed, exempt or vouchers."; return; }
            short was = lot.data.privateSchoolMode;
            data["was"] = SchoolMode(lot);
            double before = Monthly();
            lot.data.privateSchoolMode = (short)mode;
            data["monthly"] = Math.Round(Monthly() - before); // What it does to the city's balance
            if ((bool?)command["quote"] ?? false) lot.data.privateSchoolMode = was;

            double Monthly() => (lot.data.privateSchoolMode == 0 ? LotUtils.PrivateSchoolTax(lot) + LotUtils.GetLandTax(lot) : 0) - lot.data.GetServiceCost(lot.data.workers);
        }

        // What a new building costs a month when all its jobs are filled
        public static double Monthly(int service, float jobs)
        {
            return (jobs * EstateUtils.ServiceCostPerWorker(service) + EstateUtils.ServiceCostLot(service)) * Budget._.WageIndex();
        }

        static bool IsService(LotUnit lot, out string error)
        {
            error = lot == null ? "No lot has its center within 5 m of that point." : lot.rci != RCI.S ? "That lot is not a service building." : null;
            return error == null;
        }
    }
}
