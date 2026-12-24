using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ClaudeBridge
{
    // The overview of the guide window: numbers in, tips out. Nothing of the game in here, so that it can be tested without it. TipFacts.cs reads the numbers
    public class Tip
    {
        public string id, name, number, advice;
        public string history;              // The figure of the city history for its chart
        public int level;                   // As in Tips: Good, Neutral, Look, Act
        public float[] at;                  // [x, z], where it is worst; null when it is about the whole city
    }

    public class TipFacts
    {
        public bool ready;                  // False just after loading, before the game has counted the residents
        public float unemployment;
        public double balance, monthly;
        public int buildings;               // Homes and businesses that stand
        public List<(string kind, string why)> empty = new List<(string, string)>(); // Those that were left, and the game's reason
        public float traffic;               // The game's score
        public int jammed, busy;            // Roads that block a crossing, and roads close to it
        public float[] worstRoad;
        public float? metresToWork, metresBefore;
        public int monthsBetween;
        public List<(string name, float load, int level)> utilities = new List<(string, float, int)>(); // Level as the utility warnings: 0 to 2
        public List<(string kind, float load, float[] at)> services = new List<(string, float, float[])>();
        public int stars, allStars;
        public bool cheated;
        public List<string> goalsLeft = new List<string>();
    }

    public static class Tips
    {
        public const int Good = 0, Neutral = 1, Look = 2, Act = 3;

        // Growth stops near 12% (game's code), its first star asks for less than 10%. The 5% is our own experience
        const float SomeUnemployed = 5, ManyUnemployed = 10;
        // Our own choices
        const float FewEmpty = 0.05f, ManyEmpty = 0.15f, FreeTraffic = 80, SlowTraffic = 60, Longer = 1.1f;
        const int FewMonths = 6;
        // The player: no service above 95% full. The tip comes earlier, because building takes time
        const double FullSoon = 0.9, Full = 1;

        // The worst first; equal ones keep the order they have here
        public static List<Tip> Make(TipFacts facts) =>
            new[] { Money(facts), Utilities(facts), Traffic(facts), Work(facts), Services(facts), Empty(facts), ToWork(facts), Star(facts) }
                .Where(tip => tip != null).OrderByDescending(tip => tip.level).ToList();

        static Tip Money(TipFacts facts)
        {
            Tip tip = new Tip { id = "money", history = "balance", name = "Money", number = (facts.monthly < 0 ? "-" : "+") + N(Math.Abs(facts.monthly)) + " a month, " + N(facts.balance) + " in the bank" };
            if (facts.monthly >= 0 && facts.balance >= 0) { tip.advice = "Good: more comes in than goes out"; return tip; }
            double months = facts.monthly < 0 ? facts.balance / -facts.monthly : 0;
            tip.level = facts.balance < 0 || months < FewMonths ? Act : Look;
            tip.advice = facts.balance < 0 ? "You are in debt: build nothing that costs upkeep" : "At this rate the bank is empty in " + N(Math.Floor(months)) + (Math.Floor(months) == 1 ? " month" : " months");
            return tip;
        }

        static Tip Utilities(TipFacts facts)
        {
            if (facts.utilities.Count == 0) return null;
            var worst = facts.utilities.OrderByDescending(one => one.level).ThenByDescending(one => one.load).First();
            return new Tip
            {
                id = "utilities", history = worst.name.ToLowerInvariant(), name = "Power, water, waste", number = string.Join(", ", facts.utilities.Select(one => P(one.load))) + " used",
                level = worst.level == 0 ? Good : worst.level == 1 ? Look : Act,
                advice = worst.level == 0 ? "Good: no shortage in sight" : worst.level == 1 ? "Build more " + worst.name.ToLowerInvariant() + " soon" : worst.name + " is short: build it now, before anything else"
            };
        }

        static Tip Traffic(TipFacts facts)
        {
            int roads = facts.jammed + facts.busy;
            double score = Math.Round(facts.traffic); // Judged as it is shown
            Tip tip = new Tip { id = "traffic", history = "scoreTraffic", name = "Traffic", number = "score " + N(score) + (roads == 0 ? "" : ", " + facts.jammed + (facts.jammed == 1 ? " road" : " roads") + " jammed, " + facts.busy + " nearly") };
            tip.level = score < SlowTraffic ? Act : score < FreeTraffic || facts.jammed > 0 ? Look : Good;
            tip.at = facts.worstRoad;
            tip.advice = tip.level == Good && roads == 0 ? "Good: cars drive freely" : tip.at != null ? "Look first at the road at x " + N(tip.at[0], false) + ", z " + N(tip.at[1], false) : "No single road stands out: trips are slow all over";
            return tip;
        }

        static Tip Work(TipFacts facts) => new Tip
        {
            id = "work", history = "unemployment", name = "Work", number = facts.unemployment.ToString("0.0", CultureInfo.InvariantCulture) + "% unemployed",
            level = facts.unemployment >= ManyUnemployed ? Act : facts.unemployment > SomeUnemployed ? Look : Good,
            advice = facts.unemployment > SomeUnemployed ? "Add jobs before homes: growth stops near 12%" : "Good up to 5%. Growth stops near 12%"
        };

        static Tip Services(TipFacts facts)
        {
            if (facts.services.Count == 0) return new Tip { id = "services", name = "Services", number = "none yet", level = Neutral, advice = "No school, hospital or police station is open" };
            var fullest = facts.services.OrderByDescending(one => one.load).First();
            int full = facts.services.Count(one => Math.Round(one.load, 2) >= FullSoon); // Judged as it is shown
            return new Tip
            {
                id = "services", history = "fullestService", name = "Services", number = "the fullest is at " + P(fullest.load) + ", " + full + " at " + P(FullSoon) + " or more",
                level = Math.Round(fullest.load, 2) >= Full ? Act : full > 0 ? Look : Good, at = full > 0 ? fullest.at : null,
                advice = full > 0 ? "More places needed: " + fullest.kind + " near x " + N(fullest.at[0], false) + ", z " + N(fullest.at[1], false) : "Good: schools, hospitals and police have room"
            };
        }

        static Tip Empty(TipFacts facts)
        {
            int count = facts.empty.Count;
            float share = count == 0 ? 0 : (float)count / Math.Max(1, facts.buildings);
            Tip tip = new Tip { id = "empty", history = "emptyBuildings", name = "Empty buildings", number = count + " of " + N(facts.buildings), level = share >= ManyEmpty && count >= 3 ? Act : share >= FewEmpty && count >= 3 ? Look : Good };
            if (count == 0) { tip.advice = "Good: every building is in use"; return tip; }
            var most = facts.empty.GroupBy(one => one).OrderByDescending(group => group.Count()).First();
            string kind = most.Key.kind;
            tip.advice = most.Count() + " " + kind + ": " + (most.Key.why == "LowDemand" ? "not wanted now, so zone no more of them" : most.Key.why == "LowLandValue" ? "the land value is too low, add greenery"
                : most.Key.why == "Power" ? "no power" : most.Key.why == "Water" ? "no water" : most.Key.why == "RoadAccess" ? "no road to them" : most.Key.why == "Transport" ? "nobody can get there" : most.Key.why == "Flood" ? "flooded" : "left");
            return tip;
        }

        // No limit is known for a good distance, so only the change counts
        static Tip ToWork(TipFacts facts)
        {
            if (facts.metresToWork == null) return null;
            float now = facts.metresToWork.Value;
            Tip tip = new Tip { id = "distance", history = "metresToWork", name = "Way to work", number = N(now) + " m on average for drivers", advice = "Whether it gets longer shows after a month" };
            if (facts.metresBefore == null) return tip;
            string ago = N(facts.metresBefore.Value) + " m " + (facts.monthsBetween == 1 ? "a month" : facts.monthsBetween + " months") + " ago";
            bool longer = now > facts.metresBefore * Longer;
            tip.level = longer ? Look : Good;
            tip.advice = longer ? "It was " + ago + ": zone work closer to the homes" : "It was " + ago;
            return tip;
        }

        static Tip Star(TipFacts facts)
        {
            Tip tip = new Tip { id = "star", history = "population", name = "Next star", level = Neutral, number = facts.stars + " of " + facts.allStars + " earned" };
            if (facts.stars >= facts.allStars) { tip.level = Good; tip.advice = "Good: you have them all"; return tip; }
            tip.number += facts.goalsLeft.Count == 0 ? "" : ", " + facts.goalsLeft.Count + (facts.goalsLeft.Count == 1 ? " goal" : " goals") + " left";
            tip.advice = facts.cheated ? "No stars in a city with cheats" : facts.goalsLeft.Count == 0 ? "All goals are met: it comes at the start of a month" : facts.goalsLeft[0]; // One fits; "Ask" and state.json have the rest
            return tip;
        }

        static string P(double share) => Math.Round(share * 100).ToString(CultureInfo.InvariantCulture) + "%";
        static string N(double value, bool thousands = true) => Math.Round(value).ToString(thousands ? "#,0" : "0", CultureInfo.InvariantCulture);
    }
}
