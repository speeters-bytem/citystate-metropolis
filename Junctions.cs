using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

// Lights, signs and lane links of a junction, set the way the game's own Signals and Lanes editors do it.
// The game saves them with the city, and drops the lane links of a junction when a road is added to it or removed
namespace ClaudeBridge
{
    static class Junctions
    {
        const byte Automatic = RoadIntersection.AutomaticSign;
        const int LanesPerEnd = 10;

        static readonly MethodInfo canEdit = AccessTools.Method(typeof(SGModEdit), "CanEdit");

        // lights: true | signs: [{"from": [x, z], "sign": "none|yield|stop|auto"}] | reset: true
        public static void SetSignals(JObject command, Vector3 at, Dictionary<string, object> data, out string error)
        {
            RoadIntersection junction = Find(at, out error);
            if (error != null) return;
            if (junction.IsRoundabout) { error = "A roundabout has no lights or signs."; return; }
            int branches = junction.splinesBranch.Count;
            byte[] controls;
            if ((bool?)command["reset"] ?? false) controls = null;
            else if ((bool?)command["lights"] ?? false)
            {
                if (junction.lightPhases < 2) { error = "This junction can't have lights."; return; }
                controls = Enumerable.Repeat((byte)JunctionControl.Light, branches).ToArray();
            }
            else
            {
                JArray signs = command["signs"] as JArray;
                if (signs == null || signs.Count == 0) { error = "Give lights: true, signs: [{from, sign}] or reset: true."; return; }
                bool hadSigns = junction.controls != null && junction.controls[0] != (byte)JunctionControl.Light;
                controls = hadSigns ? (byte[])junction.controls.Clone() : Enumerable.Repeat(Automatic, branches).ToArray();
                foreach (JToken sign in signs)
                {
                    int branch = Branch(junction, sign["from"], out error);
                    if (error != null) return;
                    switch ((string)sign["sign"])
                    {
                        case "none": controls[branch] = (byte)JunctionControl.Free; break;
                        case "yield": controls[branch] = (byte)JunctionControl.Yield; break;
                        case "stop": controls[branch] = (byte)JunctionControl.Stop; break;
                        case "auto": controls[branch] = Automatic; break;
                        default: error = "sign must be none, yield, stop or auto."; return;
                    }
                }
            }
            junction.controls = controls;
            junction.BuildIntersection(terraform: false, solveTrims: false);
            TrafficNetwork._.UpdateTrafficNetwork(new List<RoadIntersection> { junction });
            data["junction"] = Describe(junction, true);
        }

        // For the planner: what each road into the junction would meet, by [road, end]; Automatic when the game decides. Changes nothing
        public static Dictionary<(int road, int end), string> Would(JObject command, RoadIntersection junction, out string error)
        {
            Dictionary<(int, int), string> will = new Dictionary<(int, int), string>();
            error = null;
            if (junction.IsRoundabout) { error = "A roundabout has no lights or signs."; return will; }
            bool lights = (bool?)command["lights"] ?? false, reset = (bool?)command["reset"] ?? false;
            if (lights && !reset && junction.lightPhases < 2) { error = "This junction can't have lights."; return will; }
            for (int i = 0; i < junction.splinesBranch.Count; i++)
            {
                bool own = !reset && junction.controls != null && junction.controls[0] != (byte)JunctionControl.Light && i < junction.controls.Length && junction.controls[i] != Automatic;
                will[(junction.splinesBranch[i].x, junction.splinesBranch[i].y)] = lights && !reset ? "Light" : own ? ((JunctionControl)junction.controls[i]).ToString() : "Automatic";
            }
            if (lights || reset) return will;
            foreach (JToken sign in command["signs"] as JArray ?? new JArray())
            {
                int branch = Branch(junction, sign["from"], out error);
                if (error != null) return will;
                string wanted = (string)sign["sign"];
                will[(junction.splinesBranch[branch].x, junction.splinesBranch[branch].y)] = wanted == "none" ? "Free" : wanted == "yield" ? "Yield" : wanted == "stop" ? "Stop" : "Automatic";
            }
            return will;
        }

