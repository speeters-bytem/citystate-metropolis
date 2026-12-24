using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

// How much traffic each road carries against what it can take, and how long its queues are, per direction, from the cars themselves.
// The game's own flow figure is the average speed of at most eight cars per lane, blended in slowly, and starts at "free" on a new road:
// it says that a road is jammed, not that it is about to. One game month is 60 seconds of driving, so a minute here is a month.
namespace ClaudeBridge
{
    static class Traffic
    {
        const int TicksBetween = 60;        // One second of driving
        const float TicksPerMinute = 3600;
        const int Window = 60;              // Samples in an average
        const int Enough = 60;              // Samples before a road is judged
        const float Slow = 2;               // m/s; slower is standing in a queue
        const float QueueGap = 25;          // Metres. A larger space ends the queue. Cars that drive off keep up to 21 m by the game's following rule
        const float QueuePerCar = 15;       // Metres of road per car, at most, in a queue
        const float ShortRoad = 40;         // Metres. A single car fills a shorter road
        const int NodesPerRoad = 20;

        // Road capacity: the same method and numbers as capacity.py. Change both together
        const float PerGreenSecond = 0.70f, LongestGreen = 25, LightChange = 5, CarSpace = 6, FreeLane = 40, WarnLoad = 0.85f;

        // A warning by the queue, for ends without a known capacity. Estimates: the history file is there to test them against
        const float QueueSoon = 0.5f, BlockedOften = 0.25f, Jammed = 0.3f, LockedOften = 0.5f, LockedPass = 0.25f;
        const int MostWarnings = 6;

        class Direction
        {
            public int lanes, samples, entered, passed;     // entered and passed: cars since the city was loaded
            public float length, cars, queue, blocked, arriving, passing, carLength;
            public int enteredBefore, passedBefore, carsNow;
            public float queueNow;
            public float? capacity;                         // Cars per minute; null at a stop or yield sign, where the other road decides
            public string crossing;
            public float? Load => capacity > 0 ? arriving / capacity : null;
            public float Room => lanes * length / CarSpace;
            // Full, and still hardly a car gets through: the light isn't what stops them, there is no room behind it
            public bool Locked => blocked >= LockedOften && capacity > 0 && passing < LockedPass * capacity;
        }
        class Road { public string key; public Vector3 middle; public float length; public Direction[] to = { new Direction(), new Direction() }; } // 0: towards its start, 1: towards its end
        class Lights { public float?[] green; public int start = -1; } // Seconds of green per phase, as measured
        struct Car { public int lane; public float toEnd, length, distance, speed; }

        static readonly Dictionary<int, Road> roads = new Dictionary<int, Road>();
        static readonly List<Car> cars = new List<Car>();
        static readonly Dictionary<string, int> announced = new Dictionary<string, int>();
        static readonly Dictionary<int, Lights> lights = new Dictionary<int, Lights>();
        static int[] lastPlace = new int[0];    // Per car: road x 2 + side + 1 at the last sample, 0 for elsewhere
        static int nextTick, lastTick;
        static People people = new People();

        public static int Tick => lastTick;

        public static void Reset()
        {
            roads.Clear();
            announced.Clear();
            lights.Clear();
            lastPlace = new int[0];
            nextTick = lastTick = 0;
            people = new People();
        }

        // Cars per minute that get through a green light in one direction. others: the green seconds of the other phases
        public static float Capacity(int lanes, float green, IEnumerable<float> others) =>
            lanes * Mathf.Max(0, PerGreenSecond * (green - 1)) * 60 / (green + LightChange + others.Sum(other => other + LightChange));

