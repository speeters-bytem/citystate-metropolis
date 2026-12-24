using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

// Bus lines, through the game's own line tool: it finds the route, sets the price and records the line.
// Lines and stops are saved with the city by the game, so they stay without this mod
namespace ClaudeBridge
{
    static class Transit
    {
        const int Bus = (int)TransitTool.Transit.Bus;
        const float SameStopMeters = 16;    // The game's own distance below which two stops are one
        const float NoSidewalk = 100;

        static readonly MethodInfo buildPath = AccessTools.Method(typeof(TransitTool), "BuildTransitPath");
        static readonly MethodInfo price = AccessTools.Method(typeof(TransitTool), "GetConstructionCost");
        static readonly MethodInfo record = AccessTools.Method(typeof(TransitTool), "RecordLine");
        static readonly MethodInfo stopTaken = AccessTools.Method(typeof(TransitTool), "StopTaken");
        static readonly MethodInfo snap = AccessTools.Method(typeof(TransitTool), "SnapToExistingStop");
        static readonly MethodInfo sidewalk = AccessTools.Method(typeof(TransitTool), "SidewalkOffset");

        static readonly MethodInfo lineStops = AccessTools.Method(typeof(TransitTool), "GetLineStops");

        // stops: points beside the road, on the side where the bus halts, in driving order. The line closes into a loop.
        // Returns the price; nothing is built when error is set or quote is asked
        public static double AddLine(JObject command, List<Vector3> points, double balance, bool mayBorrow, Dictionary<string, object> data, out string error)
        {
            TransitTool tool = Tool(out error);
            if (error != null) return 0;
            if (points.Count < 2) { error = "A line needs at least 2 stops."; return 0; }

            List<TransitStopData> stops = new List<TransitStopData>();
            List<object> placed = new List<object>();
            for (int i = 0; i < points.Count; i++)
            {
                if (!TryStop(tool, points[i], out TransitStopData stop, out Vector3 onRoad, out error)) { error = "Stop " + i + ": " + error; return 0; }
                stops.Add(stop);
                if ((bool)stopTaken.Invoke(null, new object[] { stops, i, false })) { error = "Stop " + i + ": the line already halts on that side of this road."; return 0; }
                placed.Add(new { road = stop.roadIndex, rightSide = stop.isRightSide, at = new[] { Math.Round(onRoad.x, 1), Math.Round(onRoad.z, 1) } });
            }

            Vector2Int[] path = buildPath.Invoke(tool, new object[] { stops, true }) as Vector2Int[];
            if (path == null) { error = "No bus can drive that loop. Check the side of each stop and the order."; return 0; }
            float length = TrafficManager._.ComputePathLength(path);
            double cost = (double)price.Invoke(tool, new object[] { stops, length });
            data["length"] = Math.Round(length);
            data["stops"] = placed;
            data["roads"] = path.Select(node => node.x).Where((road, i) => i == 0 || road != path[i - 1].x).ToArray();
            data["price"] = Math.Round(cost, 2);
            if ((bool?)command["quote"] ?? false) return 0;
            if (cost > ((double?)command["maxCost"] ?? double.MaxValue)) { error = "It costs " + Math.Round(cost) + ", more than maxCost."; return 0; }
            if (cost > balance && !mayBorrow) { error = "It costs " + Math.Round(cost) + " and the city has " + Math.Round(balance) + ". Set allowLoan to borrow the rest."; return 0; }

            int line = TrafficManager._.RecordNewPath(path);
            TrafficManager._.transitBusLines.Add(line);
            record.Invoke(tool, new object[] { line, stops, path });
            data["line"] = line;
            return cost;
        }

        // People with a job rethink their trip only every 25 minutes or so of play. This asks those who are at home now to do it at once,
        // with the game's own method, and tells why the others stay with their car. Repeat it to reach more of them
        public static Action<int> refresh = agent => TrafficManager._.RefreshCommutePath(agent); // The game's own method; the offline tests use another

