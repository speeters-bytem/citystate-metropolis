using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ClaudeBridge
{
    // The roundabout tool of game 2.0: a junction on the ground becomes a roundabout, a dead end a turning circle, and back.
    // The game's own tool plans, checks and builds it; here it gets its junction and size from the command instead of the cursor
    class RoundaboutJob : Job
    {
        static readonly FieldInfo preview = Field("preview"), material = Field("previewMaterial"), hovered = Field("hovered"), back = Field("back"), plan = Field("plan"), refusal = Field("refusal"), price = Field("price");
        static readonly MethodInfo validate = AccessTools.Method(typeof(RoundaboutTool), "Validate"), build = AccessTools.Method(typeof(RoundaboutTool), "Build");

        static FieldInfo Field(string name) => AccessTools.Field(typeof(RoundaboutTool), name);

        readonly JObject command;
        readonly Dictionary<string, object> data;
        readonly Vector3 at;
        readonly bool mayBorrow;

        public RoundaboutJob(JObject command, Dictionary<string, object> data, Vector3 at, bool mayBorrow)
        {
            this.command = command;
            this.data = data;
            this.at = at;
            this.mayBorrow = mayBorrow;
        }

        public override IEnumerator Run()
        {
            RoundaboutTool tool = RoundaboutTool._;
            if (tool == null || validate == null || build == null || new[] { preview, material, hovered, back, plan, refusal, price }.Any(field => field == null)) { error = "This game version has another roundabout tool: the mod needs an update."; yield break; }
            if (RoadTool._.isBusy) { error = "The road tool is building a road: try again next frame."; yield break; }
            if (!ToolManager._.AllToolsDisabled()) { error = "A tool is open in the game. Close it and try again."; yield break; }

            int index = SGModEdit.JunctionAt(at, 3);
            RoadIntersection junction = index < 0 ? null : RoadManager._.GetIntersection(index);
            if (junction == null) { error = "No junction there."; yield break; }
            // As the tool's own choice of junctions
            if (!junction.withSurface || junction.isBridge || junction.isTunnel || junction.HasHighwayLayout || junction.RampEndpoint >= 0) { error = "Only a junction or dead end of streets on the ground can be a roundabout: no highways, ramps, bridges or tunnels."; yield break; }
            bool remove = (bool?)command["remove"] ?? false;
            if (remove && !junction.IsRoundabout) { error = "That is not a roundabout."; yield break; }

            Bulldozer bulldozer = ToolManager._.bulldozer;
            RoadIntersection shown = Preview(tool);
            try
            {
                float? diameter = (float?)command["diameter"];
                float size = diameter / 2 ?? (junction.IsRoundabout ? junction.size : 0); // 0: the smallest that fits
                RoundaboutPlan planned = shown.BuildRoundaboutPreview(junction, (byte)(remove ? 0 : 1), size, (Material)material.GetValue(tool));
                hovered.SetValue(tool, junction);
                back.SetValue(tool, remove);
                plan.SetValue(tool, planned);
                validate.Invoke(tool, null);
                string refused = (string)refusal.GetValue(tool);
                if (planned != null)
                {
                    data["diameter"] = Math.Round(planned.size * 2, 1);
                    data["lanes"] = planned.lanes;
                    if (planned.minSize >= 0) data["diameters"] = new[] { Math.Round(planned.minSize * 2, 1), Math.Round(planned.maxSize * 2, 1) };
                }
                if (refused != null) { error = Loc._.Text(refused) + " (" + refused + ")"; yield break; }
                if (!remove && junction.IsRoundabout && planned.size == junction.size && planned.lanes == junction.plan.lanes) { error = "It is a roundabout of that size already."; yield break; }

                List<LotUnit> lots = bulldozer.selection.OfType<LotUnit>().ToList();
                double demolition = bulldozer.SelectionCost(), cost = (double)price.GetValue(tool);
                data["demolishes"] = lots.Count;
                data["residents"] = lots.Sum(lot => lot.data.residents);
                data["workers"] = lots.Sum(lot => lot.data.workers);
                data["otherObjects"] = bulldozer.selection.Count - lots.Count;
                data["demolitionCost"] = Math.Round(demolition, 2);
                if ((bool?)command["quote"] ?? false) { data["quote"] = Math.Round(cost + demolition, 2); yield break; }
                if (lots.Count > 0 && !((bool?)command["demolish"] ?? false)) { error = lots.Count + " buildings with " + data["residents"] + " residents and " + data["workers"] + " workers stand in the way. Set demolish to take them down, or give a smaller diameter."; yield break; }
                if (cost + demolition > ((double?)command["maxCost"] ?? double.MaxValue)) { error = "It costs " + Math.Round(cost + demolition) + ", more than maxCost."; yield break; }
                if (cost + demolition > Math.Max(0, Budget._.balance) && !mayBorrow) { error = "It costs " + Math.Round(cost + demolition) + " and the city has " + Math.Round(Budget._.balance) + ". Set allowLoan to borrow the rest."; yield break; }

                int[] lines = TrafficManager._.transitBusLines.Where(line => TrafficManager.allPaths[line] != null && TrafficManager.allPaths[line].Any(step => junction.splinesBranch.Any(branch => branch.x == step.x))).ToArray();
                Budget._.Charge(cost); // The demolition is charged as it happens
                charged = cost + demolition;
                IEnumerator steps = (IEnumerator)build.Invoke(tool, new object[] { junction, (byte)(remove ? 0 : 1), remove ? 0f : planned.size, remove ? new List<Vector2Int>() : planned.joints });
                try { while (steps.MoveNext()) yield return null; }
                finally { RoadTool._.isBusy = false; }
                if (junction == null || junction.IsRoundabout == remove) { error = "The game did not build it. The price was charged."; yield break; }
                data["roundabout"] = junction.IsRoundabout;
                int[] lost = lines.Where(line => !TrafficManager._.transitBusLines.Contains(line)).ToArray();
                if (lost.Length > 0) data["busLinesLost"] = lost;
            }
            finally
            {
                bulldozer.selection.Clear();
                hovered.SetValue(tool, null);
                plan.SetValue(tool, null);
                back.SetValue(tool, false);
                if (shown != null) shown.HidePreview();
            }
        }

        // The tool makes these the first time the player opens it
        static RoadIntersection Preview(RoundaboutTool tool)
        {
            RoadIntersection shown = preview.GetValue(tool) as RoadIntersection;
            if (shown != null) return shown;
            shown = new GameObject("RoundaboutPreview").AddComponent<RoadIntersection>();
            preview.SetValue(tool, shown);
            material.SetValue(tool, new Material(RoadTool._.helperMat));
            return shown;
        }

        // For state.json; null for an ordinary junction
        public static object Describe(int index)
        {
            RoadIntersection junction = RoadManager._.GetIntersection(index);
            return junction == null || !junction.IsRoundabout ? null : new { diameter = Math.Round(junction.size * 2, 1), lanes = junction.plan?.lanes };
        }
    }
}
