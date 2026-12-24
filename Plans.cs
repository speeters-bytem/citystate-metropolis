using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ClaudeBridge
{
    // The plans of the planner: what a card holds, where the traffic goes, and what the council says. Numbers in, words out:
    // nothing of the game in here, so that it can be tested without it. PlanFacts.cs reads the numbers
    public class Shape { public string kind; public float[][] points; public bool closed; public string label; } // kind: road, change, remove, lot, stop, green

    public class Plan
    {
        public string id, name, summary;
        public string commands;             // As JSON text: exactly what the player sees is what is built
        public int steps;
        public List<Shape> shapes = new List<Shape>();
        public List<string> notes = new List<string>();    // What the figures leave out
        public List<string> problems = new List<string>(); // Steps the game refuses already now
        public bool unpriced;               // A step has no price
        public double price, monthly;
        public int homesLost, jobsLost, homes, jobs;       // homes: residents
        public double? wealth;
        public int green;                   // More above 0, less below
        public TrafficGuess traffic;
        public Dictionary<string, string> said = new Dictionary<string, string>(); // The council's sentences by the AI
        public List<Voice> council = new List<Voice>();
        public List<string> before, after;  // A plot as a map of cells
    }

    public class TrafficGuess
    {
        public string view = "unsure";      // better, same, worse or unsure
        public float[] at;                  // The road that changes most among the full ones
        public double before, after, low, high; // Its load: cars arriving against what it can take
        public bool cutOff;                 // Some trips have no way any more
        public double fullest;              // The fullest road that gets more cars

        // At least as wide as earlier estimates were wrong
        public void Widen(double miss)
        {
            if (at == null) return;
            low = Math.Max(0, Math.Min(low, after - miss));
            high = Math.Max(high, after + miss);
        }
    }

    // The roads as a net, with one edge for each direction. Real trips of people are sent along the quickest way, with the plan and without it
    public class RoadNet
    {
        public class Edge { public int from, to; public float length, capacity, arriving; public string key, old; public float[] at; public int lanes; public string control; } // control: Stop, Yield or Roundabout when others decide what gets through. old: the edge of today that it was, null for a new road
        public class Trip { public int from, to; public float weight = 1; }

        const float Speed = 12, Crossing = 5;  // m/s and seconds: only the comparison of ways matters
        public List<Edge> edges = new List<Edge>();
        public List<float[]> nodes = new List<float[]>();

        public RoadNet Copy() => new RoadNet { nodes = new List<float[]>(nodes), edges = edges.Select(one => new Edge { from = one.from, to = one.to, length = one.length, capacity = one.capacity, arriving = one.arriving, key = one.key, old = one.old, at = one.at, lanes = one.lanes, control = one.control }).ToList() };

        static float Seconds(Edge edge)
        {
            double load = edge.capacity > 0 ? Math.Min(1.5, edge.arriving / edge.capacity) : 0;
            return (float)(edge.length / Speed * (1 + load * load * load * load) + Crossing);
        }

        // Cars per edge, by its key, when everyone takes the quickest way. lost: the trips without one
        public Dictionary<string, float> Send(IEnumerable<Trip> trips, out float lost)
        {
            lost = 0;
            List<Edge>[] leaving = Enumerable.Range(0, nodes.Count).Select(_ => new List<Edge>()).ToArray();
            foreach (Edge edge in edges) leaving[edge.from].Add(edge);
            Dictionary<string, float> flow = new Dictionary<string, float>();
            foreach (var start in trips.GroupBy(trip => trip.from))
            {
                Edge[] by = Ways(start.Key, leaving);
                foreach (Trip trip in start)
                {
                    if (by[trip.to] == null && trip.to != trip.from) { lost += trip.weight; continue; }
                    for (int node = trip.to, steps = 0; node != trip.from && by[node] != null && steps < nodes.Count; node = by[node].from, steps++)
                    {
                        flow.TryGetValue(by[node].key, out float so);
                        flow[by[node].key] = so + trip.weight;
                    }
                }
            }
            return flow;
        }

        // Dijkstra: for every node the edge by which it is reached
        Edge[] Ways(int start, List<Edge>[] leaving)
        {
            float[] time = Enumerable.Repeat(float.MaxValue, nodes.Count).ToArray();
            Edge[] by = new Edge[nodes.Count];
            SortedSet<(float time, int node)> open = new SortedSet<(float, int)> { (0, start) };
            time[start] = 0;
            while (open.Count > 0)
            {
                (float now, int node) = open.Min;
                open.Remove(open.Min);
                foreach (Edge edge in leaving[node])
                {
                    float then = now + Seconds(edge);
                    if (then >= time[edge.to]) continue;
                    open.Remove((time[edge.to], edge.to));
                    time[edge.to] = then;
                    by[edge.to] = edge;
                    open.Add((then, edge.to));
                }
            }
            return by;
        }

        // A road that comes out halfway another one makes a crossing there: both directions of that road are cut in two
        public int Cut(string road, float x, float z, float freeLane)
        {
            int node = nodes.Count;
            nodes.Add(new[] { x, z });
            foreach (Edge edge in edges.Where(edge => edge.key.StartsWith(road + " ", StringComparison.Ordinal)).ToList())
            {
                float before = Apart(nodes[edge.from], nodes[node]), after = Apart(nodes[edge.to], nodes[node]), all = Math.Max(1, before + after), whole = edge.length;
                edges.Add(new Edge { from = edge.from, to = node, length = whole * before / all, capacity = edge.lanes * freeLane, arriving = edge.arriving, key = edge.key + " to x " + x + " z " + z, old = edge.old, at = edge.at, lanes = edge.lanes });
                edge.from = node;
                edge.length = whole * after / all;
            }
            return node;
        }

        // What gets through at a sign or a roundabout: drivers wait for a gap between the others. The usual formula of road engineers. Its times, and that about half of the others
        // cross their way, were set by 59 signs in a running city: most had hardly a queue, so it is rough close to full
        public static float Gap(string control, int lanes, double others, float freeLane)
        {
            double wait = control == "Stop" ? 5 : control == "Yield" ? 4.5 : 4.2, follow = control == "Stop" ? 2.7 : 2.5, flow = others / 60;
            double lane = flow < 1e-4 ? 60 / follow : 60 * flow * Math.Exp(-flow * wait) / (1 - Math.Exp(-flow * follow));
            return (float)(lanes * Math.Max(2, Math.Min(freeLane, lane)));
        }

        // After the roads and signs of a crossing are known
        public void Signs(int node, float freeLane)
        {
            List<Edge> here = edges.Where(edge => edge.to == node).ToList();
            foreach (Edge edge in here.Where(edge => edge.control != null))
                edge.capacity = Gap(edge.control, edge.lanes, edge.control == "Roundabout" ? here.Where(other => other != edge).Sum(other => (double)other.arriving) / 2 : here.Where(other => other.control == null).Sum(other => (double)other.arriving) / 2, freeLane);
        }

        // How full the busiest direction of the road in this place is, and all roads together
        public double? LoadAt(float[] at)
        {
            List<Edge> here = edges.Where(edge => edge.capacity > 0 && Math.Abs(edge.at[0] - at[0]) < 3 && Math.Abs(edge.at[1] - at[1]) < 3).ToList();
            return here.Count == 0 ? (double?)null : here.Max(edge => edge.arriving / (double)edge.capacity);
        }
        public double Load { get { double room = edges.Sum(edge => (double)edge.capacity); return room <= 0 ? 0 : edges.Sum(edge => (double)edge.arriving) / room; } }

        static float Apart(float[] a, float[] b) => (float)Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]));

        public int Nearest(float x, float z, float within)
        {
            int best = -1;
            double closest = within;
            for (int i = 0; i < nodes.Count; i++)
            {
                double distance = Math.Sqrt((nodes[i][0] - x) * (nodes[i][0] - x) + (nodes[i][1] - z) * (nodes[i][1] - z));
                if (distance <= closest) { closest = distance; best = i; }
            }
            return best;
        }

        const double Full = 0.85, Differs = 0.1;
        const int FewTrips = 30, Rounds = 5;

        // trips: a sample of those that are made now. extra: those that the plan adds, in the same measure
        public static TrafficGuess Compare(RoadNet now, RoadNet then, List<Trip> trips, List<Trip> extra)
        {
            TrafficGuess guess = new TrafficGuess();
            if (trips.Count < FewTrips || now.edges.Count == 0) return guess;
            Dictionary<string, float> was = now.Send(trips, out float lostBefore);
            // The sample stands for all cars: the counted cars say how many
            double counted = now.edges.Sum(edge => (double)edge.arriving), sampled = now.edges.Sum(edge => was.TryGetValue(edge.key, out float cars) ? cars : 0);
            if (sampled <= 0 || counted <= 0) return guess;
            double scale = counted / sampled, stressBefore = 0, stressAfter = 0, most = 0;
            Dictionary<string, Edge> old = now.edges.ToDictionary(edge => edge.key);
            foreach (Edge edge in now.edges.Where(edge => edge.capacity > 0)) stressBefore += Stress(edge.arriving, edge.capacity);
            // Not everybody takes the new way: it fills up too. Each round a part of the drivers looks again at how full the roads are now
            List<Trip> all = trips.Concat(extra).ToList();
            Dictionary<string, float> will = new Dictionary<string, float>();
            Dictionary<Edge, float> today = then.edges.ToDictionary(edge => edge, edge => edge.arriving);
            float lostAfter = 0;
            for (int round = 1; round <= Rounds; round++)
            {
                Dictionary<string, float> flow = then.Send(all, out float lost);
                lostAfter = lost;
                foreach (Edge edge in then.edges)
                {
                    flow.TryGetValue(edge.key, out float cars);
                    will.TryGetValue(edge.key, out float so);
                    will[edge.key] = so + (cars - so) / round;
                    float before = 0;
                    if (edge.old != null) was.TryGetValue(edge.old, out before);
                    edge.arriving = (float)Math.Max(0, today[edge] + (will[edge.key] - before) * scale);
                }
            }
            foreach (Edge edge in then.edges)
            {
                float before = 0;
                if (edge.old != null) was.TryGetValue(edge.old, out before);
                will.TryGetValue(edge.key, out float after);
                double arriving = edge.arriving;
                if (edge.capacity <= 0) continue;
                stressAfter += Stress(arriving, edge.capacity);
                double load = arriving / edge.capacity, loadBefore = edge.old == null || !old.TryGetValue(edge.old, out Edge same) || same.capacity <= 0 ? 0 : same.arriving / (edge.key == edge.old ? same.capacity : edge.capacity);
                if (after > before && load > guess.fullest) guess.fullest = load;
                // The road worth naming: full before or after, and changed the most
                double weight = Math.Abs(load - loadBefore) * (Math.Max(load, loadBefore) >= Full ? 3 : 1) * Math.Max(1, edge.capacity / 20);
                if (Math.Abs(load - loadBefore) < 0.03 || weight <= most) continue;
                most = weight;
                guess.at = edge.at;
                guess.before = loadBefore;
                guess.after = load;
            }
            double margin = Math.Max(0.05, Math.Abs(guess.after - guess.before) / 3);
            guess.low = Math.Max(0, guess.after - margin);
            guess.high = guess.after + margin;
            double scaleOf = Math.Max(Math.Max(stressBefore, stressAfter), 1);
            guess.view = Math.Abs(stressAfter - stressBefore) / scaleOf < Differs || Math.Abs(stressAfter - stressBefore) < 1 ? "same" : stressAfter < stressBefore ? "better" : "worse";
            guess.cutOff = lostAfter > lostBefore + 0.005 * all.Sum(trip => trip.weight);
            if (guess.cutOff) guess.view = "worse";
            return guess;
        }

        static double Stress(double arriving, double capacity) => Math.Max(0, arriving - Full * capacity);
    }

    // A bus line that isn't there yet, by the game's own rules for who takes the bus
    public class BusLoop
    {
        const float Walk = 1.3f, Ride = 12; // m/s, as TrafficNetwork.PathfindByBus
        readonly float[][] stops;
        readonly float[] along;             // Metres from the first stop
        readonly float length, wait;

        public BusLoop(float[][] stops, float length, float wait)
        {
            this.stops = stops;
            this.wait = wait;
            along = new float[stops.Length];
            float Leg(int i) { float[] a = stops[i], b = stops[(i + 1) % stops.Length]; return (float)Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1])); }
            float straight = Math.Max(1, Enumerable.Range(0, stops.Length).Sum(Leg)), longer = Math.Max(1, length / straight);
            for (int i = 1; i < stops.Length; i++) along[i] = along[i - 1] + Leg(i - 1) * longer;
            this.length = straight * longer;
        }

        // Seconds from door to door with the best pair of stops; null when there is none within reach
        public float? Seconds(float[] home, float[] work, float reach)
        {
            float? best = null;
            float Far(float[] a, float[] b) => Math.Abs(a[0] - b[0]) + Math.Abs(a[1] - b[1]);
            for (int i = 0; i < stops.Length; i++)
            {
                float there = Far(stops[i], home);
                if (there > reach) continue;
                for (int j = 0; j < stops.Length; j++)
                {
                    float from = Far(stops[j], work), ride = along[j] - along[i];
                    if (j == i || from > reach) continue;
                    float all = (there + from) / Walk + wait + (ride < 0 ? ride + length : ride) / Ride;
                    if (best == null || all < best) best = all;
                }
            }
            return best;
        }

        // luck: the game's three fixed numbers of a household, from 0 to 1. drive: seconds by car with finding a place to park
        public static bool Takes(float seconds, float drive, int wealth, float willing, float open, float patience) => willing >= 0.1f && open < (wealth > 2 ? 0.6f : 0.9f) && seconds < drive * (4 - 2.5f * patience);
    }

    // ---------------------------------------------------------------- The council

    public class Voice { public string who, view, text; } // view: for, against or unsure

    public class CouncilFacts
    {
        public double balance, monthly;
        public int residents;
        public string memory;               // What came of an earlier plan
        public List<(string kind, double used, double capacity)> services = new List<(string, double, double)>();
    }

    // Three advisors who each look at one thing. The figures decide whether they are for or against; the AI may only put it in other words
    public static class Council
    {
        public const string Treasurer = "Treasurer", Engineer = "Traffic engineer", Advocate = "Residents' advocate";
        public const double Reserve = 100000, ServiceFull = 0.95;  // The player's own limits

        public static List<Voice> Judge(Plan plan, CouncilFacts facts)
        {
            List<Voice> all = new List<Voice> { Money(plan, facts), Traffic(plan, facts), People(plan, facts) };
            foreach (Voice voice in all)
                if (plan.said.TryGetValue(voice.who, out string said) && !string.IsNullOrWhiteSpace(said)) voice.text = said.Trim().TrimEnd('.') + " (" + Short(voice.text) + ")";
            return all;
        }

        // The number stays with it, whatever the AI writes
        static string Short(string text) { int end = text.IndexOf(". ", StringComparison.Ordinal); return (end < 0 ? text : text.Substring(0, end)).TrimEnd('.'); }

        static Voice Money(Plan plan, CouncilFacts facts)
        {
            double left = facts.balance - plan.price, monthly = facts.monthly + plan.monthly;
            string figures = N(left) + " stays in the bank and the month ends at " + Signed(monthly);
            bool costs = plan.price > 0 || plan.monthly < 0;
            string view = plan.unpriced ? "unsure" : monthly < 0 && plan.monthly < 0 || left < Reserve && plan.price > 0 ? "against" : "for";
            return new Voice { who = Treasurer, view = view, text = figures + (plan.unpriced ? ". Not every step has a price yet" : view == "against" ? monthly < 0 && plan.monthly < 0 ? ". We would lose money every month" : ". That is below our reserve of " + N(Reserve) : costs ? ". We can carry that" : ". It costs us nothing") };
        }

        static Voice Traffic(Plan plan, CouncilFacts facts)
        {
            TrafficGuess guess = plan.traffic;
            if (guess == null || guess.view == "unsure") return new Voice { who = Engineer, view = "unsure", text = "Too few cars were counted to say what this does" };
            if (guess.cutOff) return new Voice { who = Engineer, view = "against", text = "Some people can no longer drive to their work: the plan cuts their road off" };
            string road = guess.at == null ? "" : "the road at x " + N(guess.at[0], false) + ", z " + N(guess.at[1], false) + " goes from " + P(guess.before) + " to about " + P(guess.low) + " to " + P(guess.high) + " full";
            string where = road == "" ? "No road changes much" : char.ToUpperInvariant(road[0]) + road.Substring(1);
            // Close to full but not surely: no firm opinion on a rough figure
            string view = guess.view == "worse" || guess.fullest >= 1.1 ? "against" : guess.view == "better" ? "for" : guess.fullest >= 0.95 ? "unsure" : "for";
            return new Voice { who = Engineer, view = view, text = where + (guess.fullest >= 0.95 ? ". The fullest road that gets more cars reaches about " + P(guess.fullest) : guess.view == "better" ? ". Queues get shorter" : ". No new jam in sight") + (facts.memory == null ? "" : ". " + facts.memory) };
        }

        static Voice People(Plan plan, CouncilFacts facts)
        {
            if (plan.homesLost > 0) return new Voice { who = Advocate, view = "against", text = N(plan.homesLost) + (plan.homesLost == 1 ? " person loses" : " people lose") + " their home" };
            double growth = facts.residents > 0 ? (facts.residents + (double)plan.homes) / facts.residents : 1;
            var fullest = facts.services.Where(one => one.capacity > 0).Select(one => (one.kind, load: one.used * growth / one.capacity)).OrderByDescending(one => one.load).FirstOrDefault();
            string full = fullest.kind == null ? "" : "All places together, " + fullest.kind + " gets " + P(fullest.load) + " full";
            if (plan.homes > 0 && fullest.load > ServiceFull) return new Voice { who = Advocate, view = "against", text = full + ". Build places for them first" };
            if (plan.green < 0) return new Voice { who = Advocate, view = "against", text = "Greenery goes away. Homes near it get less pleasant" };
            if (plan.jobsLost > plan.jobs) return new Voice { who = Advocate, view = "unsure", text = N(plan.jobsLost - plan.jobs) + " jobs go. Those people must find other work" };
            if (plan.homes > 0) return new Voice { who = Advocate, view = "for", text = "Room for about " + N(plan.homes) + " people, and nobody has to move" + (full == "" ? "" : ". " + full) };
            return new Voice { who = Advocate, view = "for", text = "Nobody loses their home" + (plan.green > 0 ? ". It gets greener" : "") };
        }

        // ---------------------------------------------------------------- The figures of a card, always in the same order

        public static string Figures(Plan plan)
        {
            string traffic = plan.traffic == null || plan.traffic.view == "unsure" ? "not known" : plan.traffic.view;
            string line = "Price " + (plan.unpriced ? "at least " : "") + N(plan.price) + "  |  A month " + Signed(plan.monthly) + "  |  Traffic " + traffic;
            if (plan.homes != 0 || plan.homesLost != 0) line += "  |  Residents " + (plan.homes > 0 ? "+" + N(plan.homes) : "") + (plan.homes > 0 && plan.homesLost > 0 ? ", " : "") + (plan.homesLost > 0 ? "-" + N(plan.homesLost) : "");
            if (plan.jobs != 0 || plan.jobsLost != 0) line += "  |  Jobs " + (plan.jobs > 0 ? "+" + N(plan.jobs) : "") + (plan.jobs > 0 && plan.jobsLost > 0 ? ", " : "") + (plan.jobsLost > 0 ? "-" + N(plan.jobsLost) : "");
            if (plan.wealth != null && Math.Abs(plan.wealth.Value) >= 0.05) line += "  |  Wealth " + (plan.wealth > 0 ? "up" : "down");
            return line;
        }

        public static string Signed(double value) => (value < 0 ? "-" : "+") + N(Math.Abs(value));
        public static string P(double share) => Math.Round(share * 100).ToString(CultureInfo.InvariantCulture) + "%";
        public static string N(double value, bool thousands = true) => Math.Round(value).ToString(thousands ? "#,0" : "0", CultureInfo.InvariantCulture);
    }
}