        // "all": also people without a stop near home and work, for a new route and perhaps another job. Everyone keeps the moment they leave:
        // the game would let everyone wait 6 to 12 months again, which empties the roads first and fills them all at once later
        public static void RethinkTrips(JObject command, Dictionary<string, object> data, out string error)
        {
            error = null;
            TrafficManager traffic = TrafficManager._;
            traffic.dataHandle.Complete(); // The game's own threads read the cars
            int limit = Math.Min(Math.Max((int?)command["max"] ?? 200, 1), 1000), asked = 0, tookBus = 0, noStopHome = 0, noStopWork = 0, onRoad = 0, already = 0;
            int changedJob = 0, fartherJob = 0, startedDriving = 0, stoppedDriving = 0;
            double before = 0, after = 0;
            bool all = (bool?)command["all"] ?? false;
            int first = Math.Max((int?)command["from"] ?? 0, 0), agent = first;
            List<Vector2> stops = TrafficNetwork._.busStops.Select(stop => stop.position).ToList();
            float reach = traffic.busStopWalkingReach;
            bool Near(Vector3 home) => stops.Any(stop => Math.Abs(stop.x - home.x) + Math.Abs(stop.y - home.z) <= reach);
            for (; agent < traffic.allAgents_nextAvailableIndex && asked < limit; agent++)
            {
                TrafficAgent person = TrafficManager.allAgents[agent];
                if (person.householdType != 0 || person.commute == 2 || person.state == AgentState.Empty) continue;
                if (!LotManager._.TryGetAgentHousehold(person, out LotHousehold household)) continue;
                LotUnit home = LotManager._.GetLot(household.homeLotIndex), work = LotManager._.GetLot(household.workLotIndex);
                if (home == null || work == null) continue;
                if (household.transitUse == 1) { already++; continue; }
                if (!all && !Near(home.data.center)) { noStopHome++; continue; }
                if (!all && !Near(work.data.center)) { noStopWork++; continue; }
                if (person.state != AgentState.Parked || !person.goingToWork) { onRoad++; continue; }
                refresh(agent);
                asked++;
                LotHousehold now = home.data.households[person.householdIndex];
                if (now.transitUse == 1) tookBus++;
                if (now.allAgentsIndex >= 0)
                {
                    TrafficAgent again = TrafficManager.allAgents[now.allAgentsIndex];
                    again.waitUntilTick = person.waitUntilTick;
                    TrafficManager.allAgents[now.allAgentsIndex] = again;
                }
                if (!all) continue;
                LotUnit newWork = LotManager._.GetLot(now.workLotIndex) ?? work;
                float was = Utils.Distance2D(home.data.center, work.data.center), isNow = Utils.Distance2D(home.data.center, newWork.data.center);
                before += was;
                after += isNow;
                if (newWork != work) { changedJob++; if (isNow > was) fartherJob++; }
                if (person.commute != 0 && now.commute == 0) startedDriving++;
                if (person.commute == 0 && now.commute != 0) stoppedDriving++;
            }
            data["asked"] = asked; data["tookBus"] = tookBus; data["alreadyOnBus"] = already; data["noStopNearHome"] = noStopHome;
            data["noStopNearWork"] = noStopWork; data["busyNow"] = onRoad; data["next"] = agent; data["people"] = traffic.allAgents_nextAvailableIndex; data["stops"] = stops.Count;
            if (!all) return;
            data["changedJob"] = changedJob; data["jobFartherAway"] = fartherJob; data["startedDriving"] = startedDriving; data["stoppedDriving"] = stoppedDriving;
            data["metresToWorkBefore"] = asked == 0 ? 0 : Math.Round(before / asked); data["metresToWorkAfter"] = asked == 0 ? 0 : Math.Round(after / asked);
        }

        public static void RemoveLine(JObject command, out string error)
        {
            TransitTool tool = Tool(out error);
            if (error != null) return;
            int line = (int?)command["line"] ?? -1;
            if (!TrafficManager._.transitBusLines.Contains(line)) { error = "No bus line " + line + ". See transit in state.json."; return; }
            tool.DeleteLine(line);
            memory.RemoveAll(known => known.line == line);
        }

