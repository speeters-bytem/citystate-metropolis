using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace ClaudeBridge
{
    // Reads the numbers for the overview from the game. Not every frame: it looks at all lots and households
    static class Overview
    {
        const int Months = 12;              // The way to work is compared with the oldest one in this time
        static int distanceMonth = -1;      // The way to work is counted once a month: it goes through all households
        static float? distance;
        static readonly Dictionary<EstateType, string> kinds = new Dictionary<EstateType, string>
        {
            [EstateType.LC] = "low income homes", [EstateType.MC] = "middle income homes", [EstateType.UC] = "high income homes", [EstateType.BR] = "basic shops", [EstateType.AR] = "advanced shops",
            [EstateType.BO] = "basic offices", [EstateType.AO] = "advanced offices", [EstateType.BI] = "basic factories", [EstateType.AI] = "advanced factories"
        };
        static readonly Dictionary<ServiceType, string> services = new Dictionary<ServiceType, string>
        {
            [ServiceType.Elementary] = "elementary school", [ServiceType.HighSchool] = "high school", [ServiceType.University] = "university", [ServiceType.Hospital] = "hospital", [ServiceType.Police] = "police station"
        };

        public static void Reset() => distanceMonth = -1;

        public static List<Tip> Tips()
        {
            TipFacts facts = Read();
            return facts.ready ? ClaudeBridge.Tips.Make(facts) : new List<Tip>();
        }

        // A straight line from home to work, one for each household that drives, as swap_jobs reports it
        static float? MetresToWork()
        {
            double all = 0;
            int drivers = 0;
            foreach (LotUnit home in City.Lots())
            {
                if (home.rci != RCI.R || home.data.households == null) continue;
                foreach (LotHousehold household in home.data.households)
                {
                    if (household.members == 0 || household.commute != (byte)Commute.Car || household.workLotIndex < 0 || household.GetWorkingMembers(household.members) == 0) continue;
                    LotUnit work = LotManager._.GetLot(household.workLotIndex);
                    if (work == null || work.data == null) continue;
                    all += Utils.Distance2D(home.data.center, work.data.center);
                    drivers++;
                }
            }
            return drivers == 0 ? (float?)null : (float)(all / drivers);
        }

        public static TipFacts Read()
        {
            World world = World._;
            TipFacts facts = new TipFacts
            {
                unemployment = world.economy.unemployment, balance = Budget._.balance, monthly = Budget._.monthlyCashFlow, traffic = World.GetIndicator(Indicator.Traffic)
            };
            bool homes = false;
            foreach (LotUnit lot in City.Lots())
            {
                LotData data = lot.data;
                if (lot.rci == RCI.S)
                {
                    if (data.state != LotState.Built || !services.TryGetValue((ServiceType)data.service, out string service)) continue;
                    float capacity = lot.GetServiceCapacity();
                    if (capacity > 0) facts.services.Add((service, data.residents / capacity, new[] { data.center.x, data.center.z }));
                    continue;
                }
                if (!kinds.TryGetValue(lot.estate, out string kind)) continue;
                homes |= data.residents > 0;
                if (data.IsAbandoned()) facts.empty.Add((kind, data.state.ToString().Replace("Abandoned", "")));
                if (data.IsAbandoned() || data.state == LotState.Built || data.state == LotState.Upgrading) facts.buildings++;
            }
            facts.ready = world.population > 0 || !homes;
            facts.utilities = City.Try("utilities for the overview", Utilities.ForOverview, facts.utilities);
            City.Try("roads for the overview", () => { Traffic.ForOverview(facts); return true; });
            if (distanceMonth != world.totalMonths) { distanceMonth = world.totalMonths; distance = City.Try("distance to work", MetresToWork); }
            facts.metresToWork = distance;
            if (CityHistory.Before("metresToWork", world.totalMonths, Months) is (int month, double metres)) { facts.metresBefore = (float)metres; facts.monthsBetween = world.totalMonths - month; }
            City.Try("goals for the overview", () => { Milestones.ForOverview(facts); return true; });
            return facts;
        }
    }
}
