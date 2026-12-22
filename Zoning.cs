using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

// Zoning through the game's own zoning tool (LotTool), which has no modding API: the tool's checks, prices and terraforming
// all apply. The tool reads the mouse position, so while a job runs the bridge stands in for the cursor and the player's
// tools stay closed. A game update can break this file; the rest of the mod only uses the documented API.
namespace ClaudeBridge
{
    // Runs over several frames. BridgeRunner advances it once per frame and disposes it, which always runs the clean-up.
    class ZoningJob
    {
        public static bool active;      // The bridge holds the cursor
        public static bool patched;     // The Harmony patches below are in place
        const float ToolWait = 60, StepWait = 60;

        static readonly MethodInfo autoDelimitLot = AccessTools.Method(typeof(LotTool), "AutoDelimitLot");
        static readonly MethodInfo multiMode = AccessTools.Method(typeof(LotTool), "MultiMode");
        static readonly FieldInfo feasible = AccessTools.Field(typeof(LotTool), "feasible");
        static readonly FieldInfo refusal = AccessTools.Field(typeof(LotTool), "refusal");
        static readonly FieldInfo previewCost = AccessTools.Field(typeof(LotTool), "previewConstructionCost");
        static readonly FieldInfo prepareLots = AccessTools.Field(typeof(LotTool), "prepareLots_");
        static readonly FieldInfo multiBuilding = AccessTools.Field(typeof(LotTool), "multiBuilding");
        static readonly FieldInfo multiTempLots = AccessTools.Field(typeof(LotTool), "multiTempLots");
        static readonly FieldInfo lotPreview = AccessTools.Field(typeof(LotTool), "lotPreview");
        static readonly FieldInfo lotUnitPreview = AccessTools.Field(typeof(LotTool), "lotUnitPreview");
        static readonly FieldInfo activeAnchors = AccessTools.Field(typeof(LotManager), "activeAnchors");

        public string error;
        public double charged;          // What the game took from the budget
        readonly JObject command;
        readonly Dictionary<string, object> data;
        readonly Vector3 at;
        readonly bool row;
        readonly LotTool tool = LotTool._;

        public ZoningJob(JObject command, Dictionary<string, object> data, Vector3 at, bool row)
        {
            this.command = command;
            this.data = data;
            this.at = at;
            this.row = row;
        }

        // Names of the game members a new version no longer has; null when all are there
        public static string Missing()
        {
            Dictionary<string, object> members = new Dictionary<string, object>
            {
                ["AutoDelimitLot"] = autoDelimitLot, ["MultiMode"] = multiMode, ["feasible"] = feasible, ["refusal"] = refusal,
                ["previewConstructionCost"] = previewCost, ["prepareLots_"] = prepareLots, ["multiBuilding"] = multiBuilding,
                ["multiTempLots"] = multiTempLots, ["lotPreview"] = lotPreview, ["lotUnitPreview"] = lotUnitPreview, ["activeAnchors"] = activeAnchors
            };
            if (!patched) members["cursor patch"] = null;
            string names = string.Join(", ", members.Where(member => member.Value == null).Select(member => member.Key));
            return names == "" ? null : names;
        }

