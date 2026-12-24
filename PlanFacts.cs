using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ClaudeBridge
{
    // Works out what the steps of a plan cost and change, with the price requests that the bridge has already. Nothing is built.
    // A plot can't be priced by the game while its road doesn't exist, and that request borrows the player's mouse: plots are worked out here
    class PlanReader
    {
        const double PerCell = 5;           // LotUnit.ConstructionPrice
        const float Cell = 6, Touches = 6;  // Metres
        const int MostTrips = 1500, MostSteps = 200, RowLots = 8, SpreadOver = 24;
        const double BlocksPerCell = 0.3;   // Of a service: only used when the city has no service building at all

        static readonly HashSet<string> allowed = new HashSet<string>
        {
            "add_road", "change_road", "remove_road", "zone", "zone_row", "remove_lot", "edit_lot", "add_park", "remove_park", "add_plaza", "remove_plaza", "add_pond", "add_trees", "remove_trees", "add_props",
            "set_tax", "set_land_tax", "set_tickets", "set_school", "set_roundabout", "expand_service", "set_funding", "add_bus_line", "set_signals", "set_lanes"
        };
        // What they do to the traffic can't be worked out
        static readonly Dictionary<string, string> unclear = new Dictionary<string, string> { ["set_tickets"] = "free tickets", ["set_lanes"] = "the lanes at crossings" };

        class Driver { public LotUnit home, work; public int household, from, to; }
        readonly List<Driver> byCar = new List<Driver>();
        // Of the plan that is being read
        readonly HashSet<string> missing = new HashSet<string>();      // Not in its estimate
        readonly HashSet<Driver> toBus = new HashSet<Driver>();

        readonly BridgeRunner runner;
        readonly Dictionary<int, int> nodes = new Dictionary<int, int>();
        readonly RoadNet now;
        readonly List<RoadNet.Trip> trips = new List<RoadNet.Trip>();
        readonly int people, workers, drivers;
        readonly Dictionary<RCI, double> perCell = new Dictionary<RCI, double>(); // People or jobs per cell and floor, of the buildings that stand
        readonly Dictionary<RCI, double> usualFloors = new Dictionary<RCI, double>();

        public PlanReader(BridgeRunner runner)
        {
            this.runner = runner;
            now = Traffic.Net(nodes);
            List<LotUnit> lots = City.Lots().Where(lot => lot.data.state == LotState.Built).ToList();
            foreach (var group in lots.Where(lot => lot.rci != RCI.S && lot.data.xSize * lot.data.zSize * lot.data.floorsReal > 0).GroupBy(lot => lot.rci))
            {
                perCell[group.Key] = group.Sum(lot => (double)lot.data.Occupants()) / group.Sum(lot => (double)lot.data.xSize * lot.data.zSize * lot.data.floorsReal);
                usualFloors[group.Key] = group.Average(lot => (double)lot.data.floorsReal);
            }
            people = World._.population;
            workers = World._.businessWorkers;
            List<RoadNet.Trip> all = new List<RoadNet.Trip>();
            foreach (LotUnit home in lots)
            {
                if (home.rci != RCI.R || home.data.households == null) continue;
                int from = NodeOf(home);
                if (from < 0) continue;
                for (int number = 0; number < home.data.households.Length; number++)
                {
                    LotHousehold household = home.data.households[number];
                    if (household.members == 0 || household.commute != (byte)Commute.Car || household.workLotIndex < 0 || household.GetWorkingMembers(household.members) == 0) continue;
                    LotUnit work = LotManager._.GetLot(household.workLotIndex);
                    int to = work == null || work.data == null ? -1 : NodeOf(work);
                    if (to < 0 || to == from) continue;
                    all.Add(new RoadNet.Trip { from = from, to = to });
                    byCar.Add(new Driver { home = home, work = work, household = number, from = from, to = to });
                }
            }
            drivers = all.Count;
            int step = Mathf.Max(1, Mathf.CeilToInt(all.Count / (float)MostTrips));
            for (int i = 0; i < all.Count; i += step)
            {
                trips.Add(new RoadNet.Trip { from = all[i].from, to = all[i].to, weight = step }); // There and back
                trips.Add(new RoadNet.Trip { from = all[i].to, to = all[i].from, weight = step });
            }
        }

        // The crossing of its road that is closest to a building
        int NodeOf(LotUnit lot)
        {
            if (!SGModEdit.TryGetRoad(lot.data.accessAllRoadsIndex, out SGModEdit.Road road) || !nodes.TryGetValue(road.startJunction, out int start) || !nodes.TryGetValue(road.endJunction, out int end)) return -1;
            return Utils.Distance2D(lot.data.center, road.start) <= Utils.Distance2D(lot.data.center, road.end) ? start : end;
        }

        // One step per frame. When it is done, finish(plan) works out the traffic, also on another thread
        public IEnumerable<int> Read(JObject json, Plan plan, Action<Func<TrafficGuess>> finish)
        {
            plan.id = Text(json["id"], 20) ?? Guid.NewGuid().ToString("N").Substring(0, 8);
            plan.name = Text(json["name"], 60) ?? "Plan";
            plan.summary = Text(json["summary"], 200) ?? "";
            if (json["council"] is JObject said) foreach (JProperty one in said.Properties()) if (one.Value.Type == JTokenType.String) plan.said[one.Name] = Text(one.Value, 140);
            JArray commands = json["commands"] as JArray ?? new JArray();
            RoadNet then = now.Copy();
            List<(int node, double homes, double jobs)> added = new List<(int, double, double)>();
            List<Vector3[]> planned = new List<Vector3[]>();
            missing.Clear();
            toBus.Clear();
            JArray priced = new JArray();
            foreach (JToken token in commands.Take(MostSteps))
            {
                JObject command = token as JObject;
                string type = (string)command?["type"];
                if (type == null || !allowed.Contains(type)) { plan.problems.Add((type ?? "A step") + " can't be part of a plan"); continue; }
                command = (JObject)command.DeepClone();
                double before = plan.price;
                bool known = false;
                try { known = Step(type, command, plan, then, added, planned); }
                catch (Exception exception) { plan.problems.Add(type + ": " + exception.Message); }
                if (!known) plan.unpriced = true;
                command["price"] = Math.Round(plan.price - before, 2); // What this step may cost when it is built
                command["priceKnown"] = known;
                priced.Add(command);
                plan.steps++;
                if (unclear.TryGetValue(type, out string left)) missing.Add(left);
                yield return plan.steps;
            }
            if (commands.Count > MostSteps) plan.problems.Add("Only the first " + MostSteps + " steps count");
            plan.commands = priced.ToString(Newtonsoft.Json.Formatting.None);
            plan.price = Math.Round(plan.price);
            plan.monthly = Math.Round(plan.monthly);
            bool blind = missing.Count > 0;
            if (blind) plan.notes.Add("the traffic estimate leaves out " + string.Join(", ", missing));
            List<RoadNet.Trip> extra = Extra(then, added);
            extra.AddRange(OffTheRoad());
            bool same = extra.Count == 0 && then.edges.Count == now.edges.Count && then.edges.Zip(now.edges, (a, b) => a.key == b.key && a.capacity == b.capacity).All(one => one);
            finish(() => same ? new TrafficGuess { view = blind ? "unsure" : "same" } : RoadNet.Compare(now, then, trips, extra));
        }

        static string Text(JToken token, int most)
        {
            string text = token?.Type == JTokenType.String ? ((string)token).Trim() : null;
            return string.IsNullOrEmpty(text) ? null : text.Length > most ? text.Substring(0, most) : text;
        }

        // People on new plots drive as often as those of today, to and from the same places. More below 0: people that go
        List<RoadNet.Trip> Extra(RoadNet then, List<(int node, double homes, double jobs)> added)
        {
            List<RoadNet.Trip> extra = new List<RoadNet.Trip>();
            if (trips.Count == 0) return extra;
            int apart = Math.Max(2, trips.Count / SpreadOver / 2 * 2);
            List<RoadNet.Trip> some = trips.Where((_, i) => i % apart == 0).ToList(); // From home to work
            foreach ((int node, double homes, double jobs) in added)
            {
                double going = homes * drivers / Math.Max(1, people) / some.Count, coming = jobs * drivers / Math.Max(1, workers) / some.Count;
                if (node < 0) continue;
                foreach (RoadNet.Trip trip in some)
                {
                    if (going != 0) { extra.Add(new RoadNet.Trip { from = node, to = trip.to, weight = (float)going }); extra.Add(new RoadNet.Trip { from = trip.to, to = node, weight = (float)going }); }
                    if (coming != 0) { extra.Add(new RoadNet.Trip { from = trip.from, to = node, weight = (float)coming }); extra.Add(new RoadNet.Trip { from = node, to = trip.from, weight = (float)coming }); }
                }
            }
            return extra;
        }

        // False when it has no price. A refusal by the game becomes a problem of the plan
        bool Step(string type, JObject command, Plan plan, RoadNet then, List<(int, double, double)> added, List<Vector3[]> planned)
        {
            switch (type)
            {
                case "zone": case "zone_row": return Zone(type == "zone_row", command, plan, then, added, planned);
                case "add_park":
                {
                    int width = (int?)command["width"] ?? 8, depth = (int?)command["depth"] ?? 8;
                    plan.shapes.Add(new Shape { kind = "green", closed = true, points = Beside(BridgeRunner.Point(command["at"], "at", 0), width * Cell, depth * Cell, planned), label = "Park" });
                    plan.green++;
                    if (command["maxCost"] == null) { plan.notes.Add("the park has no price yet"); return false; }
                    plan.price += (double)command["maxCost"];
                    plan.notes.Add("the upkeep of the park is not counted");
                    return true;
                }
                case "add_props":
                {
                    List<float[]> places = (command["points"] as JArray ?? new JArray(command["at"])).Select(Flat).ToList();
                    plan.price += Props.Cost(places.Count);
                    plan.green++;
                    foreach (float[] place in places) plan.shapes.Add(new Shape { kind = "green", points = new[] { place } });
                    return true;
                }
                case "set_signals": case "set_lanes":
                    plan.shapes.Add(new Shape { kind = "stop", points = new[] { Flat(command["at"]) }, label = type == "set_lanes" ? "Lanes" : "Signs or lights" });
                    if (type == "set_signals") Signals(command, plan, then);
                    return true;
            }

            // Before the price request, while everything is as it is
            LotUnit lot = type == "remove_lot" || type == "edit_lot" || type == "expand_service" || type == "set_funding" || type == "set_school" ? runner.LotAt(command) : null;
            Dictionary<string, object> data = runner.Price(command, out string error);
            if (error != null) { plan.problems.Add((lot == null ? type.Replace('_', ' ') : type.Replace('_', ' ') + " at x " + Mathf.RoundToInt(lot.data.center.x) + ", z " + Mathf.RoundToInt(lot.data.center.z)) + ": " + error); return false; }
            double Number(string name) => data.TryGetValue(name, out object value) && value != null ? Convert.ToDouble(value) : 0;
            plan.price += data.ContainsKey("quote") ? Number("quote") : Number("price");
            if (data.ContainsKey("residents")) plan.homesLost += (int)Number("residents");
            if (data.ContainsKey("workers")) plan.jobsLost += (int)Number("workers");
            switch (type)
            {
                case "add_road": AddRoad(command, plan, then, planned, data); break;
                case "change_road": case "remove_road": OldRoad(type, command, plan, then); break;
                case "remove_lot":
                    plan.shapes.Add(new Shape { kind = "remove", closed = true, points = Outline(lot) });
                    added.Add((NodeOf(lot), -lot.data.residents, -lot.data.workers));
                    break;
                case "edit_lot":
                {
                    int[] places = (int[])data["places"];
                    if (lot.rci == RCI.R) { plan.homesLost += Math.Max(0, lot.data.residents - places[1]); plan.homes += Math.Max(0, places[1] - places[0]); }
                    else if (lot.rci != RCI.S) { plan.jobsLost += Math.Max(0, lot.data.workers - places[1]); plan.jobs += Math.Max(0, places[1] - places[0]); }
                    string[] was = EditLotJob.Map(lot), will = (string[])data["layout"];
                    int Trees(string[] map) => map.Sum(row => row.Count(cell => cell == 'T'));
                    plan.green += Trees(will).CompareTo(Trees(was));
                    if (plan.before == null && !was.SequenceEqual(will)) { plan.before = was.ToList(); plan.after = will.ToList(); }
                    plan.shapes.Add(new Shape { kind = "change", closed = true, points = Outline(lot) });
                    break;
                }
                case "expand_service": case "set_funding": case "set_school":
                    plan.monthly += type == "expand_service" ? -Number("extraMonthly") : type == "set_funding" ? Number("monthlyBefore") - Number("monthly") : Number("monthly");
                    plan.shapes.Add(new Shape { kind = "change", closed = true, points = Outline(lot) });
                    break;
                case "set_tax": case "set_land_tax":
                    plan.monthly += data.ContainsKey("monthlyLater") ? Number("monthlyLater") : Number("monthly");
                    if (data.ContainsKey("wealth")) plan.wealth = (plan.wealth ?? 0) + Number("wealth");
                    break;
                case "set_tickets": plan.monthly += Number("monthly"); break;
                case "add_bus_line":
                    foreach (JToken stop in command["stops"] as JArray ?? new JArray()) plan.shapes.Add(new Shape { kind = "stop", points = new[] { Flat(stop) }, label = "Bus stop" });
                    plan.notes.Add("the monthly cost of the buses is not counted");
                    Riders(command, plan, data);
                    break;
                case "set_roundabout": plan.shapes.Add(new Shape { kind = "road", points = new[] { Flat(command["at"]) }, label = "Roundabout" }); Roundabout(command, then); break;
                case "add_plaza": case "add_pond": case "add_trees":
                    plan.monthly -= Number("upkeep");
                    plan.green++;
                    if (command["points"] is JArray points) { if (type == "add_plaza") plan.shapes.Add(new Shape { kind = "green", closed = true, points = points.Select(Flat).ToArray(), label = "Plaza" }); else foreach (JToken point in points) plan.shapes.Add(new Shape { kind = "green", points = new[] { Flat(point) } }); }
                    else plan.shapes.Add(new Shape { kind = "green", points = new[] { Flat(command["at"]) }, label = type == "add_pond" ? "Pond" : "Plaza" });
                    break;
                case "remove_park": case "remove_plaza": case "remove_trees": plan.green--; plan.shapes.Add(new Shape { kind = "remove", points = new[] { Flat(command["at"]) } }); break;
            }
            return true;
        }

        static float[] Flat(JToken point) { Vector3 at = BridgeRunner.Point(point, "a point", 0); return new[] { at.x, at.z }; }

        // ---------------------------------------------------------------- Roads

        void AddRoad(JObject command, Plan plan, RoadNet then, List<Vector3[]> planned, Dictionary<string, object> data)
        {
            Vector3 start = BridgeRunner.Anchor(command["start"], "start"), end = BridgeRunner.Anchor(command["end"], "end"), a, b;
            if (command["startHandle"] is JArray) { a = BridgeRunner.Point(command["startHandle"], "startHandle", 0); b = BridgeRunner.Point(command["endHandle"], "endHandle", 0); }
            else SGModEdit.StraightHandles(start, end, out a, out b);
            Vector3[] way = Enumerable.Range(0, 17).Select(i => Bezier(start, a, b, end, i / 16f)).ToArray();
            planned.Add(way);
            int width = (int?)command["width"] ?? 12, style = (int?)command["style"] ?? 0;
            float length = Convert.ToSingle(data["length"]);
            plan.monthly -= length * BridgeRunner.UpkeepRate(width, style);
            plan.shapes.Add(new Shape { kind = "road", points = way.Select(point => new[] { point.x, point.z }).ToArray(), label = width + " m wide" });
            if (data["bridge"] is bool bridge && bridge) plan.notes.Add("one road becomes a bridge, which costs three times as much");
            (int back, int forth) = Lanes(width, style);
            int from = NodeAt(then, start), to = NodeAt(then, end);
            string key = "new " + planned.Count;
            Vector3 middle = way[8];
            foreach ((int first, int last, int lanes, string side) in new[] { (to, from, back, " 0"), (from, to, forth, " 1") })
                if (lanes > 0) then.edges.Add(new RoadNet.Edge { from = first, to = last, length = Mathf.Max(1, length), lanes = lanes, capacity = lanes * Traffic.NewRoadLane, key = key + side, at = new[] { middle.x, middle.z } });
        }

        // ---------------------------------------------------------------- Crossings and buses

        // The junction there and its place in the net, or null when it isn't there yet
        RoadIntersection Crossing(JObject command, out int node)
        {
            node = -1;
            int index = SGModEdit.JunctionAt(BridgeRunner.Anchor(command["at"], "at"), 3);
            return index >= 0 && nodes.TryGetValue(index, out node) ? RoadManager._.GetIntersection(index) : null;
        }

        void Signals(JObject command, Plan plan, RoadNet then)
        {
            RoadIntersection junction = Crossing(command, out int node);
            if (junction == null) { missing.Add("signs at a crossing that isn't there yet"); return; }
            Dictionary<(int road, int end), string> will = Junctions.Would(command, junction, out string error);
            if (error != null) { plan.problems.Add("set signals: " + error); return; }
            if (will.ContainsValue("Automatic")) { missing.Add("signs that the game chooses"); return; }
            bool already = junction.phaseCount > 0;
            foreach (KeyValuePair<(int road, int end), string> one in will)
            {
                if (!SGModEdit.TryGetRoad(one.Key.road, out SGModEdit.Road road)) continue;
                string key = Traffic.Key(road.start, road.end) + " " + one.Key.end;
                foreach (RoadNet.Edge edge in then.edges.Where(edge => edge.to == node && edge.key == key))
                {
                    edge.control = one.Value == "Stop" || one.Value == "Yield" ? one.Value : null;
                    if (one.Value == "Free") edge.capacity = edge.lanes * Traffic.FreePerLane;
                    else if (one.Value == "Light" && !already) edge.capacity = Traffic.AtLights(edge.lanes, junction.lightPhases);
                }
            }
            then.Signs(node, Traffic.FreePerLane);
        }

        void Roundabout(JObject command, RoadNet then)
        {
            if (Crossing(command, out int node) == null || ((bool?)command["remove"] ?? false)) { missing.Add("the crossing that replaces a roundabout"); return; }
            foreach (RoadNet.Edge edge in then.edges.Where(edge => edge.to == node)) edge.control = "Roundabout";
            then.Signs(node, Traffic.FreePerLane);
        }

        // Who would leave the car for this line, by the game's own rules. They change over when they plan their trip anew, within about a year
        void Riders(JObject command, Plan plan, Dictionary<string, object> data)
        {
            List<TransitLineData> lines = TrafficManager._.transitBusLineData;
            int buses = lines.Sum(line => line.assignedVehicles);
            float metres = lines.Sum(line => line.pathLengthMeters), length = Convert.ToSingle(data["length"]);
            if (buses == 0 || metres <= 0) { missing.Add("the bus line, because no bus drives yet"); return; }
            float seconds = lines.Where(line => line.pathLengthMeters > 0).Sum(line => TrafficManager.GetPathTravelTime(line.allPathIndex, null, null, out _));
            // The buses are shared among all lines: a line more, and each of them comes less often
            float wait = seconds * (metres + length) / metres / buses / 2;
            BusLoop loop = new BusLoop(((JArray)command["stops"]).Select(Flat).ToArray(), length, wait);
            float reach = TrafficManager._.busStopWalkingReach;
            int riders = 0;
            foreach (Driver driver in byCar)
            {
                LotData home = driver.home.data, work = driver.work.data;
                float? trip = loop.Seconds(new[] { home.center.x, home.center.z }, new[] { work.center.x, work.center.z }, reach);
                if (trip == null) continue;
                float parking = (120 + 360 * (1 - Mathf.Clamp01((driver.home.realtime.parking - 50) / 50))) * (TrafficNetwork.localZones[home.accessAllRoadsIndex] >= 0 || TrafficNetwork.localZones[work.accessAllRoadsIndex] >= 0 ? 2 : 1);
                Unity.Mathematics.int2 seed = new Unity.Mathematics.int2(home.households[driver.household].homeLotIndex, home.households[driver.household].homeHouseholdIndex);
                if (!BusLoop.Takes(trip.Value, TrafficNetwork._.EstimateDriveSeconds(home, work) + parking, EstateUtils.GetBaseEstateWealth(driver.home.estate), seed.GetDeterministic01(1), seed.GetDeterministic01(3), seed.GetDeterministic01(4))) continue;
                riders++;
                toBus.Add(driver);
            }
            plan.notes.Add("about " + riders + " drivers would take the bus within a year, with the buses you have now; changing between lines isn't counted");
        }

        // The cars of those who take the bus, there and back
        List<RoadNet.Trip> OffTheRoad()
        {
            List<Driver> all = toBus.ToList();
            int step = Mathf.Max(1, Mathf.CeilToInt(all.Count / (float)MostTrips));
            List<RoadNet.Trip> off = new List<RoadNet.Trip>();
            for (int i = 0; i < all.Count; i += step)
            {
                float weight = -all.Count / (float)((all.Count + step - 1) / step); // Together exactly as many as they are
                off.Add(new RoadNet.Trip { from = all[i].from, to = all[i].to, weight = weight });
                off.Add(new RoadNet.Trip { from = all[i].to, to = all[i].from, weight = weight });
            }
            return off;
        }

        // The crossing there, a new one in the road it lands on, or a loose end
        int NodeAt(RoadNet net, Vector3 point)
        {
            int node = net.Nearest(point.x, point.z, Touches);
            if (node >= 0) return node;
            int index = SGModEdit.RoadAt(point);
            if (index >= 0 && SGModEdit.TryGetRoad(index, out SGModEdit.Road road)) return net.Cut(Traffic.Key(road.start, road.end), point.x, point.z, Traffic.FreePerLane);
            net.nodes.Add(new[] { point.x, point.z });
            return net.nodes.Count - 1;
        }

        void OldRoad(string type, JObject command, Plan plan, RoadNet then)
        {
            Vector3 at = BridgeRunner.Anchor(command["at"], "at");
            if (!SGModEdit.TryGetRoad(SGModEdit.RoadAt(at), out SGModEdit.Road road)) return;
            float[][] way = Enumerable.Range(0, 17).Select(i => SGModEdit.PointOn(road, i / 16f)).Select(point => new[] { point.x, point.z }).ToArray();
            string key = Traffic.Key(road.start, road.end) + " ";
            double upkeep = RoadManager._.GetRoadUpkeep(road.spline.roadData);
            if (type == "remove_road")
            {
                plan.monthly += upkeep;
                plan.shapes.Add(new Shape { kind = "remove", points = way });
                then.edges.RemoveAll(edge => edge.key.StartsWith(key, StringComparison.Ordinal));
                return;
            }
            RoadData old = road.spline.roadData;
            int width = (int?)command["width"] ?? old.halfSize * 2, style = (int?)command["style"] ?? 0;
            plan.monthly += upkeep - road.length * BridgeRunner.UpkeepRate(width, style);
            plan.shapes.Add(new Shape { kind = "change", points = way, label = old.halfSize * 2 + " m becomes " + width + " m" });
            (int back, int forth) = Lanes(width, style);
            foreach (RoadNet.Edge edge in then.edges.Where(edge => edge.key.StartsWith(key, StringComparison.Ordinal)).ToList())
            {
                int lanes = edge.key.Substring(key.Length).StartsWith("0") ? back : forth;
                if (lanes == 0) { then.edges.Remove(edge); continue; }
                edge.capacity *= lanes / (float)Math.Max(1, edge.lanes);
                edge.lanes = lanes;
            }
        }

        // Towards the start of the road, and towards its end. Lanes 0 and 9 are for people on foot
        static (int back, int forth) Lanes(int width, int style)
        {
            RoadMesh mesh = Assets._.RoadMeshes(width)[style];
            int Count(int first) => Enumerable.Range(first, 4).Count(i => i < mesh.lanesOffset.Length && mesh.lanesOffset[i] > -99 && mesh.lanesCommute[i] == Commute.Car);
            return (Count(5), Count(1));
        }

        static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t) { float u = 1 - t; return u * u * u * a + 3 * u * u * t * b + 3 * u * t * t * c + t * t * t * d; }

        // ---------------------------------------------------------------- Plots

        bool Zone(bool row, JObject command, Plan plan, RoadNet then, List<(int, double, double)> added, List<Vector3[]> planned)
        {
            if (!Enum.TryParse((string)command["use"], out RCI use)) { plan.problems.Add("zone: use must be R, C, O, I or S"); return false; }
            if (!Enum.TryParse((string)command["density"] ?? "Medium", true, out LotDesigner.Density density)) { plan.problems.Add("zone: density must be Low, Medium or High"); return false; }
            LotDesigner designer = LotTool._.lotDesigner;
            ServiceType service = ServiceType.None;
            if (use == RCI.S && !Enum.TryParse((string)command["service"], out service)) { plan.problems.Add("zone: no service " + (string)command["service"]); return false; }
            LotDesignerPreset preset = use == RCI.S ? designer.servicePresets.Find(one => one.presetName == EstateUtils.ServiceSlot(service).ToString() && one.density == density) : designer.devPresets.Find(one => one.rci == use && one.density == density);
            if (preset == null) { plan.problems.Add("zone: the game has no " + density + " plot for this"); return false; }
            int count = row ? Mathf.Clamp((int?)command["max"] ?? RowLots, 1, RowLots) : 1;
            int width = (int?)command["width"] ?? preset.lotWidth, depth = (int?)command["depth"] ?? preset.lotDepth, floors = Math.Max(1, (int?)command["maxFloors"] ?? preset.maxFloors);
            double cells = width * depth * count, homes = 0, jobs = 0;
            plan.price += cells * PerCell;
            string label;
            if (use == RCI.S)
            {
                List<LotUnit> alike = City.Lots().Where(lot => lot.rci == RCI.S && lot.data.floorsReal > 0).ToList();
                if (alike.Any(lot => lot.data.service == (byte)service)) alike = alike.Where(lot => lot.data.service == (byte)service).ToList();
                double share = alike.Count == 0 ? BlocksPerCell : alike.Sum(lot => (double)LotBuilding.CountInhabitedBlocks(lot, lot.estate, lot.data.floorsReal)) / alike.Sum(lot => (double)lot.data.xSize * lot.data.zSize * lot.data.floorsReal);
                double blocks = share * cells * floors;
                bool closed = service == ServiceType.PrivateElementary || service == ServiceType.PrivateHighSchool;
                if (!closed)
                {
                    plan.price += blocks * EstateUtils.ServiceCostLot((int)service) * ((bool?)command["garage"] ?? preset.undergroundParking ? 1.3 : 1);
                    jobs = blocks * EstateUtils.ServiceWorkersPerBlock((int)service);
                    plan.monthly -= Services.Monthly((int)service, (float)jobs);
                    plan.notes.Add("the price of a service building is an estimate from the ones you have");
                }
                label = service.ToString();
            }
            else
            {
                perCell.TryGetValue(use, out double share);
                double high = usualFloors.TryGetValue(use, out double usual) ? Math.Min(floors, usual) : floors;
                double places = share * cells * high;
                if (use == RCI.R) { homes = places; plan.homes += (int)Math.Round(places); } else { jobs = places; plan.jobs += (int)Math.Round(places); }
                label = (use == RCI.R ? "Homes" : use == RCI.C ? "Shops" : use == RCI.O ? "Offices" : "Factories") + (row ? " x" + count : "");
            }
            Vector3 at = BridgeRunner.Point(command["at"], "at", 0);
            plan.shapes.Add(new Shape { kind = "lot", closed = true, points = Beside(at, width * count * Cell, depth * Cell, planned), label = label });
            added.Add((then.Nearest(at.x, at.z, float.MaxValue), homes, jobs));
            return true;
        }

        // A plot along the closest road, now or in this plan, on the side of the point
        static float[][] Beside(Vector3 at, float width, float depth, List<Vector3[]> planned)
        {
            float best = float.MaxValue, half = 6;
            Vector3 point = at, along = Vector3.right;
            void Look(Vector3 a, Vector3 b, float side)
            {
                a.y = b.y = 0;
                Vector3 line = b - a;
                if (line.sqrMagnitude < 0.01f) return;
                Vector3 closest = a + Mathf.Clamp01(Vector3.Dot(new Vector3(at.x, 0, at.z) - a, line) / line.sqrMagnitude) * line;
                float distance = Utils.Distance2D(at, closest);
                if (distance >= best) return;
                best = distance; point = closest; along = line.normalized; half = side;
            }
            for (int i = 0; i < SGModEdit.RoadSlots; i++)
                if (SGModEdit.TryGetRoad(i, out SGModEdit.Road road))
                    for (int k = 0; k < 8; k++) Look(SGModEdit.PointOn(road, k / 8f), SGModEdit.PointOn(road, (k + 1) / 8f), road.width / 2f);
            foreach (Vector3[] way in planned) for (int k = 1; k < way.Length; k++) Look(way[k - 1], way[k], 6);
            Vector3 away = new Vector3(-along.z, 0, along.x);
            if (Vector3.Dot(new Vector3(at.x - point.x, 0, at.z - point.z), away) < 0) away = -away;
            Vector3 front = point + away * half;
            return new[] { front - along * width / 2, front + along * width / 2, front + along * width / 2 + away * depth, front - along * width / 2 + away * depth }.Select(corner => new[] { corner.x, corner.z }).ToArray();
        }

        static float[][] Outline(LotUnit lot)
        {
            LotTile[,] grid = lot.data.grid;
            int x = lot.data.xSize - 1, z = lot.data.zSize - 1;
            LotTile[] corners = { grid[0, 0], grid[x, 0], grid[x, z], grid[0, z] };
            if (corners.All(tile => tile.exists)) return corners.Select(tile => new[] { tile.position.x, tile.position.z }).ToArray();
            float size = Math.Max(x, z) * Cell / 2; // A lot that isn't a rectangle
            Vector3 middle = lot.data.center;
            return new[] { new[] { middle.x - size, middle.z - size }, new[] { middle.x + size, middle.z - size }, new[] { middle.x + size, middle.z + size }, new[] { middle.x - size, middle.z + size } };
        }

        public static CouncilFacts Facts()
        {
            CouncilFacts facts = new CouncilFacts { balance = Budget._.balance, monthly = Budget._.monthlyCashFlow, residents = World._.population };
            foreach (var kind in City.Lots().Where(lot => lot.rci == RCI.S && lot.data.state == LotState.Built && !lot.data.IsPrivateSchool()).GroupBy(lot => Overview.Name(lot)))
                if (kind.Key == "elementary school" || kind.Key == "high school" || kind.Key == "university" || kind.Key == "hospital" || kind.Key == "police station")
                    facts.services.Add((kind.Key, kind.Sum(lot => (double)lot.data.residents), kind.Sum(lot => (double)lot.GetServiceCapacity())));
            return facts;
        }
    }
}