        // ---------------------------------------------------------------- Stops of a road that is removed and laid again

        const double PricePerStop = 200;    // What the game asks for a stop added to a line
        const float SamePlace = 8;          // Metres between the old road and the new one

        class Stop { public Vector3 onRoad, beside, direction; }
        class Line { public int line; public List<Stop> stops; }

        static readonly List<Line> memory = new List<Line>(); // Lines as they were before one of their roads went; until the city is closed

        public static bool Waiting => memory.Count > 0;
        public static void Forget() => memory.Clear();
        public static int StopsOn(SplineComputer road) => road == null || road.transitStops == null ? 0 : road.transitStops.Count;
        public static bool CanWait(RoadMesh type) => sidewalk == null || (float)sidewalk.Invoke(null, new object[] { type }) < NoSidewalk;
        public static int[] LinesThrough(int road) => TrafficManager._.transitBusLines.Where(line => TrafficManager.allPaths[line] != null && TrafficManager.allPaths[line].Any(step => step.x == road)).ToArray();

        public static void Remember(SplineComputer road)
        {
            if (lineStops == null || TransitTool._ == null) return;
            foreach (int line in road.transitStops.Select(stop => stop.allPathIndex).Distinct())
            {
                if (memory.Any(known => known.line == line)) continue; // Known from before the first of its roads went
                memory.Add(new Line { line = line, stops = StopsOf(line).Select(Describe).ToList() });
            }
        }

        static List<TransitStopData> StopsOf(int line) => (List<TransitStopData>)lineStops.Invoke(TransitTool._, new object[] { line });

        static Stop Describe(TransitStopData stop)
        {
            SplineComputer road = RoadManager._.GetRoad(stop.roadIndex);
            Vector3 at = Utils.GetPositionAlongBezierCurve(road, stop.splinePercent), direction = Direction(road, stop.splinePercent);
            Vector3 aside = 3 * new Vector3(-direction.z, 0, direction.x), left = at + aside, right = at - aside;
            return new Stop { onRoad = at, direction = direction, beside = Utils.IsLeftOfSpline(road, stop.splinePercent, left) == stop.isRightSide ? left : right };
        }

        static Vector3 Direction(SplineComputer road, float percent)
        {
            Vector3 along = Utils.GetPositionAlongBezierCurve(road, Mathf.Min(1, percent + 0.02f)) - Utils.GetPositionAlongBezierCurve(road, Mathf.Max(0, percent - 0.02f));
            along.y = 0;
            return along.normalized;
        }

        // After a road was laid: gives each remembered line the stops back that have a road again. A line the game deleted is made anew.
        // Returns the price, as the game asks it for the same work by hand
        public static double Restore(double balance, bool mayBorrow, Dictionary<string, object> data)
        {
            TransitTool tool = Tool(out string error);
            if (error != null) { data["busStopsWaiting"] = error; return 0; }
            double total = 0;
            int restored = 0;
            List<int> lines = new List<int>();
            foreach (Line known in memory.ToList())
            {
                bool alive = TrafficManager._.transitBusLines.Contains(known.line);
                List<TransitStopData> now = alive ? StopsOf(known.line) : new List<TransitStopData>(), wanted = new List<TransitStopData>();
                foreach (Stop stop in known.stops)
                {
                    if (!Place(tool, stop, out TransitStopData placed)) continue;
                    wanted.Add(placed);
                    if ((bool)stopTaken.Invoke(null, new object[] { wanted, wanted.Count - 1, false })) wanted.RemoveAt(wanted.Count - 1);
                }
                // Changed by the player or another command since: leave it alone
                if (now.Any(stop => !wanted.Any(other => Same(stop, other)))) { memory.Remove(known); continue; }
                if (wanted.Count < 2 || wanted.Count <= now.Count) continue;
                Vector2Int[] path = buildPath.Invoke(tool, new object[] { wanted, true }) as Vector2Int[];
                if (path == null) continue; // More of its roads are still missing
                double cost = alive ? PricePerStop * (wanted.Count - now.Count) : (double)price.Invoke(tool, new object[] { wanted, TrafficManager._.ComputePathLength(path) });
                if (total + cost > balance && !mayBorrow) { data["busStopsWaiting"] = "Bringing the bus stops back costs " + Math.Round(cost) + ", more than the city has."; continue; }
                if (!alive)
                {
                    known.line = TrafficManager._.RecordNewPath(path);
                    TrafficManager._.transitBusLines.Add(known.line);
                }
                record.Invoke(tool, new object[] { known.line, wanted, path });
                total += cost;
                restored += wanted.Count - now.Count;
                lines.Add(known.line);
                if (wanted.Count == known.stops.Count) memory.Remove(known);
            }
            if (restored > 0) { data["busStopsRestored"] = restored; data["busLines"] = lines.ToArray(); }
            return total;
        }

