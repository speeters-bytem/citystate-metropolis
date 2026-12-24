using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ClaudeBridge
{
    // The city in under 4,000 characters, for an AI that can't read the mod's files or has little room: the copy button and light mode.
    // Nothing of the game in here; Overview.ForSummary reads the numbers
    public class SummaryFacts
    {
        public int month, day, population;
        public TipFacts tip;
        public List<Tip> tips = new List<Tip>();
        public List<(string name, double value)> scores = new List<(string, double)>(), demand = new List<(string, double)>(), taxes = new List<(string, double)>();
        public List<(string name, int people)> incomes = new List<(string, int)>();
        public double landTax;
        public bool fairPlay;
        public List<string> warnings = new List<string>(), happened = new List<string>(); // happened: the diary, the newest first
        public List<(string name, double before, double now)> year = new List<(string, double, double)>();
        public int yearMonths;
        public float[] at;                  // The spot of the question
        public List<string> near = new List<string>();
    }

    public static class Summary
    {
        public const int Longest = 4000;

        public static string Make(SummaryFacts facts)
        {
            List<string> lines = new List<string>
            {
                "Month " + facts.month + ", day " + facts.day + ". " + N(facts.population) + " residents (" + string.Join(", ", facts.incomes.Where(one => one.people > 0).Select(one => one.name + " " + N(one.people))) + ")",
                "Money: " + N(facts.tip.balance) + " in the bank, " + (facts.tip.monthly < 0 ? "-" : "+") + N(Math.Abs(facts.tip.monthly)) + " a month",
                "Scores of 100, weakest first: " + List(facts.scores.OrderBy(one => one.value)),
                "Wanted (homes in residents, businesses in jobs; below 0 is too many): " + List(facts.demand.OrderByDescending(one => one.value)),
                "Tax %: " + List(facts.taxes) + "; land tax " + D(facts.landTax) + " a tile" + (facts.fairPlay ? ". A month pays the average rate of its days" : "")
            };
            if (facts.at != null)
            {
                lines.Add("The question is about the spot x " + N(facts.at[0], false) + ", z " + N(facts.at[1], false) + ". Near it:");
                lines.AddRange(facts.near.Take(8).Select(one => "- " + one));
            }
            lines.Add("How it stands, the most urgent first:");
            lines.AddRange(facts.tips.Select(tip => "- " + tip.name + ": " + tip.number + ". " + tip.advice));
            if (facts.warnings.Count > 0) { lines.Add("Warnings:"); lines.AddRange(facts.warnings.Take(5).Select(one => "- " + one)); }
            if (facts.tip.goalsLeft.Count > 0) lines.Add("Star " + (facts.tip.stars + 1) + " of " + facts.tip.allStars + " still needs: " + string.Join("; ", facts.tip.goalsLeft));
            if (facts.year.Count > 0) lines.Add("In the last " + facts.yearMonths + " months: " + string.Join(", ", facts.year.Select(one => one.name + " " + D(one.before) + " to " + D(one.now))));
            if (facts.happened.Count > 0) lines.Add("What happened, newest first: " + string.Join("; ", facts.happened.Take(10)));
            // From the end: what matters most comes first
            StringBuilder text = new StringBuilder();
            foreach (string line in lines)
            {
                if (text.Length + line.Length + 1 > Longest) break;
                text.Append(line).Append('\n');
            }
            return text.ToString().TrimEnd();
        }

        // For an AI chat somewhere else, that knows nothing about the game or the mod
        public static string Prompt(string summary, string question) =>
            "I am playing Citystate Metropolis, a city builder like SimCity. Please advise me; I build everything myself.\n"
            + "- Answer in at most 100 words of plain text: what to do first, and why.\n"
            + "- Name places on the map exactly like this: x 1234, z -567 (in metres; east is higher x, north is higher z). Use only places that are in the text below or close to them.\n"
            + "- You only see this summary. If you miss a figure, say which one, and don't guess.\n\n"
            + "MY CITY\n" + summary + "\n\nMY QUESTION\n" + question;

        public static bool IsPrompt(string text) => text.Contains("MY CITY\n") || text.Contains("MY CITY\r\n");

        static readonly Regex spot = new Regex(@"\bx\s*[:=]?\s*([-\u2212\u2013]?\d{1,5}(?:\.\d+)?)\s*(?:,|;|/|and|\s)\s*z\s*[:=]?\s*([-\u2212\u2013]?\d{1,5}(?:\.\d+)?)", RegexOptions.IgnoreCase);

        // The places that a pasted answer names, each once, only those on the map
        public static List<float[]> Spots(string text, float[] min, float[] max, int most)
        {
            List<float[]> spots = new List<float[]>();
            foreach (Match match in spot.Matches(text.Replace("*", "").Replace("`", "")))
            {
                float[] at = { Number(match.Groups[1].Value), Number(match.Groups[2].Value) };
                if (at[0] < min[0] || at[0] > max[0] || at[1] < min[1] || at[1] > max[1] || spots.Any(one => Math.Abs(one[0] - at[0]) < 5 && Math.Abs(one[1] - at[1]) < 5)) continue;
                spots.Add(at);
                if (spots.Count == most) break;
            }
            return spots;
        }

        static float Number(string text) => float.Parse(text.Replace('\u2212', '-').Replace('\u2013', '-'), CultureInfo.InvariantCulture);
        static string List(IEnumerable<(string name, double value)> all) => string.Join(", ", all.Select(one => one.name + " " + D(one.value)));
        static string D(double value) => Math.Abs(value) >= 100 ? N(value) : value.ToString("0.#", CultureInfo.InvariantCulture);
        static string N(double value, bool thousands = true) => Math.Round(value).ToString(thousands ? "#,0" : "0", CultureInfo.InvariantCulture);
    }
}