        // Only inside TrafficUpdated: at any other time the game's own threads write to the cars
        public static void Sample()
        {
            if (TrafficManager.gameTick < nextTick && nextTick - TrafficManager.gameTick <= TicksBetween) return;
            int elapsed = lastTick == 0 ? 0 : TrafficManager.gameTick - lastTick;
            lastTick = TrafficManager.gameTick;
            nextTick = lastTick + TicksBetween;
            TrafficNode[] nodes = TrafficManager.allNodes;
            if (nodes == null || !TrafficManager.allAgents.IsCreated) return;

            cars.Clear();
            ReadOnlySpan<TrafficAgent> agents = TrafficManager.allAgents.AsReadOnlySpan();
            int count = Math.Min(agents.Length, TrafficManager._.allAgents_nextAvailableIndex);
            bool fresh = lastPlace.Length == 0;
            People now = new People();
            if (lastPlace.Length < agents.Length) Array.Resize(ref lastPlace, agents.Length);
            for (int i = 0; i < count; i++)
            {
                ref readonly TrafficAgent agent = ref agents[i];
                now.Add(agent, lastTick);
                int before = lastPlace[i], place = 0;
                bool driving = agent.state == AgentState.Active || agent.state == AgentState.AtRedLight || agent.state == AgentState.AtTransitStop;
                if (driving && agent.start.x >= 0 && TrafficManager.IsRoadEdge(agent.start, agent.destination)) // Otherwise it is on a crossing
                {
                    int lane = agent.destination.x * NodesPerRoad + agent.destination.y;
                    if (lane >= 0 && lane < nodes.Length && nodes[lane].exists && nodes[lane].commute == 0) // Not on a pavement, bus or cycle lane
                    {
                        place = agent.destination.x * 2 + (agent.destination.y >= 10 ? 1 : 0) + 1;
                        cars.Add(new Car { lane = lane, distance = agent.distance, toEnd = (1 - agent.percentTraveled) * agent.distance, length = agent.vehicleLength, speed = agent.speed });
                    }
                }
                lastPlace[i] = place;
                if (fresh || place == before) continue;
                if (place > 0 && Side(place) is Direction to) to.entered++;
                if (before > 0 && driving && Side(before) is Direction from) from.passed++; // A car that parks halfway doesn't pass the end
            }
            people = now;
            for (int i = count; i < lastPlace.Length; i++) lastPlace[i] = 0;
            cars.Sort((a, b) => a.lane != b.lane ? a.lane.CompareTo(b.lane) : a.toEnd.CompareTo(b.toEnd));

            WatchLights();
            int next = 0;
            for (int index = 0; index < SGModEdit.RoadSlots; index++)
            {
                SplineComputer spline = RoadManager._.GetRoad(index);
                if (spline == null || spline.roadData == null) { roads.Remove(index); continue; }
                Vector3 start = spline.roadData.bezierPoints[0].position, end = spline.roadData.bezierPoints[1].position;
                string key = Key(start, end);
                if (!roads.TryGetValue(index, out Road road) || road.key != key) roads[index] = road = new Road { key = key }; // A slot is used again for another road
                road.length = spline.roadData.splineLength;
                BezierPoint[] curve = spline.roadData.bezierPoints;
                road.middle = (start + 3 * curve[0].tangent2 + 3 * curve[1].tangent0 + end) / 8;
                for (int side = 0; side < 2; side++)
                {
                    Direction seen = new Direction { length = road.length };
                    for (int node = side == 0 ? 5 : 10; node < (side == 0 ? 10 : 15); node++)
                    {
                        int lane = index * NodesPerRoad + node;
                        while (next < cars.Count && cars[next].lane < lane) next++;
                        if (!CarLane(lane)) continue;
                        int first = next;
                        while (next < cars.Count && cars[next].lane == lane) next++;
                        AddLane(seen, first, next);
                    }
                    Blend(road.to[side], seen, elapsed);
                    LookAhead(road.to[side], index, side, side == 0 ? spline.roadData.intersections.x : spline.roadData.intersections.y);
                }
            }
        }

        static Direction Side(int place) => roads.TryGetValue((place - 1) / 2, out Road road) ? road.to[(place - 1) % 2] : null;

        // A green light ends with five seconds of yellow and red: a look each second sees every one of them
        static void WatchLights()
        {
            for (int i = 0; i < Math.Min(SGModEdit.JunctionSlots, TrafficManager.signals.Length); i++)
            {
                Signal signal = TrafficManager.signals[i];
                if (signal.phaseCount == 0) { lights.Remove(i); continue; }
                if (!lights.TryGetValue(i, out Lights known) || known.green.Length != signal.phaseCount) lights[i] = known = new Lights { green = new float?[signal.phaseCount] };
                if (signal.greenEndTick > lastTick || signal.greenStartTick == known.start || signal.phase >= signal.phaseCount) continue;
                known.start = signal.greenStartTick;
                float seconds = (signal.greenEndTick - signal.greenStartTick) / 60f;
                if (seconds <= 0) continue;
                float? before = known.green[signal.phase];
                known.green[signal.phase] = before == null ? seconds : before + (seconds - before) * 0.3f;
            }
        }

