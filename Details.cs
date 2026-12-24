using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ClaudeBridge
{
    // What is behind a tip of the overview: every part of it by itself, the places that count, and what to do. As in Tips.cs, nothing of the game in here
    public class Detail
    {
        public string key, title, text;     // key: the same row a moment later
        public int level;                   // As in Tips
        public float[] at;                  // [x, z] of a place; null for a heading with its advice
    }

    // Only read for the details, for one tip at a time
    public class DetailFacts
    {
        public class Place { public string kind, why; public float load, used, capacity, amount, context, more; public double price, monthly; public int workers, jobs, cost, funding, level; public float[] at; }
        public class Utility { public string name, warning; public float used, capacity, load; public float? monthsLeft; public int level; public List<Place> plants = new List<Place>(); }
        public class Wanted { public string kind; public float demand, tax; }
        public class Goal { public string text, now, advice; public bool met, schools; public float target; }

        public TipFacts tip;
        public double taxes, landTax, expenses, roads, parks;
        public List<Place> services = new List<Place>();    // Schools, hospitals and police, also those without staff. more: what its Expand button adds, for the price and so much more a month; 0 at its largest
        public List<Utility> utilities = new List<Utility>();
        public List<Place> roadsToLookAt = new List<Place>(); // The worst first
        public List<Place> businesses = new List<Place>();  // Those with jobs to fill
        public List<Place> homes = new List<Place>();       // amount: metres to work on average, used: drivers
        public List<Place> empty = new List<Place>();       // amount: the size of the building
        public List<Wanted> wanted = new List<Wanted>();    // Business kinds
        public List<Goal> goals = new List<Goal>();
    }

    public static class Details
    {
        const double CloseToFull = 0.8;     // The tip starts at 90%; the player also wants to see what is on its way there
        const double Quiet = 0.5;
        const int MostRoads = 12, MostPlaces = 5, MostServices = 10;

        public static List<Detail> Make(string tip, DetailFacts facts)
        {
            List<Detail> rows = new List<Detail>();
            switch (tip)
            {
                case "money": Money(facts, rows); break;
                case "utilities": Utilities(facts, rows); break;
                case "traffic": Traffic(facts, rows); break;
                case "work": Work(facts, rows); break;
                case "services": Services(facts, rows); break;
                case "empty": Empty(facts, rows); break;
                case "distance": ToWork(facts, rows); break;
                case "star": Star(facts, rows); break;
            }
            return rows;
        }

        static void Head(List<Detail> rows, string key, int level, string title, string text) => rows.Add(new Detail { key = key, level = level, title = title, text = text });

        // A list of places under a heading, and how many are left out
        static void Places(List<Detail> rows, string key, IEnumerable<DetailFacts.Place> places, int most, Func<DetailFacts.Place, int> level, Func<DetailFacts.Place, string> title, Func<DetailFacts.Place, string> text)
        {
            List<DetailFacts.Place> all = places.ToList();
            foreach (DetailFacts.Place place in all.Take(most))
                rows.Add(new Detail { key = key + " " + N(place.at[0], false) + " " + N(place.at[1], false), level = level(place), title = title(place), text = text(place), at = place.at });
            if (all.Count > most) Head(rows, key + " more", Tips.Neutral, "And " + (all.Count - most) + " more", "");
        }

        static void Money(DetailFacts facts, List<Detail> rows)
        {
            double monthly = facts.tip.monthly;
            Head(rows, "month", monthly < 0 ? Tips.Look : Tips.Good, (monthly < 0 ? "-" : "+") + N(Math.Abs(monthly)) + " a month", monthly < 0
                ? "More goes out than comes in. Stop building services, fill the empty buildings, or raise a tax a little"
                : "You can spend what is in the bank. Keep the monthly result above 0 after every new service");
            Head(rows, "in", Tips.Neutral, "In: " + N(facts.taxes) + " a month", "All taxes, of which " + N(facts.landTax) + " land tax");
            List<string> costs = facts.services.Concat(facts.utilities.SelectMany(one => one.plants)).GroupBy(one => one.kind).Select(group => (kind: group.Key, cost: group.Sum(one => one.cost)))
                .Where(one => one.cost > 0).OrderByDescending(one => one.cost).Select(one => one.kind + " " + N(one.cost)).ToList();
            Head(rows, "out", Tips.Neutral, "Out: " + N(facts.expenses) + " a month", "Roads " + N(facts.roads) + ", parks " + N(facts.parks) + (costs.Count == 0 ? "" : ", " + string.Join(", ", costs)));
            List<DetailFacts.Place> quiet = facts.services.Where(one => one.capacity > 0 && Math.Round(one.load, 2) < Quiet && one.cost > 0).OrderByDescending(one => one.cost * (1 - one.load)).ToList();
            if (quiet.Count == 0) return;
            Head(rows, "quiet", Tips.Neutral, "Services that are less than half full: " + quiet.Count, "Less funding saves money here, but lowers their quality as much. The most money first");
            Places(rows, "quiet", quiet, MostPlaces, one => Tips.Neutral, one => Capital(one.kind) + At(one), one => P(one.load) + " full, costs " + N(one.cost) + " a month, funding " + one.funding + "%");
        }

        // Only the plants the player can do something with: those that don't work, and, when more is needed, those that can still grow
        static void Utilities(DetailFacts facts, List<Detail> rows)
        {
            foreach (DetailFacts.Utility one in facts.utilities.OrderByDescending(one => one.level).ThenByDescending(one => one.load))
            {
                List<DetailFacts.Place> working = one.plants.Where(plant => plant.capacity > 0).ToList(), idle = one.plants.Where(plant => plant.capacity <= 0).ToList();
                // The least money for what it adds first
                List<DetailFacts.Place> grow = working.Where(plant => plant.more > 0).OrderBy(plant => plant.price / plant.more).ToList();
                string kind = one.name.ToLowerInvariant(), text = N(one.used) + " of " + N(one.capacity) + (one.used > one.capacity ? ", " + N(one.used - one.capacity) + " short" : ", " + N(one.capacity - one.used) + " left");
                if (one.monthsLeft != null && one.used <= one.capacity) text += ", enough for " + N(one.monthsLeft.Value) + " months at the current growth";
                if (one.level == 0) text += ". Nothing to do" + (grow.Count == 0 ? "" : grow.Count == 1 ? ". Later, one plant can still grow" : ". Later, " + grow.Count + " plants can still grow");
                else if (idle.Count > 0) text += ". First get the plants below to work";
                else if (grow.Count > 0) text += ". Use the Expand button of a plant below: the first one brings it to " + P(one.used / (one.capacity + grow[0].more));
                else if (working.Count > 0)
                {
                    float more = working.Max(plant => plant.capacity);
                    text += ". All plants are at their largest: build a new one. One like your largest (" + N(more) + ") brings it to " + P(one.used / (one.capacity + more));
                }
                else text += ". You have no working plant: build one";
                Head(rows, kind, one.level == 0 ? Tips.Good : one.level == 1 ? Tips.Look : Tips.Act, one.name + ": " + P(one.load) + " used", text);
                Places(rows, kind + " idle", idle, MostPlaces, plant => Tips.Act, plant => Capital(plant.kind) + At(plant), plant => "Doesn't work: " + plant.workers + " of " + plant.jobs + " jobs filled. Look at its staff and its road");
                if (one.level > 0) Places(rows, kind, grow, MostPlaces, plant => Tips.Neutral, plant => Capital(plant.kind) + At(plant), plant => "Can grow from " + N(plant.capacity) + " to " + N(plant.capacity + plant.more) + " for " + N(plant.price) + " and " + N(plant.monthly) + " a month more");
            }
        }

        static void Traffic(DetailFacts facts, List<Detail> rows)
        {
            Tip tip = Tips.Make(facts.tip).First(one => one.id == "traffic");
            int count = facts.roadsToLookAt.Count;
            Head(rows, "score", tip.level, "Traffic: " + tip.number, count == 0 ? tip.advice
                : "Start with the first road. More room helps where the queue ends: a lane more, a better crossing, or a second way around. A bus line or work closer to the homes takes cars away");
            Places(rows, "road", facts.roadsToLookAt, MostRoads, road => road.level == 2 ? Tips.Act : Tips.Look, road => "Road" + At(road), road => road.why);
        }

        static void Work(DetailFacts facts, List<Detail> rows)
        {
            Tip tip = Tips.Make(facts.tip).First(one => one.id == "work");
            Head(rows, "rate", tip.level, tip.number, tip.level > Tips.Good ? "Zone the businesses that want to come, before any more homes" : "There is work for nearly everyone, so new homes and new businesses can go together");
            List<DetailFacts.Wanted> wanted = facts.wanted.Where(one => one.demand >= 1).OrderByDescending(one => one.demand).ToList();
            Head(rows, "wanted", Tips.Neutral, "Businesses that want to come", wanted.Count == 0 ? "None now. Lower business taxes attract them" : string.Join(", ", wanted.Select(one => one.kind + ": " + N(one.demand) + " jobs")));
            List<DetailFacts.Place> open = facts.businesses.Where(one => one.jobs > one.workers).OrderByDescending(one => one.jobs - one.workers).ToList();
            Head(rows, "open", Tips.Neutral, "Jobs nobody fills yet: " + N(open.Sum(one => one.jobs - one.workers)), open.Count == 0 ? "Good: every business has its staff" : "In " + N(open.Count) + (open.Count == 1 ? " business" : " businesses") + ". New residents can work there. The most first");
            Places(rows, "open", open, MostPlaces, one => Tips.Neutral, one => Capital(one.kind) + At(one), one => N(one.workers) + " of " + N(one.jobs) + " jobs filled");
        }

        static void Services(DetailFacts facts, List<Detail> rows)
        {
            foreach (var kind in facts.services.GroupBy(one => one.kind).OrderByDescending(group => group.Max(Full)))
            {
                double fullest = kind.Max(Full);
                List<DetailFacts.Place> look = kind.Where(one => Full(one) >= CloseToFull).OrderByDescending(Full).ToList();
                int full = kind.Count(one => Full(one) >= 0.9);
                float capacity = kind.Sum(one => one.capacity);
                // People go to the one with the shortest way and the most room, so one nearby that can still grow relieves the fullest too
                DetailFacts.Place worst = kind.OrderByDescending(Full).First();
                List<DetailFacts.Place> grow = kind.Where(one => one.more > 0 && one.capacity > 0).OrderBy(one => Apart(one, worst)).ToList();
                Head(rows, kind.Key, Level(fullest), Capital(kind.Key) + ": " + kind.Count() + " in the city, " + (capacity > 0 ? P(kind.Sum(one => one.used) / capacity) + " full together" : "none of them works"),
                    full > 0 ? grow.Count == 0 ? "Add places now: build a new one near the fullest. Those you have are at their largest"
                    : "Add places now with the Expand button of the one" + At(grow[0]) + ": " + N(grow[0].more) + " places for " + N(grow[0].price) + " and " + N(grow[0].monthly) + " a month more" + (grow[0] == worst ? "" : ". It also helps the fullest, because people go to one with room")
                    : look.Count > 0 ? "Nothing to do yet. Add places when one of these reaches 90%" : "Good: all below " + P(CloseToFull) + ". This is the fullest");
                Places(rows, kind.Key, look.Count > 0 ? look : kind.OrderByDescending(Full).Take(1).ToList(), MostServices, one => Level(Full(one)), one => Capital(one.kind) + At(one) + (one.capacity > 0 ? ": " + P(one.load) + " full" : ": closed"),
                    one => one.capacity <= 0 ? "Doesn't work: " + one.workers + " of " + one.jobs + " jobs filled"
                        : N(one.used) + " of " + N(one.capacity) + " places used" + (one.workers < one.jobs * 0.95 ? ". Only " + one.workers + " of its " + one.jobs + " jobs are filled: with all staff it has more places" : "") + Growth(one));
                if (look.Count == 0) continue;
                // One to expand that isn't in the list yet needs its Show button as well
                List<DetailFacts.Place> extra = full > 0 && grow.Count > 0 && !look.Contains(grow[0]) ? grow.Take(1).ToList() : new List<DetailFacts.Place>();
                Places(rows, kind.Key, extra, 1, one => Level(Full(one)), one => Capital(one.kind) + At(one) + ": " + P(one.load) + " full", one => N(one.used) + " of " + N(one.capacity) + " places used" + Growth(one));
                int rest = kind.Count() - look.Count - extra.Count;
                if (rest > 0) Head(rows, kind.Key + " rest", Tips.Good, rest + " more below " + P(CloseToFull), "");
            }
        }

        static string Growth(DetailFacts.Place one) => one.more > 0 ? ". Can grow by " + N(one.more) + " places for " + N(one.price) + " and " + N(one.monthly) + " a month more" : ". At its largest";
        static double Apart(DetailFacts.Place a, DetailFacts.Place b) => (a.at[0] - b.at[0]) * (double)(a.at[0] - b.at[0]) + (a.at[1] - b.at[1]) * (double)(a.at[1] - b.at[1]);
        static double Full(DetailFacts.Place one) => one.capacity > 0 ? Math.Round(one.load, 2) : 1; // Judged as it is shown
        static int Level(double load) => load >= 1 ? Tips.Act : load >= 0.9 ? Tips.Look : load >= CloseToFull ? Tips.Neutral : Tips.Good;

        static void Empty(DetailFacts facts, List<Detail> rows)
        {
            if (facts.empty.Count == 0) { Head(rows, "none", Tips.Good, "No empty buildings", "Good: every building is in use"); return; }
            foreach (var group in facts.empty.GroupBy(one => (one.kind, one.why)).OrderByDescending(group => group.Count()))
            {
                DetailFacts.Wanted wanted = facts.wanted.FirstOrDefault(one => one.kind == group.Key.kind);
                Head(rows, group.Key.kind + " " + group.Key.why, Tips.Look, group.Count() + " " + group.Key.kind + ": " + Why(group.Key.why), Remedy(group.Key.why, wanted));
                Places(rows, group.Key.kind + " " + group.Key.why, group.OrderByDescending(one => one.amount), MostPlaces, one => Tips.Neutral, one => "Building" + At(one), one => "");
            }
        }

        static string Why(string why) => why == "LowDemand" ? "not wanted" : why == "LowLandValue" ? "land value too low" : why == "Power" ? "no power" : why == "Water" ? "no water" : why == "RoadAccess" ? "no road"
            : why == "Transport" ? "nobody can get there" : why == "Flood" ? "flooded" : "left";

        static string Remedy(string why, DetailFacts.Wanted wanted)
        {
            switch (why)
            {
                case "LowDemand":
                    return wanted != null && wanted.demand >= 1 ? "They are wanted again (" + N(wanted.demand) + " jobs), so these can fill. Zone no new ones before that"
                        : "Zone no more of them. A lower tax for this group attracts them" + (wanted == null ? "" : " (now " + wanted.tax.ToString("0.#", CultureInfo.InvariantCulture) + "%)") + ", or zone the plots for something that is wanted";
                case "LowLandValue": return "Add a park or trees nearby and keep factories away, or allow fewer floors: tall buildings need more land value";
                case "Power": return "Look at the power first: see the tip Power, water, waste";
                case "Water": return "Look at the water first: see the tip Power, water, waste";
                case "RoadAccess": return "Connect their road to the rest of the city";
                case "Transport": return "The way there is too long or jammed. Look at the roads around them, or add a bus stop";
                case "Flood": return "They stand in the water: remove them and build on higher ground";
                default: return "Open one of them in the game to see why";
            }
        }

        static void ToWork(DetailFacts facts, List<Detail> rows)
        {
            Tip tip = Tips.Make(facts.tip).FirstOrDefault(one => one.id == "distance");
            if (tip == null) { Head(rows, "way", Tips.Neutral, "Nobody drives to work now", ""); return; }
            Head(rows, "way", tip.level, tip.number, tip.advice + ". Counted in a straight line");
            if (facts.homes.Count == 0) return;
            Head(rows, "homes", Tips.Neutral, "The homes that drive the most", "Zone work near these homes, or give them a bus line to where the work is. Drivers times distance, the most first");
            Places(rows, "homes", facts.homes.OrderByDescending(one => one.amount * one.used).Take(MostRoads), MostRoads, one => Tips.Neutral, one => Capital(one.kind) + At(one), one => N(one.used) + (one.used == 1 ? " driver, " : " drivers, ") + N(one.amount) + " m to work on average");
        }

        static void Star(DetailFacts facts, List<Detail> rows)
        {
            if (facts.goals.Count == 0) { Head(rows, "all", Tips.Good, "You have all the stars", ""); return; }
            if (facts.tip.cheated) Head(rows, "cheats", Tips.Look, "No stars in a city with cheats", "");
            Head(rows, "star", Tips.Neutral, "Star " + (facts.tip.stars + 1) + " of " + facts.tip.allStars, "All goals must be met at the same moment, at the start of a month");
            foreach (DetailFacts.Goal goal in facts.goals.OrderBy(one => one.met))
            {
                Head(rows, goal.text, goal.met ? Tips.Good : Tips.Look, goal.text + ": now " + goal.now, goal.met ? "Met. Keep it so" : goal.advice);
                if (goal.schools && !goal.met)
                    Places(rows, goal.text, facts.services.Where(one => one.context > 0 && one.context < goal.target).OrderBy(one => one.context), MostServices, one => Tips.Look, one => Capital(one.kind) + At(one), one => "Context " + N(one.context) + " of " + N(goal.target));
            }
        }

        static string Capital(string text) => text == "" ? "" : char.ToUpperInvariant(text[0]) + text.Substring(1);
        static string At(DetailFacts.Place place) => " at x " + N(place.at[0], false) + ", z " + N(place.at[1], false);
        static string P(double share) => Math.Round(share * 100).ToString(CultureInfo.InvariantCulture) + "%";
        static string N(double value, bool thousands = true) => Math.Round(value).ToString(thousands ? "#,0" : "0", CultureInfo.InvariantCulture);
    }
}