        static bool Same(TransitStopData a, TransitStopData b) =>
            a.roadIndex == b.roadIndex && a.isRightSide == b.isRightSide && Mathf.Abs(a.splinePercent - b.splinePercent) * RoadManager.allRoads[a.roadIndex].roadData.splineLength < SameStopMeters;

        // On a road in the same place and direction, on the same side. It may run the other way: the side follows from the point beside it
        static bool Place(TransitTool tool, Stop stop, out TransitStopData placed)
        {
            placed = default;
            SplineComputer nearest = null;
            float best = SamePlace, along = 0;
            for (int i = 0; i < SGModEdit.RoadSlots; i++)
            {
                SplineComputer road = RoadManager._.GetRoad(i);
                if (road == null || road.roadData == null || !road.GetComponent<MeshRenderer>().bounds.Intersects(new Bounds(stop.onRoad, Vector3.one * (2 * SamePlace)))) continue;
                float percent = (float)road.GetSplinePercentAtPosition(stop.onRoad);
                float distance = Vector3.Distance(Utils.GetPositionAlongBezierCurve(road, percent), stop.onRoad);
                if (distance >= best || Mathf.Abs(Vector3.Dot(Direction(road, percent), stop.direction)) < 0.8f) continue;
                best = distance;
                nearest = road;
                along = percent;
            }
            if (nearest == null || !CanWait(nearest.roadData.RoadMesh())) return false;
            // Beside the new road, which may lie a little further to one side
            Vector3 onRoad = Utils.GetPositionAlongBezierCurve(nearest, along), beside = onRoad + (stop.beside - stop.onRoad);
            bool side = Utils.IsLeftOfSpline(nearest, along, beside);
            object[] arguments = { null, nearest, along, side };
            if ((bool)snap.Invoke(tool, arguments)) placed = (TransitStopData)arguments[0];
            else placed = new TransitStopData { roadIndex = nearest.allRoadsIndex, transitType = Bus, splinePercent = along, isRightSide = side };
            return true;
        }

        public static object Export()
        {
            TrafficManager traffic = TrafficManager._;
            if (traffic == null || traffic.transitBusLines == null) return null;
            // Every bus of an open depot drives when the lines ask for it: too few buses means too few places in open depots
            LotUnit[] depots = LotManager.lots.Where(lot => lot != null && lot.estate == EstateType.TRA).ToArray();
            int places = depots.Sum(lot => lot.data.jobs), ready = depots.Sum(lot => lot.data.households.Count(bus => bus.allAgentsIndex >= 0));
            int needed = traffic.transitBusLineData.Sum(entry => entry.optimalVehicles), running = traffic.transitBusLineData.Sum(entry => entry.assignedVehicles);
            return new
            {
                depots = LotManager.busDepots.Count, busPlaces = places, busesReady = ready, busesNeeded = needed, busesRunning = running,
                busesMissing = Math.Max(0, needed - running),
                whyMissing = needed <= running ? null : ready < places ? (places - ready) + " bus places are in depots that are closed, being built or without power, and the lines need " + needed + " buses." : "The depots have " + places + " bus places and the lines need " + needed + ".",
                lines = traffic.transitBusLines.Select(line =>
                {
                    TransitLineData found = traffic.transitBusLineData.FirstOrDefault(entry => entry.allPathIndex == line);
                    return found == null ? (object)new { line } : new
                    {
                        line, found.users, buses = found.assignedVehicles, wanted = found.optimalVehicles, stops = found.stopCount, length = Finite(found.pathLengthMeters),
                        speed = Finite(found.averageSpeed), cost = Finite(found.totalCost), costPerUser = Finite(found.totalCost / found.users), tickets = Finite(found.Tickets), found.freeTickets
                    };
                }).ToArray()
            };
        }