        // What a driver meets at that end: Light, Stop, Yield, Free (right of way), Highway (ramp or merge), Bend (no crossing) or DeadEnd.
        // A busy road gets the longest green; the other phases count with the green they had lately
        static void LookAhead(Direction to, int road, int side, int index)
        {
            to.capacity = null;
            to.crossing = null;
            RoadIntersection junction = RoadManager._.GetIntersection(index);
            if (junction == null) return;
            int branch = junction.splinesBranch.IndexOf(new Vector2Int(road, side));
            bool known = junction.branchControl != null && branch >= 0 && branch < junction.branchControl.Length;
            to.crossing = junction.splinesBranch.Count < 2 ? "DeadEnd" : junction.HasHighwayLayout ? "Highway" : junction.splinesBranch.Count == 2 ? "Bend" : known ? ((JunctionControl)junction.branchControl[branch]).ToString() : "Free";
            if (to.crossing == "Light")
            {
                if (!lights.TryGetValue(index, out Lights seen) || branch >= junction.branchPhase.Length) return;
                int own = junction.branchPhase[branch];
                to.capacity = Capacity(to.lanes, LongestGreen, seen.green.Where((_, phase) => phase != own).Select(green => green ?? LongestGreen));
            }
            else if (to.crossing == "Free" || to.crossing == "Bend" || to.crossing == "Highway") to.capacity = to.lanes * FreeLane;
        }

        static void AddLane(Direction road, int from, int to)
        {
            road.lanes++;
            if (from == to) return;
            // The queue runs from the end of the road to the last car that stands, as long as the cars are close together.
            // Those in front may be driving off already: the light has just turned green.
            // A slow car behind cars that drive freely is no queue: it has just come round the corner. Those are 20 m apart, a queue is denser
            float length = cars[from].distance, queue = 0, tail = 0;
            bool close = true;
            for (int i = from; i < to; i++)
            {
                Car car = cars[i];
                road.carLength += car.length;
                close &= car.toEnd - tail <= QueueGap;
                tail = Mathf.Max(tail, car.toEnd + car.length);
                if (close && car.speed < Slow && tail <= (i - from + 1) * QueuePerCar) queue = tail;
            }
            queue = Mathf.Min(queue, length);
            road.cars += to - from;
            road.queue = Mathf.Max(road.queue, queue);
            if (length >= ShortRoad && queue > length - 10) road.blocked = 1; // No room for another car: the crossing behind it fills up
        }

        static void Blend(Direction average, Direction now, int elapsed)
        {
            average.samples++;
            average.lanes = now.lanes;
            average.length = now.length;
            average.carsNow = (int)now.cars;
            average.queueNow = now.queue;
            float share = 1f / Math.Min(average.samples, Window);
            if (now.cars > 0) average.carLength = average.carLength == 0 ? now.carLength / now.cars : Mathf.Lerp(average.carLength, now.carLength / now.cars, share);
            average.cars += (now.cars - average.cars) * share;
            average.queue += (now.queue - average.queue) * share;
            average.blocked += (now.blocked - average.blocked) * share;
            if (elapsed <= 0) return;
            average.arriving += ((average.entered - average.enteredBefore) * TicksPerMinute / elapsed - average.arriving) * share;
            average.passing += ((average.passed - average.passedBefore) * TicksPerMinute / elapsed - average.passing) * share;
            average.enteredBefore = average.entered;
            average.passedBefore = average.passed;
        }

        public static string Key(Vector3 a, Vector3 b)
        {
            int ax = Mathf.RoundToInt(a.x), az = Mathf.RoundToInt(a.z), bx = Mathf.RoundToInt(b.x), bz = Mathf.RoundToInt(b.z);
            return ax < bx || (ax == bx && az <= bz) ? ax + "," + az + " to " + bx + "," + bz : bx + "," + bz + " to " + ax + "," + az;
        }