        // links: [{"from": [x, z], "lane": n, "to": [x, z], "toLane": n, "on": true|false}] | reset: true
        public static void SetLanes(JObject command, Vector3 at, Dictionary<string, object> data, out string error)
        {
            RoadIntersection junction = Find(at, out error);
            if (error != null) return;
            List<LaneEdit> edits = new List<LaneEdit>();
            if (!((bool?)command["reset"] ?? false))
            {
                JArray links = command["links"] as JArray;
                if (links == null || links.Count == 0) { error = "Give links: [{from, lane, to, toLane, on}] or reset: true."; return; }
                if (junction.laneEdits != null) edits.AddRange(junction.laneEdits);
                foreach (JToken link in links)
                {
                    int from = Branch(junction, link["from"], out error);
                    if (error != null) return;
                    int to = Branch(junction, link["to"], out error);
                    if (error != null) return;
                    int lane = (int?)link["lane"] ?? -1, toLane = (int?)link["toLane"] ?? -1;
                    if (lane < 0 || lane >= LanesPerEnd || toLane < 0 || toLane >= LanesPerEnd) { error = "lane and toLane are 0 to 9. See inspect_junction."; return; }
                    bool on = (bool?)link["on"] ?? true;
                    Vector2Int start = junction.LaneNode(from, lane), end = junction.LaneNode(to, toLane);
                    TrafficNode node = RoadManager.TrafficNode(start);
                    if (!Drivable(node) || !node.Arrives) { error = "Lane " + lane + " doesn't arrive at the junction there."; return; }
                    if (on && !TrafficNetwork.LanesLink(node, RoadManager.TrafficNode(end))) { error = "Lane " + lane + " can't lead to lane " + toLane + " there."; return; }
                    edits.RemoveAll(edit => edit.from == from && edit.fromLane == lane && edit.to == to && edit.toLane == toLane);
                    edits.Add(new LaneEdit { from = (byte)from, fromLane = (byte)lane, to = (byte)to, toLane = (byte)toLane, added = on });
                }
            }
            LaneEdit[] before = junction.laneEdits;
            junction.laneEdits = edits.Count == 0 ? null : edits.ToArray();
            TrafficNetwork._.UpdateTrafficNetwork(new List<RoadIntersection> { junction });
            if (DeadLane(junction, out string dead) && edits.Count > 0)
            {
                junction.laneEdits = before;
                TrafficNetwork._.UpdateTrafficNetwork(new List<RoadIntersection> { junction });
                error = dead;
                return;
            }
            // Bus lines through here look for their route again; the game deletes one that finds none
            List<int> lines = TrafficManager._.transitBusLines.Where(line => TrafficManager.allPaths[line] != null && TrafficManager.allPaths[line].Any(step => junction.splinesBranch.Any(branch => branch.x == step.x))).ToList();
            foreach (int line in lines) TransitTool._.TryFixLine(line);
            int[] lost = lines.Where(line => !TrafficManager._.transitBusLines.Contains(line)).ToArray();
            if (lost.Length > 0) data["busLinesLost"] = lost;
            data["junction"] = Describe(junction, true);
        }

        public static void Inspect(Vector3 at, Dictionary<string, object> data, out string error)
        {
            RoadIntersection junction = Find(at, out error);
            if (error == null) data["junction"] = Describe(junction, true);
        }

        public static object Describe(int index)
        {
            RoadIntersection junction = RoadManager._.GetIntersection(index);
            return junction == null || !junction.withSurface || junction.HasHighwayLayout ? null : Describe(junction, false);
        }

