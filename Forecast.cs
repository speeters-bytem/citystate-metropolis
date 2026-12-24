using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Looking ahead with the game's own formulas: what a tax change does, and when power, water or waste runs out.
// Nothing here changes the city.
namespace ClaudeBridge
{
    static class Taxes
    {
        // From LotUtils.UpdateBusinessProductivity: tax is half of the cost score, which is 30% of the workforce score, which is 70% of productivity
        const float TaxInProductivity = 0.5f * 0.3f * 0.7f;
        const float ScorePerPoint = 100f / Budget.TaxRateLeavingNoIncome;

        // Taxable income a month per group. One point of tax brings in 1% of it
        public static double[] Bases()
        {
            double[] bases = new double[World._.estateManager.estates.Length];
            foreach (LotUnit lot in Lots()) bases[(int)lot.estate] += Base(lot, lot.realtime.productivity);
            foreach (LotUnit school in TaxedSchools()) bases[(int)EstateType.AR] += LotUtils.GetTaxPerPoint(school, school.data.workers * EstateUtils.IncomePerOccupant(school.estate)) * 100;
            return bases;
        }

        // Private schools that pay taxes do so at the rate of the high income shops
        static IEnumerable<LotUnit> TaxedSchools() => City.Lots().Where(lot => lot.data.IsPrivateSchool() && lot.data.privateSchoolMode == 0 && lot.data.state == LotState.Built);

        static bool PaysLandTax(LotUnit lot) => lot.data.residents + lot.data.workers > 0;

        // Since 2.0 a lot feels the land tax as extra points of its own rate: what it pays above the usual land tax, in points of its taxable income
        static float LandPoints(LotUnit lot, float land)
        {
            double point = Base(lot, lot.realtime.productivity) / 100;
            return point > 0 ? (float)((land - Budget.LandTaxDefault) * lot.realtime.lotTiles / point) : 0;
        }

        public static void ForecastLand(float land, Dictionary<string, object> data) => Forecast(null, 0, land, data);
        public static void Forecast(Estate changed, float rate, Dictionary<string, object> data) => Forecast(changed, rate, Budget._.landTax, data);