        public IEnumerator Run()
        {
            string missing = Missing();
            if (missing != null) { error = "This game version changed the zoning tool (" + missing + "). The mod needs an update."; yield break; }

            float deadline = Time.unscaledTime + ToolWait;
            while (!ToolManager._.AllToolsDisabled() || tool.IsApproving || tool.urbanPlannerLots.Count > 0)
            {
                if (Time.unscaledTime > deadline) { error = "A tool is open in the game, or zoned lots wait for approval. Close it and try again."; yield break; }
                yield return null;
            }
            // The panel fills its settings when it is first shown
            if (LotDesigner._ == null || LotDesigner.booleans == null)
            {
                ToolManager._.SwitchTool("Lot");
                for (int i = 0; i < 5; i++) yield return null;
                ToolManager._.CloseTools();
                yield return null;
            }
            if (LotDesigner._ == null || LotDesigner.booleans == null || !tool.gameObject.activeInHierarchy) { error = "The game's zoning tool is not ready."; yield break; }

            List<LotUnit> lots = new List<LotUnit>();
            active = true;
            try
            {
                error = Configure();
                if (error != null) yield break;

                // The road's zoning points near the cursor become anchors, in a coroutine of the game
                Raycaster.hit.point = at;
                tool.SetToolMode((int)(row ? LotTool.ToolMode.Multi : LotTool.ToolMode.Singolo));
                LotManager.updateAnchors = true;
                deadline = Time.unscaledTime + StepWait;
                while (LotManager.updateAnchors || LotManager.isUpdatingAnchors)
                {
                    if (Time.unscaledTime > deadline) { error = "The game did not prepare its zoning points in time."; yield break; }
                    yield return null;
                }
                if (!NearestAnchor(out BezierPoint anchor)) { error = "No free road side within 30 m of that point. Highways and footpaths can't be zoned."; yield break; }
                data["roadPoint"] = new[] { Mathf.Round(anchor.position.x * 100) / 100, Mathf.Round(anchor.position.z * 100) / 100 };

                if (row)
                {
                    IEnumerator plan = (IEnumerator)multiMode.Invoke(tool, new object[] { false, anchor });
                    while (plan.MoveNext()) yield return null;
                    List<LotUnit> planned = (List<LotUnit>)multiTempLots.GetValue(tool);
                    int max = Math.Max(1, (int?)command["max"] ?? 8);
                    while (planned.Count > max)
                    {
                        LotUnit surplus = planned[planned.Count - 1];
                        planned.RemoveAt(planned.Count - 1);
                        surplus.ClearLandUseDecals();
                        UnityEngine.Object.Destroy(surplus.gameObject);
                    }
                    if (planned.Count == 0) { error = "No lot fits along the road there."; yield break; }
                    double cost = planned.Sum(lot => lot.ConstructionPrice(lot.data.floorsReal));
                    if (!Accept(cost, planned.ToArray()))
                    {
                        foreach (LotUnit lot in planned)
                        {
                            lot.ClearLandUseDecals();
                            UnityEngine.Object.Destroy(lot.gameObject);
                        }
                        planned.Clear();
                        yield break;
                    }
                    multiBuilding.SetValue(tool, true);
                    IEnumerator build = (IEnumerator)multiMode.Invoke(tool, new object[] { true, default(BezierPoint) });
                    while (build.MoveNext()) yield return null;
                }
                else
                {
                    autoDelimitLot.Invoke(tool, new object[] { anchor, 0, 0 });
                    if (!(bool)feasible.GetValue(tool))
                    {
                        string reason = (string)refusal.GetValue(tool);
                        error = reason == null ? "No lot fits there." : Loc._.Text(reason) + " (" + reason + ")";
                        yield break;
                    }
                    double cost = (double)previewCost.GetValue(tool);
                    if (!Accept(cost, (LotUnit)lotUnitPreview.GetValue(tool))) yield break;
                    tool.BuildDefinitive();
                }

                lots.AddRange(tool.urbanPlannerLots);
                if (lots.Count == 0) { error = "The game did not place the lot."; yield break; }
                // The game levels the ground, and gives up lots that turn out too steep (refunded)
                deadline = Time.unscaledTime + StepWait;
                while (prepareLots.GetValue(tool) != null)
                {
                    if (Time.unscaledTime > deadline) { error = "The game did not finish preparing the lots in time."; yield break; }
                    yield return null;
                }
                lots.RemoveAll(lot => lot == null || !tool.urbanPlannerLots.Contains(lot));
                if (lots.Count == 0) { error = "Too steep: the game cancelled and refunded it."; yield break; }
                double paid = lots.Sum(lot => tool.provisionalLotCosts.TryGetValue(lot, out double value) ? value : 0);

                ToolManager._.OpenLandUseAccept(false);
                tool.ApproveLotsButtonClicked();
                deadline = Time.unscaledTime + StepWait;
                while (tool.IsApproving)
                {
                    if (Time.unscaledTime > deadline) { error = "The game did not approve the lots in time."; yield break; }
                    yield return null;
                }
                charged = paid;
                data["lots"] = lots.Where(lot => lot != null).Select(lot => new
                {
                    index = lot.data.lotIndex, center = new[] { Mathf.Round(lot.data.center.x * 10) / 10, Mathf.Round(lot.data.center.z * 10) / 10 },
                    cells = new[] { lot.data.xSize, lot.data.zSize }, tooLargeForPopulation = World._.economy.LotTooLargeForPopulation(lot)
                }).ToArray();
            }
            finally
            {
                CleanUp();
                active = false;
            }
        }