        static object Describe(RoadIntersection junction, bool lanes)
        {
            List<object> branches = new List<object>();
            for (int i = 0; i < junction.splinesBranch.Count; i++)
            {
                byte control = junction.branchControl != null && i < junction.branchControl.Length ? junction.branchControl[i] : (byte)0;
                branches.Add(new
                {
                    road = junction.splinesBranch[i].x, from = Flat(Toward(junction, i)), control = ((JunctionControl)control).ToString(),
                    lanes = lanes ? Lanes(junction, i) : null
                });
            }
            return new { center = Flat(junction.center), lights = junction.phaseCount > 0, lightsPossible = junction.lightPhases >= 2, edited = junction.controls != null || junction.laneEdits != null, branches };
        }

        static object[] Lanes(RoadIntersection junction, int branch)
        {
            List<object> list = new List<object>();
            for (int lane = 0; lane < LanesPerEnd; lane++)
            {
                TrafficNode node = RoadManager.TrafficNode(junction.LaneNode(branch, lane));
                if (!Drivable(node)) continue;
                list.Add(new
                {
                    lane, arrives = node.Arrives, bus = node.commute == 2,
                    to = !node.Arrives || node.connections == null ? null : node.connections.Select(target => new[] { target.x, target.y % LanesPerEnd }).ToArray() // [road, lane]
                });
            }
            return list.ToArray();
        }

        static bool DeadLane(RoadIntersection junction, out string error)
        {
            error = null;
            for (int branch = 0; branch < junction.splinesBranch.Count; branch++)
                for (int lane = 0; lane < LanesPerEnd; lane++)
                {
                    TrafficNode node = RoadManager.TrafficNode(junction.LaneNode(branch, lane));
                    if (!Drivable(node) || !node.Arrives || (node.connections != null && node.connections.Length > 0)) continue;
                    error = "Lane " + lane + " of road " + junction.splinesBranch[branch].x + " would lead nowhere.";
                    return true;
                }
            return false;
        }

        static bool Drivable(TrafficNode node) => node.exists && (node.commute == 0 || node.commute == 2);

        static RoadIntersection Find(Vector3 at, out string error)
        {
            object[] arguments = { true, null };
            if (canEdit == null) { error = "This game version has another road editor: this command needs an update of the mod."; return null; }
            if (!(bool)canEdit.Invoke(null, arguments)) { error = (string)arguments[1]; return null; }
            int index = SGModEdit.JunctionAt(at, 3);
            RoadIntersection junction = index < 0 ? null : RoadManager._.GetIntersection(index);
            error = null;
            if (junction == null) error = "No junction there.";
            else if (!junction.withSurface || junction.HasHighwayLayout) error = "This is a road end, a bend or a highway junction: it has no signals or lanes to set.";
            return junction;
        }

        // The road that leaves the junction towards that point
        static int Branch(RoadIntersection junction, JToken token, out string error)
        {
            error = null;
            JArray array = token as JArray;
            if (array == null || array.Count < 2) { error = "from and to are points [x, z] in the direction of a road."; return -1; }
            Vector2 wanted = new Vector2((float)array[0] - junction.center.x, (float)array[array.Count - 1] - junction.center.z).normalized;
            int best = -1;
            float score = 0.7f;
            for (int i = 0; i < junction.splinesBranch.Count; i++)
            {
                Vector3 toward = Toward(junction, i) - junction.center;
                float match = Vector2.Dot(wanted, new Vector2(toward.x, toward.z).normalized);
                if (match <= score) continue;
                score = match;
                best = i;
            }
            if (best < 0) error = "No road leaves the junction in that direction.";
            return best;
        }

        static Vector3 Toward(RoadIntersection junction, int branch)
        {
            SplinePoint point = junction.PointAt(branch);
            Vector3 handle = junction.splinesBranch[branch].y == 0 ? point.tangent2 : point.tangent;
            Vector3 direction = handle - point.position;
            direction.y = 0;
            return junction.center + direction.normalized * 30;
        }

        static double[] Flat(Vector3 v) => new[] { Math.Round(v.x, 1), Math.Round(v.z, 1) };
    }
}