        // monthly: at once. monthlyLater: once productivity has followed, with the same residents and jobs
        static void Forecast(Estate changed, float rate, float land, Dictionary<string, object> data)
        {
            Estate[] estates = World._.estateManager.estates;
            float landBefore = Budget._.landTax;
            // How many points more every lot feels
            float Points(LotUnit lot)
            {
                float own = estates[(int)lot.estate].taxRate, then = changed != null && lot.estate == changed.estate ? rate : own;
                return Mathf.Max(0, then + LandPoints(lot, land)) - Mathf.Max(0, own + LandPoints(lot, landBefore));
            }
            Dictionary<int, float> gains = new Dictionary<int, float>(); // Productivity per workplace
            List<LotUnit> lots = Lots().ToList();
            double at_once = 0, before = 0, later = 0;
            foreach (LotUnit lot in lots)
            {
                if (lot.rci == RCI.R) continue;
                float gain = 0;
                float points = lot.data.workers > 0 ? Points(lot) : 0;
                if (points != 0)
                {
                    gain = -points * ScorePerPoint * TaxInProductivity * lot.realtime.laborSupply / 100 * lot.realtime.utilityMultiplier;
                    gains[lot.data.lotIndex] = gain;
                }
                Add(lot, gain);
            }

            double residents = 0, wealth = 0, upBefore = 0, upAfter = 0;
            foreach (LotUnit lot in lots)
            {
                if (lot.rci != RCI.R) continue;
                float gain = 0, employerPoints = 0;
                int working = 0, employed = 0;
                float own = Points(lot);
                foreach (LotHousehold household in lot.data.households ?? new LotHousehold[0])
                {
                    int members = household.GetWorkingMembers(household.members);
                    working += members;
                    if (members <= 0 || household.workLotIndex < 0) continue;
                    LotUnit work = LotManager._.GetLot(household.workLotIndex);
                    if (work == null) continue;
                    employed += members;
                    if (gains.TryGetValue(household.workLotIndex, out float more)) gain += more * members;
                    // The game takes the residents' own rate for who works in a service
                    employerPoints += (work.rci == RCI.S ? own : Points(work)) * members;
                }
                gain = working > 0 ? gain / working : 0;
                employerPoints = employed > 0 ? employerPoints / employed : own;
                Add(lot, gain);

                // Wealth as in LotUtils.GetResidentialIncomeData; the change in healthcare costs is left out
                float gross = lot.realtime.productivity, score = lot.realtime.tax;
                float newScore = score - ScorePerPoint * (own * 0.6f + employerPoints * 0.4f);
                float now = lot.realtime.wealth;
                float then = Mathf.Max(0, now + 0.7f * (0.6f * gain + (gross + gain) * (newScore - 60) / 100 - gross * (score - 60) / 100));
                int people = lot.data.residents;
                residents += people;
                wealth += (then - now) * people;
                upBefore += Above(now) * people;
                upAfter += Above(then) * people;
            }

            foreach (LotUnit school in TaxedSchools())
            {
                if (changed != null && changed.estate == EstateType.AR) at_once += LotUtils.PrivateSchoolTax(school) / Math.Max(changed.taxRate, 0.01f) * (rate - changed.taxRate);
                if (PaysLandTax(school)) at_once += (land - landBefore) * school.realtime.lotTiles;
            }

            data["monthly"] = Math.Round(at_once);
            data["monthlyLater"] = Math.Round(later - before);
            data["balanceAfter"] = Math.Round(Budget._.monthlyCashFlow + at_once);
            if (residents > 0)
            {
                data["wealth"] = Math.Round(wealth / residents, 2);
                data["middleAndHigh"] = new[] { Math.Round(100 * upBefore / residents, 1), Math.Round(100 * upAfter / residents, 1) };
            }
            if (changed != null && (changed.rci == RCI.C || changed.rci == RCI.O || changed.rci == RCI.I))
            {
                // Economy.ComputeAndAddBusinessDemand: the jobs a group wants follow its investment
                float was = Economy.SectorInvestment(changed.estate), old = changed.taxRate;
                changed.taxRate = rate;
                float will = Economy.SectorInvestment(changed.estate);
                changed.taxRate = old;
                data["jobsWanted"] = Math.Round((changed.population + changed.demand) * (will / was - 1));
            }

            void Add(LotUnit lot, float gain)
            {
                double now = Base(lot, lot.realtime.productivity), then = Base(lot, Mathf.Max(0, lot.realtime.productivity + gain));
                float tax = estates[(int)lot.estate].taxRate, newTax = changed != null && lot.estate == changed.estate ? rate : tax;
                double plots = PaysLandTax(lot) ? (land - landBefore) * lot.realtime.lotTiles : 0;
                at_once += now * (newTax - tax) / 100 + plots;
                before += now * tax / 100;
                later += then * newTax / 100 + plots;
            }
        }

        // LotUtils.GetTaxPerPoint for all 100 points; the bonus for large businesses cancels out in it
        static double Base(LotUnit lot, float productivity)
        {
            double income = EstateUtils.IncomePerOccupant(lot.estate) * productivity / 100 * 0.95;
            if (lot.rci == RCI.R) return lot.data.residents * income * EstateUtils.TaxableShare(lot.estate);
            return lot.data.workers * income * lot.realtime.workforceGDPmultiplier * lot.realtime.workforceTaxableShare;
        }

        static float Above(float wealth)
        {
            Economy.GetWealthClassShares(wealth, out float _, out float _, out float middle, out float upper);
            return middle + upper;
        }

        static IEnumerable<LotUnit> Lots() => City.Lots().Where(lot => lot.rci != RCI.S && lot.data.state != LotState.Provisional);
    }

    // The game stops all new building when power or water is over its capacity, and empties buildings above 102%
    static class Utilities
    {
        const int Months = 6;           // Growth is measured over this many months
        const float Early = 0.9f;       // Load that is worth a warning
        const float MonthsAhead = 6;

        static readonly string[] names = { "Power", "Water", "Waste" };
        static readonly Queue<KeyValuePair<int, Vector3>> history = new Queue<KeyValuePair<int, Vector3>>();
        static readonly int[] announced = new int[3];

        public static void Reset()
        {
            history.Clear();
            Array.Clear(announced, 0, announced.Length);
        }

        public static void MonthStarted(int month)
        {
            history.Enqueue(new KeyValuePair<int, Vector3>(month, Used()));
            while (history.Count > Months + 1) history.Dequeue();
        }