        // The raw numbers of one road for state.json
        public static object Export(int index, int side)
        {
            if (!roads.TryGetValue(index, out Road road) || road.to[side].lanes == 0) return null;
            Direction to = road.to[side];
            to.lanes = Lanes(index, side); // A road can have changed since the last look, or while the game is paused
            float extra = to.arriving - (to.capacity ?? float.MaxValue);
            return new
            {
                to.lanes, to.crossing, to.carsNow, queueNow = Round(to.queueNow), locked = to.Locked, cars = Round(to.cars), room = Round(to.Room), queue = Round(to.queue), blocked = Round(to.blocked), carLength = Round(to.carLength),
                arrivingPerMinute = Round(to.arriving), passingPerMinute = Round(to.passing), capacityPerMinute = to.capacity == null ? (double?)null : Round(to.capacity.Value),
                load = to.Load == null ? (double?)null : Round(to.Load.Value), secondsUntilBlocked = extra > 0 ? Round(60 * to.Room / extra) : (double?)null,
                entered = to.entered, passed = to.passed, to.samples
            };
        }

        // Lanes arrive at nodes 5 to 9 at the start of a road, and at 10 to 14 at its end
        static bool CarLane(int lane) => lane < TrafficManager.allNodes.Length && TrafficManager.allNodes[lane].exists && TrafficManager.allNodes[lane].commute == 0 && TrafficManager.allNodes[lane].Arrives;
        static int Lanes(int road, int side) => Enumerable.Range(road * NodesPerRoad + (side == 0 ? 5 : 10), 5).Count(CarLane);

        public const float NewRoadLane = 14.5f;             // Cars a minute per lane at lights with one other busy phase: Capacity(1, 25, {25}) rounded down
        public const float FreePerLane = FreeLane;
        public static float AtLights(int lanes, int phases) => Capacity(lanes, LongestGreen, Enumerable.Repeat(LongestGreen, Math.Max(0, phases - 1)));

        // Whether the cars were counted long enough since the city was loaded
        public static bool Counted => roads.Values.Any(road => road.to.Any(to => to.lanes > 0 && to.samples >= Enough));

        // The roads with their counted cars, for the planner. nodes: the place of each junction in the net
        public static RoadNet Net(Dictionary<int, int> nodes)
        {
            RoadNet net = new RoadNet();
            for (int i = 0; i < SGModEdit.JunctionSlots; i++)
                if (SGModEdit.TryGetJunction(i, out SGModEdit.Junction junction)) { nodes[i] = net.nodes.Count; net.nodes.Add(new[] { junction.center.x, junction.center.z }); }
            foreach (KeyValuePair<int, Road> pair in roads)
            {
                if (!SGModEdit.TryGetRoad(pair.Key, out SGModEdit.Road road) || !nodes.TryGetValue(road.startJunction, out int start) || !nodes.TryGetValue(road.endJunction, out int end)) continue;
                for (int side = 0; side < 2; side++)
                {
                    Direction to = pair.Value.to[side];
                    if (to.lanes == 0) continue;
                    string key = pair.Value.key + " " + side;
                    // At a sign or roundabout the others decide: see Signs below
                    net.edges.Add(new RoadNet.Edge { from = side == 0 ? end : start, to = side == 0 ? start : end, length = Mathf.Max(1, pair.Value.length), lanes = to.lanes, capacity = to.capacity ?? to.lanes * NewRoadLane,
                        arriving = to.samples < Enough ? 0 : to.arriving, key = key, old = key, at = new[] { pair.Value.middle.x, pair.Value.middle.z },
                        control = RoadManager._.GetIntersection(side == 0 ? road.startJunction : road.endJunction) is RoadIntersection ahead && ahead.IsRoundabout ? "Roundabout" : to.crossing == "Stop" || to.crossing == "Yield" ? to.crossing : null });
                }
            }
            foreach (int node in net.edges.Where(edge => edge.control != null).Select(edge => edge.to).Distinct().ToList()) net.Signs(node, FreeLane);
            return net;
        }

        static double Round(float value) => Math.Round(value, 2);

        // ---------------------------------------------------------------- People

        // What the people with a job, or on a trip, do at this moment. One for each household that travels
        class People
        {
            const int Months = 13;                          // A stay lasts at most 12 months; the last one counts everything later
            int driving, walking, cycling, waitingForBus, onBus, parking, atHome, atWork, elsewhere, otherVehicles, buses;
            readonly int[] fromHome = new int[Months], fromWork = new int[Months];

