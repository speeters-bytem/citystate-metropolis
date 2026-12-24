using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ClaudeBridge
{
    // The yearly report: what moved most, the likely cause from the diary, and one goal. Numbers and words only, nothing of the game, so that it can be tested without it
    public class YearFacts
    {
        public int from, to;                // The first and the last month
        public Dictionary<string, (double before, double after)> figures = new Dictionary<string, (double, double)>(); // By the fields of the history
        public List<(string what, int count, double? from, double? to, bool ai)> diary = new List<(string, int, double?, double?, bool)>(); // The oldest first
    }

    public class YearLine { public string name, was, now, why; public bool good; }

    public class Goal
    {
        public string field;
        public double start, target;
        public int month;                   // When it was taken
        public bool Down => target < start;
        public double Done(double now) => target == start ? 1 : Math.Max(0, Math.Min(1, (now - start) / (target - start)));
        public bool Met(double now) => Down ? now <= target : now >= target;
    }

    public static class Year
    {
        class Kind { public string field, name; public double step; public bool relative; public int better; public string[] causes; } // step: a change of this size counts as one. better: 1 up, -1 down, 0 neither

        static readonly string[] homes = { "homes built", "home built", "homes removed", "home removed", "tax on low", "tax on middle", "tax on high" };
        static readonly string[] work = { "shop built", "office built", "factory built", "shop removed", "office removed", "factory removed", "shops", "offices", "factories" };
        static readonly Kind[] kinds =
        {
            new Kind { field = "population", name = "Residents", step = 0.1, relative = true, better = 1, causes = homes },
            new Kind { field = "monthly", name = "Result a month", step = 5000, better = 1, causes = new[] { "tax on", "land tax", "funding", "school built", "university built", "hospital built", "police station built", "services expanded", "fair play", "loan", "fund" } },
            new Kind { field = "balance", name = "Money in the bank", step = 0.5, relative = true, better = 1, causes = new[] { "loan", "fund", "tax on", "funding", "built" } },
            new Kind { field = "unemployment", name = "Unemployed", step = 2, better = -1, causes = work },
            new Kind { field = "scoreTraffic", name = "Traffic score", step = 5, better = 1, causes = new[] { "roads", "crossings", "bus lines", "job swaps", "new routes", "homes built", "home built" } },
            new Kind { field = "scoreEducation", name = "Education score", step = 5, better = 1, causes = new[] { "school", "university" } },
            new Kind { field = "scoreHealth", name = "Health score", step = 5, better = 1, causes = new[] { "hospital" } },
            new Kind { field = "scoreSecurity", name = "Security score", step = 5, better = 1, causes = new[] { "police" } },
            new Kind { field = "scoreQoL", name = "Quality of life", step = 5, better = 1, causes = new[] { "greenery", "hospital", "school", "police" } },
            new Kind { field = "scoreLandValue", name = "Land value score", step = 5, better = 1, causes = new[] { "greenery", "land tax", "school" } },
            new Kind { field = "scoreWealth", name = "Wealth score", step = 5, better = 1, causes = new[] { "tax on high", "tax on middle", "university", "high school", "greenery" } },
            new Kind { field = "peopleUC", name = "High incomes", step = 0.15, relative = true, better = 1, causes = new[] { "tax on high", "high income", "university", "greenery" } },
            new Kind { field = "metresToWork", name = "Way to work", step = 0.1, relative = true, better = -1, causes = new[] { "job swaps", "homes built", "home built", "shop built", "office built", "factory built" } },
            new Kind { field = "jammedRoads", name = "Jammed roads", step = 3, better = -1, causes = new[] { "roads", "crossings", "bus lines", "job swaps", "new routes" } },
            new Kind { field = "emptyBuildings", name = "Empty buildings", step = 5, better = -1, causes = new[] { "tax on", "land tax", "buildings removed", "removed" } },
            new Kind { field = "fullestService", name = "Fullest service", step = 0.15, better = -1, causes = new[] { "school", "university", "hospital", "police", "services expanded" } },
            new Kind { field = "power", name = "Power used", step = 0.15, better = -1, causes = new[] { "power plant" } },
            new Kind { field = "water", name = "Water used", step = 0.15, better = -1, causes = new[] { "water pump" } },
            new Kind { field = "waste", name = "Waste used", step = 0.15, better = -1, causes = new[] { "waste site" } },
            new Kind { field = "debt", name = "Loan", step = 0.25, relative = true, better = -1, causes = new[] { "loan" } }
        };

        public const int Lines = 4;
        const double Least = 0.4;           // Of a step: less is no news

        public static string Name(string field) => kinds.FirstOrDefault(kind => kind.field == field)?.name ?? field;

        public static List<YearLine> Report(YearFacts facts)
        {
            List<YearLine> lines = new List<YearLine>();
            foreach (var one in kinds.Where(kind => facts.figures.ContainsKey(kind.field)).Select(kind =>
                {
                    (double before, double after) = facts.figures[kind.field];
                    double step = kind.relative ? Math.Max(Math.Abs(before) * kind.step, 1) : kind.step;
                    return (kind, before, after, moved: Math.Abs(after - before) / step);
                }).Where(one => one.moved >= Least).OrderByDescending(one => one.moved).Take(Lines))
                lines.Add(new YearLine { name = one.kind.name, was = N(one.kind.field, one.before), now = N(one.kind.field, one.after), good = (one.after - one.before) * one.kind.better > 0, why = Why(one.kind, facts) });
            return lines;
        }

        // What the diary has that belongs to this figure. It says what happened in the same year, not that it is proven
        static string Why(Kind kind, YearFacts facts)
        {
            var happened = facts.diary.Where(one => kind.causes.Any(cause => one.what.IndexOf(cause, StringComparison.Ordinal) >= 0)).GroupBy(one => one.what)
                .Select(group => (what: group.Key, count: group.Sum(one => one.count), from: group.First().from, to: group.Last().to, ai: group.Any(one => one.ai)))
                .Where(one => one.from == null || Math.Abs(one.from.Value - (one.to ?? 0)) >= 0.05)
                .OrderByDescending(one => one.from != null).ThenByDescending(one => one.from != null ? Math.Abs(one.to.Value - one.from.Value) : one.count).Take(2).ToList();
            return happened.Count == 0 ? "The diary has no cause for this" : "Likely: " + string.Join(", and ", happened.Select(one => Told(one.what, one.count, one.from, one.to)));
        }

        static string Told(string what, int count, double? from, double? to)
        {
            string sign = what.StartsWith("tax ") || what.EndsWith(" funding") ? "%" : "";
            string D(double value) => value.ToString("#,0.#", CultureInfo.InvariantCulture) + sign;
            return from != null && to != null ? what + " from " + D(from.Value) + " to " + D(to.Value) : count > 1 ? count.ToString("#,0", CultureInfo.InvariantCulture) + " x " + what : what;
        }

        public static string N(string field, double value)
        {
            if (field == "power" || field == "water" || field == "waste" || field == "fullestService") return Math.Round(value * 100) + "%";
            string text = value.ToString(Math.Abs(value) < 100 ? "0.#" : "#,0", CultureInfo.InvariantCulture);
            return text + (field == "unemployment" ? "%" : field == "metresToWork" ? " m" : "");
        }

        // ---------------------------------------------------------------- One goal for next year

        // The weakest things first; the player can ask for the next one
        public static List<Goal> Goals(Dictionary<string, double> now, int month)
        {
            List<(double need, Goal goal)> all = new List<(double, Goal)>();
            void Add(string field, double need, Func<double, double> target)
            {
                if (!now.TryGetValue(field, out double value) || need <= 0) return;
                double wanted = target(value);
                if (wanted != value) all.Add((need, new Goal { field = field, start = value, target = wanted, month = month }));
            }
            double V(string field, double otherwise) => now.TryGetValue(field, out double value) ? value : otherwise;
            Add("monthly", V("monthly", 0) < 0 ? 100 : 0, _ => 0);
            Add("fullestService", V("fullestService", 0) > 0.95 ? 80 : 0, _ => 0.9);
            Add("unemployment", V("unemployment", 0) > 5 ? 20 + V("unemployment", 0) : 0, value => Math.Max(5, Math.Round(value * 0.7)));
            foreach (string score in new[] { "scoreTraffic", "scoreEducation", "scoreHealth", "scoreSecurity", "scoreQoL", "scoreLandValue", "scoreWealth" })
                Add(score, V(score, 100) < 90 ? 90 - V(score, 100) : 0, value => Math.Min(90, Math.Floor(value / 5) * 5 + 5));
            Add("emptyBuildings", V("emptyBuildings", 0) >= 5 ? 25 : 0, value => Math.Floor(value / 2));
            Add("peopleUC", 22, value => Round(Math.Max(value * 1.25, value + 100)));
            Add("population", 12, value => Round(value * 1.1 + 50));
            return all.OrderByDescending(one => one.need).Select(one => one.goal).ToList();
        }

        // Two figures that say something: 2,868 becomes 2,900
        static double Round(double value) { double unit = Math.Pow(10, Math.Max(0, Math.Floor(Math.Log10(Math.Max(1, value))) - 1)); return Math.Ceiling(value / unit) * unit; }

        public static string Told(Goal goal) => Name(goal.field) + (goal.Down ? " down to " : " up to ") + N(goal.field, goal.target);
        public static string Progress(Goal goal, double now) => Told(goal) + ": now " + N(goal.field, now) + (goal.Met(now) ? ", reached" : ", " + Math.Round(goal.Done(now) * 100) + "% of the way");
    }
}