        // False: don't build. Either the price is refused (error is set), or the command only asked for it
        bool Accept(double cost, params LotUnit[] planned)
        {
            if ((string)command["use"] == "S" && planned.Length == 1 && planned[0] != null)
            {
                LotUnit lot = planned[0];
                int jobs = EstateUtils.Occupants(lot.estate, lot.data.floorsReal, lot.data.service, LotBuilding.CountInhabitedBlocks(lot, lot.estate, lot.data.floorsReal));
                data["jobs"] = jobs;
                data["monthly"] = Math.Round(Services.Monthly(lot.data.service, jobs));
            }
            if ((bool?)command["quote"] ?? false)
            {
                data["quote"] = Math.Round(cost, 2);
                data["planned"] = planned.Select(lot => new { cells = new[] { lot.data.xSize, lot.data.zSize }, floors = lot.data.floorsReal }).ToArray();
                return false;
            }
            double? most = (double?)command["maxCost"];
            error = cost > most ? "It costs " + Math.Round(cost) + ", more than the maxCost of " + Math.Round(most.Value) + "." : Unaffordable(cost);
            return error == null;
        }

        // The game counts its automatic loan as money the city has: only borrow when the command says so
        string Unaffordable(double cost)
        {
            if (!Budget._.CanAfford(cost)) return "The city can't afford it: " + Math.Round(cost) + ".";
            if (cost > Budget._.balance && !((bool?)command["allowLoan"] ?? false)) return "It costs " + Math.Round(cost) + " and the city has " + Math.Round(Budget._.balance) + ". Set allowLoan to borrow the rest.";
            return null;
        }

        // The settings of the zoning panel: the game's preset for this use and density, then the command's own values
        string Configure()
        {
            LotDesigner designer = tool.lotDesigner;
            if (!Enum.TryParse((string)command["use"], out RCI use) || !Enum.IsDefined(typeof(RCI), use)) return "use must be R (homes), C (shops), O (offices), I (industry) or S (service).";
            if (!Enum.TryParse((string)command["density"] ?? "Medium", true, out LotDesigner.Density density) || !Enum.IsDefined(typeof(LotDesigner.Density), density)) return "density must be Low, Medium or High.";
            ServiceType service = ServiceType.None;
            if (use == RCI.S)
            {
                if (row) return "Services are placed one at a time: use zone.";
                string name = (string)command["service"];
                if (!designer.servicePresets.Any(preset => preset.presetName == name && preset.density == density) || !Enum.TryParse(name, out service))
                    return "No " + density + " preset for service '" + name + "'. See zoning.services in state.json.";
            }
            designer.selectedRCI = use;
            designer.selectedService = service;
            designer.ApplyDensityPreset((int)density);

            if (command["width"] != null) designer.lotWidth.value = (int)command["width"];
            if (command["depth"] != null) designer.lotDepth.value = (int)command["depth"];
            EstateType estate = use == RCI.S ? EstateUtils.GetEstatTypeFromServiceType(service) : EstateUtils.GetDefaultEstate(use);
            if (command["maxFloors"] != null) designer.maxFloorsX2.value = EstateUtils.FloorsToStep(estate, (int)command["maxFloors"]);
            if (command["minFloors"] != null && use != RCI.S)
            {
                designer.floorMode = LotDesigner.FloorMode.Range;
                designer.minFloorsX2.value = EstateUtils.FloorsToStep(estate, (int)command["minFloors"]);
            }
            if (command["parking"] != null)
            {
                int percent = (int)command["parking"];
                if (percent < designer.parkingFootprint.minValue * 10 || percent > designer.parkingFootprint.maxValue * 10) return "parking must be " + designer.parkingFootprint.minValue * 10 + " to " + designer.parkingFootprint.maxValue * 10 + ".";
                designer.parkingFootprint.value = percent / 10;
            }
            if (command["garage"] != null) LotDesigner.booleans[1] = (bool)command["garage"]; // Parking under the building
            designer.SliderValueChanged();

            if (command["classes"] is JArray classes && use != RCI.S)
            {
                string[] names = { "low", "middle", "upper" };
                List<string> wanted = classes.Select(name => ((string)name).ToLowerInvariant()).ToList();
                if (wanted.Any(name => !names.Contains(name))) return "classes may hold low, middle and upper.";
                bool[] allowed = (bool[])LotDesigner.booleans.Clone();
                for (int i = 0; i < 3; i++) allowed[3 + i] = wanted.Contains(names[i]);
                if (EstateUtils.GetAllowedEstates(use, allowed).Length == 0) return "These classes leave nothing to build. Businesses have middle and upper only.";
                Array.Copy(allowed, LotDesigner.booleans, allowed.Length);
            }
            data["settings"] = new { width = (int)designer.lotWidth.value, depth = (int)designer.lotDepth.value, minFloors = designer.minFloorReal, maxFloors = designer.maxFloorReal };
            return null;
        }