            public void Add(in TrafficAgent agent, int tick)
            {
                if (agent.state == AgentState.Empty || agent.state == AgentState.Outdated) return;
                bool moving = agent.state == AgentState.Active || agent.state == AgentState.AtRedLight || agent.state == AgentState.AtTransitStop || agent.state == AgentState.RoadsidePause;
                if (agent.commute == (byte)Commute.Bus || agent.commute == (byte)Commute.Train) { if (moving) buses++; return; }
                if (agent.householdType != 0) { if (moving) otherVehicles++; return; } // Deliveries and services
                if (agent.state == AgentState.WaitingAtStop) waitingForBus++;
                else if (agent.state == AgentState.RidingTransit) onBus++;
                else if (agent.state == AgentState.Local) parking++;
                else if (moving) { if (agent.commute == (byte)Commute.Walker) walking++; else if (agent.commute == (byte)Commute.Bike) cycling++; else driving++; }
                else if (agent.state == AgentState.Parked)
                {
                    // goingToWork tells the next trip: someone at home goes out next
                    int month = Mathf.Clamp((int)((agent.waitUntilTick - tick) / TicksPerMinute), 0, Months - 1);
                    if (agent.goingToWork) { atHome++; fromHome[month]++; }
                    else if (agent.activity == Activity.None) { atWork++; fromWork[month]++; }
                    else elsewhere++;
                }
            }

            public object Export() => new
            {
                driving, walking, cycling, waitingForBus, onBus, parking, atHome, atWork, elsewhere, otherVehicles, buses,
                leavingHome = fromHome, leavingWork = fromWork
            };
        }

        public static object ExportPeople() => lastTick == 0 ? null : people.Export();

        // ---------------------------------------------------------------- Warnings

        class Alert { public string key, text; public Vector3 at; public int level; public float weight; }

        static List<Alert> Look()
        {
            List<Alert> all = new List<Alert>();
            foreach (KeyValuePair<int, Road> pair in roads)
            {
                Road road = pair.Value;
                if (road.length < ShortRoad) continue;
                foreach (Direction to in road.to)
                {
                    if (to.lanes == 0 || to.samples < Enough) continue;
                    float queue = to.queue / road.length, load = to.Load ?? 0, flow = pair.Key < TrafficNetwork.roadFlows.Length ? TrafficNetwork.roadFlows[pair.Key] : 1;
                    // A jammed road lets no more cars in, so its load can look low: the queue tells it then
                    int level = to.blocked >= BlockedOften ? 2 : load >= WarnLoad || queue >= QueueSoon ? 1 : 0;
                    if (level == 0) continue;
                    string text = "Road at [" + Mathf.RoundToInt(road.middle.x) + ", " + Mathf.RoundToInt(road.middle.z) + "] ";
                    string line = "a queue of " + Mathf.RoundToInt(to.queue) + " of its " + Mathf.RoundToInt(road.length) + " m";
                    // Few cars reach a full road: how many get through tells more than how many arrive
                    string through = to.capacity > 0 ? Percent(Mathf.Min(1, to.passing / to.capacity.Value)) + " of the cars it can take get through" : null;
                    if (to.Locked) text += "is locked: full " + Percent(to.blocked) + " of the time, and only " + through + ". The jam probably starts further on.";
                    else if (level == 2) text += "is full " + Percent(to.blocked) + " of the time and blocks the crossing behind it, with " + line + (through == null ? "." : ". " + through + ".");
                    else text += (load >= WarnLoad ? "gets " + Percent(load) + " of the cars it can take, with " : "has ") + line + (flow < Jammed ? ". Traffic on it is jammed." : load > 1 ? ". The queue keeps growing." : ". It is close to a jam.");
                    all.Add(new Alert { key = road.key, at = road.middle, text = text, level = level, weight = level * 10 + (to.Locked ? 5 : 0) + Mathf.Max(load, queue) });
                }
            }
            // The worst direction speaks for the road
            return all.OrderByDescending(alert => alert.weight).GroupBy(alert => alert.key).Select(group => group.First()).ToList();
        }

        static string Percent(float share) => Mathf.RoundToInt(share * 100) + "%";

        public static string[] Warnings()
        {
            List<Alert> all = Look();
            List<string> lines = all.Take(MostWarnings).Select(alert => alert.text).ToList();
            if (all.Count > MostWarnings) lines.Add("And " + (all.Count - MostWarnings) + " more roads that are jammed or close to it.");
            return lines.ToArray();
        }

        public static void ForOverview(TipFacts facts)
        {
            List<Alert> all = Look(); // The worst first
            facts.jammed = all.Count(alert => alert.level == 2);
            facts.busy = all.Count - facts.jammed;
            if (all.Count > 0) facts.worstRoad = new[] { all[0].at.x, all[0].at.z };
        }

