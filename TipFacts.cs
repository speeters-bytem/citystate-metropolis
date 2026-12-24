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

        public static string Name(EstateType estate) => kinds.TryGetValue(estate, out string name) ? name : null;
        public static string Name(LotUnit lot) => singles.TryGetValue(lot.estate, out string name) ? name : services.TryGetValue((ServiceType)lot.data.service, out name) ? name
            : lot.estate == EstateType.POW ? plants[0] : lot.estate == EstateType.WAT ? plants[1] : lot.estate == EstateType.WAS ? plants[2] : "building";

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

        // As the game's Expand button, which plants have too: one step higher, as long as this kind may get that high
        static void CanGrow(LotUnit lot, DetailFacts.Place place)
        {
            LotData data = lot.data;
            int floors = EstateUtils.NextFloors(lot.estate, data.floorsReal);
            if (floors > EstateUtils.ServiceMaxFloors(data.service)) return;
            place.more = lot.GetServiceCapacityAt(floors) - lot.GetServiceExpectedCapacity();
            place.price = lot.ConstructionPrice(floors) - lot.ConstructionPrice(data.floorsReal);
            place.monthly = place.more / (EstateUtils.ServiceCapacityPerWorker(data.service) * Math.Max(lot.realtime.layoutYield, 0.01f)) * EstateUtils.ServiceCostPerWorker(data.service) * Budget._.WageIndex();
        }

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
                        CanGrow(lot, place);
                        facts.services.Add(place);
                    }
                    else if (plant >= 0 && plant < facts.utilities.Count) { place.kind = plants[plant]; CanGrow(lot, place); facts.utilities[plant].plants.Add(place); }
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

        // ---------------------------------------------------------------- The short summary

        const float Near = 150;

        public static string Short(float[] at, bool fairPlay)
        {
            World world = World._;
            int month = world.totalMonths;
            SummaryFacts facts = new SummaryFacts { month = month, day = world.day, population = world.population, tip = Read(), landTax = Budget._.landTax, fairPlay = fairPlay, at = at };
            if (facts.tip.ready) facts.tips = ClaudeBridge.Tips.Make(facts.tip);
            foreach (Indicator score in new[] { Indicator.QoL, Indicator.LandValue, Indicator.Traffic, Indicator.Commute, Indicator.Health, Indicator.Education, Indicator.Employment, Indicator.Productivity, Indicator.Security, Indicator.Pollution, Indicator.Wealth })
                facts.scores.Add((score == Indicator.QoL ? "quality of life" : score == Indicator.LandValue ? "land value" : score == Indicator.Pollution ? "clean air" : score.ToString().ToLowerInvariant(), World.GetIndicator(score)));
            foreach (Estate estate in world.estateManager.estates)
            {
                if (!kinds.TryGetValue(estate.estate, out string kind)) continue;
                facts.demand.Add((kind, estate.demand));
                facts.taxes.Add((kind, estate.taxRate));
                if (estate.rci == RCI.R) facts.incomes.Add((kind.Replace(" homes", ""), estate.population));
            }
            facts.warnings = City.Try("warnings for the summary", () => Standstill.Warnings().Concat(Traffic.Warnings()).ToList(), facts.warnings);
            foreach ((string field, string name, double now) in new[] { ("population", "residents", world.population), ("monthly", "monthly result", facts.tip.monthly), ("scoreTraffic", "traffic score", (double)facts.tip.traffic), ("unemployment", "unemployment", facts.tip.unemployment), ("peopleUC", "high incomes", world.estateManager.Get(EstateType.UC).population) })
                if (CityHistory.Before(field, month, Months) is (int since, double was)) { facts.year.Add((name, was, now)); facts.yearMonths = Math.Max(facts.yearMonths, month - since); }
            facts.happened = Diary.Between(month - Months, month).AsEnumerable().Reverse().Select(one => "month " + one.month + " " + Diary.Told(one)).ToList();
            if (at != null) facts.near = City.Try("what is near", () => Around(at), facts.near);
            return Summary.Make(facts);
        }

        static List<string> Around(float[] at)
        {
            Vector3 point = new Vector3(at[0], 0, at[1]);
            List<string> lines = new List<string>();
            List<LotUnit> here = City.Lots().Where(lot => Utils.Distance2D(lot.data.center, point) <= Near).ToList();
            lines.Add(here.Count == 0 ? "no buildings within " + Near + " m" : "within " + Near + " m: " + string.Join(", ", here.GroupBy(lot => lot.data.IsAbandoned() ? "empty " + Name(lot) : lot.data.IsEmpty() ? "vacant plot" : Name(lot)).OrderByDescending(group => group.Count()).Select(group => group.Count() + " x " + group.Key)));
            List<LotUnit> homes = here.Where(lot => lot.rci == RCI.R && lot.data.residents > 0).ToList(), work = here.Where(lot => lot.data.workers > 0).ToList();
            if (homes.Count > 0) lines.Add(homes.Sum(lot => lot.data.residents).ToString("#,0", CultureInfo.InvariantCulture) + " residents, wealth " + Math.Round(homes.Average(lot => (double)lot.realtime.wealth)) + ", quality of life " + Math.Round(homes.Average(lot => (double)lot.realtime.qualityOfLife)));
            if (work.Count > 0) lines.Add(work.Sum(lot => lot.data.workers).ToString("#,0", CultureInfo.InvariantCulture) + " jobs filled of " + here.Sum(lot => lot.data.jobs).ToString("#,0", CultureInfo.InvariantCulture));
            List<(float metres, SGModEdit.Road road, Vector3 middle)> roads = new List<(float, SGModEdit.Road, Vector3)>();
            for (int i = 0; i < SGModEdit.RoadSlots; i++)
                if (SGModEdit.TryGetRoad(i, out SGModEdit.Road road)) { Vector3 middle = SGModEdit.PointOn(road, 0.5f); roads.Add((Utils.Distance2D(middle, point), road, middle)); }
            foreach ((float metres, SGModEdit.Road road, Vector3 middle) in roads.OrderBy(one => one.metres).Take(3))
                lines.Add("road of " + road.width + " m wide, " + Math.Round(road.length) + " m long, at x " + Math.Round(middle.x) + ", z " + Math.Round(middle.z));
            return lines;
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