        // line: its number in state.json, or "all". Free tickets count as a trip that is two minutes shorter when people choose
        public static void SetTickets(JObject command, Dictionary<string, object> data, out string error)
        {
            TransitTool tool = Tool(out error);
            if (error != null) return;
            bool? free = (bool?)command["free"];
            if (free == null) { error = "Give free: true or false."; return; }
            bool all = (string)command["line"] == "all";
            int number = all ? 0 : (int?)command["line"] ?? -1;
            List<TransitLineData> lines = TrafficManager._.transitBusLineData.Where(line => all || line.allPathIndex == number).ToList();
            if (lines.Count == 0) { error = "No such bus line. See transit.lines in state.json."; return; }
            double before = lines.Sum(line => (double)line.Tickets);
            bool quote = (bool?)command["quote"] ?? false;
            List<bool> were = lines.Select(line => line.freeTickets).ToList();
            foreach (TransitLineData line in lines) line.freeTickets = free.Value;
            double after = lines.Sum(line => (double)line.Tickets);
            for (int i = 0; i < lines.Count; i++)
                if (quote) lines[i].freeTickets = were[i];
                else tool.SetFreeTickets(lines[i], free.Value);
            data["lines"] = lines.Count;
            data["riders"] = lines.Sum(line => line.users);
            data["tickets"] = new[] { Math.Round(before), Math.Round(after) };
            data["monthly"] = Math.Round(after - before); // With the same riders
        }

        static double? Finite(float value) => float.IsNaN(value) || float.IsInfinity(value) ? (double?)null : Math.Round(value, 2);

        static TransitTool Tool(out string error)
        {
            TransitTool tool = TransitTool._;
            error = null;
            if (tool == null) error = "The game's line tool isn't there yet.";
            else if (new object[] { buildPath, price, record, stopTaken, snap, sidewalk, lineStops }.Contains(null)) error = "This game version has another line tool: bus lines need an update of the mod.";
            else if (tool.enabled) error = "The player has the line tool open.";
            return tool;
        }

        static bool TryStop(TransitTool tool, Vector3 point, out TransitStopData stop, out Vector3 onRoad, out string error)
        {
            stop = default;
            onRoad = point;
            SplineComputer nearest = null;
            float best = 24;
            for (int i = 0; i < SGModEdit.RoadSlots; i++)
            {
                if (!SGModEdit.TryGetRoad(i, out SGModEdit.Road road)) continue;
                float percent = (float)road.spline.GetSplinePercentAtPosition(point);
                Vector3 middle = SGModEdit.PointOn(road, percent);
                float distance = Vector2.Distance(new Vector2(middle.x, middle.z), new Vector2(point.x, point.z));
                if (distance >= best) continue;
                best = distance;
                nearest = road.spline;
                onRoad = middle;
            }
            if (nearest == null) { error = "no road within 24 m."; return false; }
            if ((float)sidewalk.Invoke(null, new object[] { nearest.roadData.RoadMesh() }) >= NoSidewalk) { error = "that road has no pavement to wait on."; return false; }

            float along = (float)nearest.GetSplinePercentAtPosition(point);
            bool side = Utils.IsLeftOfSpline(nearest, along, point);
            object[] arguments = { null, nearest, along, side };
            if ((bool)snap.Invoke(tool, arguments)) stop = (TransitStopData)arguments[0];
            else stop = new TransitStopData { roadIndex = nearest.allRoadsIndex, transitType = Bus, splinePercent = along, isRightSide = side };
            error = null;
            return true;
        }
    }
}
