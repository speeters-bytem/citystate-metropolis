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

        // One of them, for a row in the details
        static readonly Dictionary<EstateType, string> singles = kinds.ToDictionary(pair => pair.Key, pair => pair.Value.EndsWith("factories") ? pair.Value.Replace("factories", "factory") : pair.Value.TrimEnd('s'));
        static readonly string[] plants = { "power plant", "water pump", "waste site" };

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
                (double metres, int count) = ToWork(home);
                all += metres;
                drivers += count;
            }
            return drivers == 0 ? (float?)null : (float)(all / drivers);
        }

        static (double metres, int drivers) ToWork(LotUnit home)
        {
            double all = 0;
            int drivers = 0;
            if (home.rci == RCI.R && home.data.households != null)
                foreach (LotHousehold household in home.data.households)
                {
                    if (household.members == 0 || household.commute != (byte)Commute.Car || household.workLotIndex < 0 || household.GetWorkingMembers(household.members) == 0) continue;
                    LotUnit work = LotManager._.GetLot(household.workLotIndex);
                    if (work == null || work.data == null) continue;
                    all += Utils.Distance2D(home.data.center, work.data.center);
                    drivers++;
                }
            return (all, drivers);
        }

        // ---------------------------------------------------------------- The details of one tip

        public static List<Detail> Details(string tip) => ClaudeBridge.Details.Make(tip, ReadDetails(tip));

        static DetailFacts ReadDetails(string tip)
        {
            DetailFacts facts = new DetailFacts { tip = Read(), taxes = Budget._.totalTaxRevenue, landTax = Budget._.landTaxIncome, expenses = Budget._.totalExpenses, roads = Budget._.roadsUpkeep, parks = Budget._.parksUpkeep };
            if (tip == "money" || tip == "utilities") facts.utilities = City.Try("utilities for the details", Utilities.ForDetails, facts.utilities);
            if (tip == "traffic") facts.roadsToLookAt = City.Try("roads for the details", Traffic.ForDetails, facts.roadsToLookAt);
            if (tip == "star") facts.goals = City.Try("goals for the details", Milestones.ForDetails, facts.goals);
            if (tip == "work" || tip == "empty")
                foreach (Estate estate in World._.estateManager.estates)
                    if (estate.rci != RCI.R && kinds.TryGetValue(estate.estate, out string wanted)) facts.wanted.Add(new DetailFacts.Wanted { kind = wanted, demand = estate.demand, tax = estate.taxRate });
            foreach (LotUnit lot in City.Lots())
            {
                LotData data = lot.data;
                DetailFacts.Place place = new DetailFacts.Place { workers = data.workers, jobs = data.jobs, at = new[] { data.center.x, data.center.z } };
                if (lot.rci == RCI.S)
                {
                    if (data.state != LotState.Built) continue;
                    place.used = data.residents;
                    place.capacity = lot.GetServiceCapacity();
                    place.load = place.capacity > 0 ? place.used / place.capacity : 0;
                    place.cost = (int)data.GetServiceCost(data.workers);
                    place.funding = data.budget;
                    if (lot.estate == EstateType.EDU) place.context = lot.realtime.socioEconomic;
                    int plant = lot.estate == EstateType.POW ? 0 : lot.estate == EstateType.WAT ? 1 : lot.estate == EstateType.WAS ? 2 : -1;
                    if (services.TryGetValue((ServiceType)data.service, out place.kind))
                    {
                        // As the game's Expand button: one step higher, as long as this kind may get that high
                        int floors = EstateUtils.NextFloors(lot.estate, data.floorsReal);
                        if (floors <= EstateUtils.ServiceMaxFloors(data.service))
                        {
                            place.more = lot.GetServiceCapacityAt(floors) - lot.GetServiceExpectedCapacity();
                            place.price = lot.ConstructionPrice(floors) - lot.ConstructionPrice(data.floorsReal);
                        }
                        facts.services.Add(place);
                    }
                    else if (plant >= 0 && plant < facts.utilities.Count) { place.kind = plants[plant]; facts.utilities[plant].plants.Add(place); }
                    continue;
                }
                if (!kinds.TryGetValue(lot.estate, out string kind)) continue;
                place.kind = singles[lot.estate];
                if (data.IsAbandoned())
                {
                    place.kind = kind;
                    place.why = data.state.ToString().Replace("Abandoned", "");
                    place.amount = data.xSize * data.zSize * data.floorsReal;
                    facts.empty.Add(place);
                }
                else if (lot.rci != RCI.R) { if (data.state == LotState.Built) facts.businesses.Add(place); }
                else if (tip == "distance")
                {
                    (double metres, int drivers) = ToWork(lot);
                    if (drivers == 0) continue;
                    place.amount = (float)(metres / drivers);
                    place.used = drivers;
                    facts.homes.Add(place);
                }
            }
            return facts;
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