        // The text of the warning without the place it starts with
        public static List<DetailFacts.Place> ForDetails() => Look().Select(alert =>
        {
            string text = alert.text.Substring(alert.text.IndexOf(']') + 1).Trim();
            return new DetailFacts.Place { kind = "road", why = char.ToUpperInvariant(text[0]) + text.Substring(1), level = alert.level, at = new[] { alert.at.x, alert.at.z } };
        }).ToList();

        // On the player's screen, once per road and again when it gets worse or comes back
        public static void Announce(bool show)
        {
            List<Alert> all = Look();
            List<string> news = all.Where(alert => !announced.TryGetValue(alert.key, out int level) || alert.level > level).Select(alert => alert.text).ToList();
            announced.Clear();
            foreach (Alert alert in all) announced[alert.key] = alert.level;
            if (!show || news.Count == 0) return;
            SGModAPI.Notify(string.Join("\n", news.Take(2)) + (news.Count > 2 ? "\nAnd " + (news.Count - 2) + " more roads." : ""), 8);
        }

        // ---------------------------------------------------------------- History

        // Per road, the figures at the end of each month, in traffic-<city>.json. A road is known by its two ends: indices change
        public static class History
        {
            const int Months = 60;

            class Line { public List<int> months = new List<int>(); public List<float[]> values = new List<float[]>(); }

            static readonly Dictionary<string, Line> lines = new Dictionary<string, Line>();
            static readonly string[] fields = { "flow", "load", "queue", "blocked", "cars", "passingPerMinute" };
            static string path;

            public static string FileName => path == null ? null : Path.GetFileName(path);

            // An older save starts again from its own month
            public static void Load(string folder, string cityName, int month)
            {
                lines.Clear();
                string name = new string((cityName ?? "").Where(char.IsLetterOrDigit).ToArray());
                path = Path.Combine(folder, "traffic-" + (name == "" ? "city" : name) + ".json");
                if (!File.Exists(path)) return;
                JObject file;
                using (JsonTextReader reader = new JsonTextReader(new StringReader(File.ReadAllText(path)))) file = JObject.Load(reader);
                foreach (JProperty road in ((JObject)file["roads"]).Properties())
                {
                    Line line = new Line();
                    int[] months = road.Value["months"].ToObject<int[]>();
                    float[][] values = road.Value["values"].ToObject<float[][]>();
                    for (int i = 0; i < Math.Min(months.Length, values.Length); i++)
                        if (months[i] < month && values[i].Length == fields.Length) { line.months.Add(months[i]); line.values.Add(values[i]); }
                    if (line.months.Count > 0) lines[road.Name] = line;
                }
            }

            // month: the one that ended
            public static void Record(int month, SGCodeMod mod)
            {
                if (path == null) return;
                foreach (KeyValuePair<int, Road> pair in roads)
                {
                    Direction[] to = pair.Value.to.Where(side => side.lanes > 0 && side.samples >= Enough).ToArray();
                    if (to.Length == 0) continue;
                    if (!lines.TryGetValue(pair.Value.key, out Line line)) lines[pair.Value.key] = line = new Line();
                    if (line.months.Count > 0 && line.months[line.months.Count - 1] >= month) continue;
                    line.months.Add(month);
                    float flow = pair.Key < TrafficNetwork.roadFlows.Length ? TrafficNetwork.roadFlows[pair.Key] : 1;
                    line.values.Add(new[] { flow, to.Max(side => side.Load ?? 0), to.Max(side => side.queue), to.Max(side => side.blocked), to.Sum(side => side.cars), to.Sum(side => side.passing) }.Select(value => (float)Math.Round(value, 2)).ToArray());
                }
                foreach (string key in lines.Keys.ToList())
                {
                    Line line = lines[key];
                    int old = line.months.Count(one => one <= month - Months);
                    line.months.RemoveRange(0, old);
                    line.values.RemoveRange(0, old);
                    if (line.months.Count == 0) lines.Remove(key);
                }
                // A copy: the file is written on another thread
                BridgeFiles.Write(path, new { protocol = 1, month, fields, roads = lines.ToDictionary(pair => pair.Key, pair => new { months = pair.Value.months.ToArray(), values = pair.Value.values.ToArray() }) }, mod);
            }
        }
    }
}
