using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ClaudeBridge
{
    // What the player chose in the guide window: plans, with what was expected and what came of it after a year, and the goal of the year.
    // One small file per city, choices-<city>.json, which goes on with an older save as the history does
    public class Choice
    {
        public string id, name, how;        // how: claude or player
        public int month;
        public double price, monthlyBefore, monthly;
        public string view;                 // Of the traffic
        public float[] at;
        public double loadBefore, low, high;
        public int population;
        public string result;               // After a year
        public double expected, cityLoad;   // Of the road, and of all roads together before
        public List<float[]> roads;         // The middle of each new road: is it there?
        public double? miss;                // How far the estimate was off, as a share of what the road can take. null: it can't be said
        public bool putBack;
        public List<JObject> undo;          // The plots as they were before
    }

    static class Choices
    {
        public const int Wait = 12;         // Months until the result
        const int Kept = 40;
        static List<Choice> all = new List<Choice>();
        public static Goal goal;
        public static string goalResult;
        static string path;

        class Saved { public int protocol = 1; public List<Choice> choices; public Goal goal; public string goalResult; }

        public static void Load(string folder, string cityName, int month)
        {
            all = new List<Choice>();
            goal = null;
            goalResult = null;
            path = Path.Combine(folder, CityHistory.CityFile("choices", cityName));
            if (!File.Exists(path)) return;
            Saved saved = JsonConvert.DeserializeObject<Saved>(File.ReadAllText(path));
            all = (saved.choices ?? new List<Choice>()).Where(one => one.month <= month).ToList(); // Later ones didn't happen in this save
            if (saved.goal != null && saved.goal.month <= month) { goal = saved.goal; goalResult = saved.goalResult; }
        }

        public static void Add(Choice choice, SGCodeMod mod)
        {
            all.RemoveAll(one => one.id == choice.id);
            all.Add(choice);
            if (all.Count > Kept) all.RemoveAt(0);
            Save(mod);
        }

        public static IReadOnlyList<Choice> Latest => Enumerable.Reverse(all).ToList();
        public static Choice Find(string id) => all.Find(one => one.id == id);

        public static void Take(Goal wanted, SGCodeMod mod) { goal = wanted; goalResult = null; Save(mod); }

        // The estimate next to what happened. city: how full all roads together are now. What the whole city's traffic did is taken out of it
        public static double? Miss(Choice one, double? load, double city, bool built) =>
            one.at == null || load == null || !built || one.putBack || one.cityLoad <= 0 || city <= 0 ? (double?)null : load.Value - one.expected * city / one.cityLoad;

        // How good the estimates were in this city
        public static (int count, double off, double bias) Record()
        {
            List<double> misses = all.Where(one => one.miss != null && !one.putBack).Select(one => one.miss.Value).ToList();
            return misses.Count == 0 ? (0, 0, 0) : (misses.Count, misses.Average(miss => Math.Abs(miss)), misses.Average());
        }

        public static string Told((int count, double off, double bias) record)
        {
            if (record.count == 0) return "no traffic estimate was checked in this city yet: the first check comes a year after a plan is built";
            string line = (record.count == 1 ? "the only checked estimate was " : record.count + " checked estimates were on average ") + Council.P(record.off) + " of a full road off";
            return line + (record.count >= 3 && Math.Abs(record.bias) > record.off / 2 ? record.bias > 0 ? ", mostly too hopeful" : ", mostly too gloomy" : "");
        }

        // Of a plan by the player only new roads can be seen
        static bool Built(Choice one) => one.roads == null || one.roads.Count == 0 ? one.how == "claude" : one.roads.All(road => SGModEdit.RoadAt(BridgeRunner.Anchor(new JArray(road[0], road[1]), "road")) >= 0);

        // load: how full the road there is now
        public static string Result(Choice one, double? load, double monthly, int population)
        {
            string traffic = one.view == "better" || one.view == "same" || one.view == "worse" ? "Expected: traffic " + one.view : null;
            if (one.at != null && traffic != null) traffic += ", the road " + Council.P(one.low) + " to " + Council.P(one.high) + " full. It was " + Council.P(one.loadBefore) + (load == null ? ", and that road is gone" : " and is now " + Council.P(load.Value));
            return (traffic == null ? "" : traffic + ". ") + "Result a month " + Council.Signed(one.monthlyBefore) + " then, " + Council.Signed(monthly) + " now; residents " + Council.N(one.population) + " to " + Council.N(population) + ", with everything else that changed";
        }

        public static void MonthStarted(int month, SGCodeMod mod)
        {
            bool changed = false;
            RoadNet net = null;
            if (!Traffic.Counted) return; // Just loaded: next month
            foreach (Choice one in all.Where(one => one.result == null && !one.putBack && month - one.month >= Wait))
            {
                net = net ?? Traffic.Net(new Dictionary<int, int>());
                double? load = one.at == null ? null : net.LoadAt(one.at);
                one.result = Result(one, load, Budget._.monthlyCashFlow, World._.population);
                one.miss = Miss(one, load, net.Load, Built(one));
                if (one.miss != null) one.result += ". Without the change in the whole city's traffic, the estimate was " + Council.P(Math.Abs(one.miss.Value)) + " of a full road " + (one.miss > 0 ? "too low" : "too high");
                changed = true;
            }
            if (goal != null && goalResult == null && month - goal.month >= Wait && CityHistory.Now(goal.field) is double now)
            {
                goalResult = goal.Met(now) ? "Reached: " + Year.Told(goal) : "Not reached: " + Year.Told(goal) + ", it is " + Year.N(goal.field, now);
                changed = true;
            }
            if (changed) Save(mod);
        }

        // What the traffic engineer remembers: the last plan that has a result
        public static string Memory() => all.Where(one => one.result != null && one.at != null).Select(one => "Last time, " + one.name + ": " + one.result.Split(new[] { ". Result" }, StringSplitOptions.None)[0].ToLowerInvariant()).LastOrDefault();

        public static void Save(SGCodeMod mod)
        {
            if (path == null) return;
            string text = JsonConvert.SerializeObject(new Saved { choices = all, goal = goal, goalResult = goalResult });
            BridgeFiles.Write(path, new JRaw(text), mod); // As text: the file is written on another thread
        }
    }
}