        static Vector3 Used() => new Vector3(PowerWaterWaste.power_Consumption, PowerWaterWaste.water_Consumption, PowerWaterWaste.waste_Consumption);
        static Vector3 Capacity() => new Vector3(PowerWaterWaste.power_Capacity, PowerWaterWaste.water_Capacity, PowerWaterWaste.waste_Capacity);

        // The use still to come: jobs that aren't filled yet, and empty lots with their smallest building
        static Vector3 Coming()
        {
            Vector3 coming = Vector3.zero;
            foreach (LotUnit lot in City.Lots())
            {
                if (lot.data.state == LotState.Vacant && lot.rci != RCI.S)
                {
                    EstateType[] allowed = EstateUtils.GetAllowedEstates(lot.rci, lot.data.booleans);
                    if (allowed.Length == 0) continue;
                    EstateUtils.ZoningFloors(lot.data, allowed[0], out int floors, out int _);
                    int occupants = LotBuilding.CountInhabitedBlocks(lot, allowed[0], floors) * EstateUtils.ResidentPerBlock((int)allowed[0], floors);
                    coming += LotUtils.GetDemand(allowed[0], occupants, floors);
                }
                else if (!lot.data.IsAbandoned() && lot.data.jobs > lot.data.workers)
                    coming += LotUtils.GetDemand(lot.estate, lot.data.jobs, lot.data.floorsReal) - LotUtils.GetDemand(lot.estate, lot.data.workers, lot.data.floorsReal);
            }
            return coming;
        }

        class Outlook { public string name, warning; public float used, capacity, load, loadWhenFull; public float? growth, monthsLeft; public int level; }

        static List<Outlook> Look()
        {
            Vector3 used = Used(), capacity = Capacity(), coming = Coming();
            List<Outlook> all = new List<Outlook>();
            for (int i = 0; i < 3; i++)
            {
                Outlook one = new Outlook { name = names[i], used = used[i], capacity = capacity[i] };
                one.load = Load(used[i], capacity[i]);
                one.loadWhenFull = Load(used[i] + coming[i], capacity[i]);
                if (history.Count >= 3)
                {
                    KeyValuePair<int, Vector3> first = history.Peek(), last = history.Last();
                    if (last.Key > first.Key) one.growth = (last.Value[i] - first.Value[i]) / (last.Key - first.Key);
                    if (one.growth > 0) one.monthsLeft = Mathf.Max(0, (capacity[i] - used[i]) / one.growth.Value);
                }
                Judge(one, i == 2);
                all.Add(one);
            }
            return all;
        }

        static float Load(float used, float capacity) => capacity > 0 ? used / capacity : used > 0 ? 9.99f : 0;

        static void Judge(Outlook one, bool waste)
        {
            string at = one.name + " is at " + Mathf.RoundToInt(one.load * 100) + "% of its capacity";
            if (one.load > 1)
            {
                one.level = 2;
                one.warning = at + (waste ? ": rubbish piles up." : one.load > 1.02f ? ": nothing new gets built, and buildings will be abandoned." : ": nothing new gets built.");
                return;
            }
            List<string> reasons = new List<string>();
            if (one.loadWhenFull > 1) reasons.Add("it reaches " + Mathf.RoundToInt(one.loadWhenFull * 100) + "% once the zoned lots are built and all jobs are filled");
            if (one.monthsLeft < MonthsAhead) reasons.Add("at the current growth it lasts about " + Mathf.RoundToInt(one.monthsLeft.Value) + " months");
            if (one.load < Early && reasons.Count == 0) return;
            one.level = 1;
            one.warning = at + (reasons.Count > 0 ? ": " + string.Join(", and ", reasons) : "") + ".";
        }

        public static object Export() => Look().ToDictionary(one => one.name.ToLowerInvariant(), one => (object)new
        {
            used = Math.Round(one.used), capacity = Math.Round(one.capacity), load = Math.Round(one.load, 3), loadWhenFull = Math.Round(one.loadWhenFull, 3),
            growthPerMonth = one.growth == null ? (double?)null : Math.Round(one.growth.Value), monthsLeft = one.monthsLeft == null ? (double?)null : Math.Round(one.monthsLeft.Value, 1), one.warning
        });