        bool NearestAnchor(out BezierPoint nearest)
        {
            nearest = default;
            float best = 30;
            foreach (LotAnchor anchor in (List<LotAnchor>)activeAnchors.GetValue(LotManager._))
            {
                if (anchor.bp.code != 2 || RoadManager._.GetRoad(anchor.bp.splineIndex) == null) continue; // 2: a free point along a road
                float distance = Vector2.Distance(new Vector2(anchor.bp.position.x, anchor.bp.position.z), new Vector2(at.x, at.z));
                if (distance >= best) continue;
                best = distance;
                nearest = anchor.bp;
            }
            return best < 30;
        }

        // As the tool does when it closes. Lots still waiting are cancelled, which refunds them
        void CleanUp()
        {
            try
            {
                foreach (LotUnit lot in tool.urbanPlannerLots.ToArray())
                    if (tool.urbanPlannerLots.Contains(lot)) tool.CancelProvisionalLot(lot);
                ToolManager._.OpenLandUseAccept(false);
                tool.SetToolMode((int)LotTool.ToolMode.Singolo);
                LotUnit unit = lotUnitPreview.GetValue(tool) as LotUnit;
                if (unit != null) unit.ClearLandUseDecals();
                GameObject preview = lotPreview.GetValue(tool) as GameObject;
                if (preview != null) UnityEngine.Object.Destroy(preview);
                tool.manualFirstPointHelper.transform.position = new Vector3(0, 10000, 0);
                tool.constructionCostToolTip.Hide();
                LotManager._.HideAllAnchors();
                LotManager.updateAnchors = false;
                VPIGFloraManager.interactionRadius = 0;
            }
            catch (Exception exception) { Debug.LogError("[Claude Bridge] Zoning clean-up: " + exception); }
        }
    }

    // The cursor stays where the job put it
    [HarmonyPatch(typeof(Raycaster), "Update")]
    static class CursorPatch
    {
        static bool Prefix() => !ZoningJob.active;
    }

    // The player's tools share the zoning tool's state: they open again when the job is done
    [HarmonyPatch(typeof(ToolManager), nameof(ToolManager.SwitchTool))]
    static class ToolPatch
    {
        static bool Prefix()
        {
            if (!ZoningJob.active) return true;
            try { SGModAPI.Notify("Claude is zoning, one moment", 2); }
            catch (Exception exception) { Debug.LogError("[Claude Bridge] " + exception); }
            return false;
        }
    }
}