        public static List<(string, float, int)> ForOverview() => Look().Select(one => (one.name, one.load, one.level)).ToList();

        public static List<DetailFacts.Utility> ForDetails() => Look().Select(one => new DetailFacts.Utility
            { name = one.name, warning = one.warning, used = one.used, capacity = one.capacity, load = one.load, monthsLeft = one.monthsLeft, level = one.level }).ToList();

        public static string[] Warnings() => Look().Where(one => one.warning != null).Select(one => one.warning).ToArray();

        // On the player's screen once, and again only when it gets worse or comes back
        public static void Announce()
        {
            List<Outlook> all = Look();
            List<string> news = new List<string>();
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].level > announced[i]) news.Add(all[i].warning);
                announced[i] = all[i].level;
            }
            if (news.Count > 0) SGModAPI.Notify(string.Join("\n", news), 8);
        }
    }

    // The five stars of the city, with the values the game itself checks at the start of a month
    static class Milestones
    {
        public static object Export()
        {
            StatsUI stats = StatsUI._;
            if (stats == null) return null;
            List<object> goals = new List<object>();
            for (int i = 0; i < StatsUI.Milestones.Length; i++)
                foreach (StatsUI.MilestoneGoal goal in StatsUI.Milestones[i])
                {
                    float value = goal.value();
                    goals.Add(new
                    {
                        milestone = i + 1, goal = goal.label, text = Loc._.Text(goal.label), value = float.IsNaN(value) || float.IsInfinity(value) ? (double?)null : Math.Round(value, 2),
                        goal.target, goal.atMost, goal.unit, met = goal.Met()
                    });
                }
            return new { earned = stats.milestoneStars, blockedByCheats = stats.cheated, goals };
        }

        public static void ForOverview(TipFacts facts)
        {
            facts.stars = StatsUI._.milestoneStars;
            facts.allStars = StatsUI.Milestones.Length;
            facts.cheated = StatsUI._.cheated;
            if (facts.stars >= facts.allStars) return;
            foreach (StatsUI.MilestoneGoal goal in StatsUI.Milestones[facts.stars])
                if (!goal.Met()) facts.goalsLeft.Add(Loc._.Text(goal.label) + " (now " + Now(goal) + ")");
        }

        static string Now(StatsUI.MilestoneGoal goal) => goal.value().ToString("#,0.#", System.Globalization.CultureInfo.InvariantCulture) + goal.unit;

        public static List<DetailFacts.Goal> ForDetails()
        {
            if (StatsUI._.milestoneStars >= StatsUI.Milestones.Length) return new List<DetailFacts.Goal>();
            return StatsUI.Milestones[StatsUI._.milestoneStars].Select(goal =>
            {
                // The game's own advice, without its markup. A text that is missing comes back as its name
                string advice = System.Text.RegularExpressions.Regex.Replace(Loc._.Text(goal.advice) ?? "", "<[^>]*>", "").Trim();
                return new DetailFacts.Goal { text = Loc._.Text(goal.label), now = Now(goal), advice = advice == goal.advice ? "" : advice, met = goal.Met(), target = goal.target, schools = goal.label == "ms_schools" };
            }).ToList();
        }
    }

    static class Water
    {
        // Metres of water at a point. The game counts it as water from Limit on: no lots there, and a road becomes a bridge
        public static float Depth(Vector3 point) => TerrainMaskMap._.GetWaterDepthAtWorldPosition(point);
        public static float Limit => RoadTool._.minWaterDepth;
        public static bool At(Vector3 point) => TerrainMaskMap._.UnderWater(point);
    }

    static class City
    {
        static readonly HashSet<string> reported = new HashSet<string>();

        // These figures come from the game's insides: when an update breaks one, it is left out and the rest still works
        public static T Try<T>(string what, Func<T> read, T otherwise = default)
        {
            try { return read(); }
            catch (Exception exception)
            {
                if (reported.Add(what)) Debug.LogError("[Claude Bridge] No " + what + ": " + exception);
                return otherwise;
            }
        }

        public static IEnumerable<LotUnit> Lots()
        {
            int count = Math.Min(LotManager.lots.Length, LotManager._.nextAvailableIndex);
            for (int i = 0; i < count; i++)
            {
                LotUnit lot = LotManager.lots[i];
                if (lot != null && lot.data != null) yield return lot;
            }
        }
    }
}
