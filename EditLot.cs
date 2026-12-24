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
    // Changes a finished lot while its building stays, as the Edit option of game 2.0 does. The outer borders stay where they are:
    // the game can't move them. The change is made on a draft that is never shown, so a quote leaves no trace
    class EditLotJob : Job
    {
        const float StepWait = 60;
        const double PerPersonLost = 10; // LotTool.PayLayoutChange

        static readonly MethodInfo paintTile = AccessTools.Method(typeof(LotDesigner), "PaintTile");
        static readonly MethodInfo redesignAround = AccessTools.Method(typeof(LotDesigner), "RedesignAround");
        static readonly string[] classNames = { "low", "middle", "upper" };

        readonly JObject command;
        readonly Dictionary<string, object> data;
        readonly LotUnit lot;
        LotUnit draft;

        public EditLotJob(JObject command, Dictionary<string, object> data, LotUnit lot)
        {
            this.command = command;
            this.data = data;
            this.lot = lot;
        }

        public override IEnumerator Run()
        {
            if (paintTile == null || redesignAround == null) { error = "This game version changed its lot editor: the mod needs an update."; yield break; }
            if (lot == null) { error = "No lot there."; yield break; }
            if (!lot.finished) { error = "Only a finished building can be edited, and not while the player is editing it."; yield break; }
            if (LotDesigner._ == null || LotDesigner.booleans == null) { error = "The game's zoning tool is not ready: open and close it once."; yield break; }
            bool applied = false;
            try
            {
                MakeDraft();
                error = Change();
                if (error != null) yield break;
                if (!draft.HasBuilding()) { error = "The building needs at least two cells side by side."; yield break; }
                draft.UpdateLotStats();

                int before = lot.data.Occupants(), after = draft.data.Occupants();
                double cost = draft.ConstructionPrice(draft.data.floorsReal) - lot.ConstructionPrice(lot.data.floorsReal);
                if (lot.rci != RCI.S) cost += Math.Max(0, before - after) * PerPersonLost;
                data["places"] = new[] { before, after }; // Residents, or jobs
                data["carSpaces"] = new[] { LotManager.parking.CountCarSlots(lot), LotManager.parking.CountCarSlots(draft) };
                data["parkingScore"] = new[] { Math.Round(lot.realtime.parking), Math.Round(draft.realtime.parking) };
                data["landscaping"] = new[] { Math.Round(lot.realtime.landscaping), Math.Round(draft.realtime.landscaping) };
                data["layout"] = Map(draft);
                if ((bool?)command["quote"] ?? false) { data["quote"] = Math.Round(cost, 2); yield break; }
                if (after < before && !((bool?)command["allowLoss"] ?? false)) { error = "The building would hold " + after + " people instead of " + before + ". Set allowLoss to accept that."; yield break; }
                if (cost > ((double?)command["maxCost"] ?? double.MaxValue)) { error = "It costs " + Math.Round(cost) + ", more than maxCost."; yield break; }
                if (cost > Math.Max(0, Budget._.balance) && !((bool?)command["allowLoan"] ?? false)) { error = "It costs " + Math.Round(cost) + " and the city has " + Math.Round(Budget._.balance) + ". Set allowLoan to borrow the rest."; yield break; }

                Budget._.Charge(cost);
                charged = cost;
                applied = true;
                lot.draft = draft;
                VPIGBuildingManager.UnregisterLot(lot);
                lot.ClearLotProps();
                lot.StartCoroutine(lot.ApplyDraft()); // Takes the draft down itself
                float deadline = Time.unscaledTime + StepWait;
                while (lot != null && !lot.finished)
                {
                    if (Time.unscaledTime > deadline) { error = "The game did not finish the change in time."; yield break; }
                    yield return null;
                }
                if (lot == null) { error = "The lot is gone."; yield break; }
                data["layout"] = Map(lot);
                data["places"] = new[] { before, lot.data.Occupants() };
            }
            finally
            {
                if (!applied && draft != null) UnityEngine.Object.Destroy(draft.gameObject);
            }
        }

        // LotTool.EditLot without opening the tool
        void MakeDraft()
        {
            draft = new GameObject("Lot draft").AddComponent<LotUnit>();
            draft.original = lot;
            draft.CreateSubParents();
            draft.lotSpline = lot.lotSpline;
            draft.lineRenderer = lot.lineRenderer;
            draft.data = LotData.Clone(lot.data);
            draft.data.state = LotState.Provisional;
            draft.data.households = draft.data.clients = draft.data.serviceFleet = new LotHousehold[0];
            draft.realtime = lot.realtime;
            draft.painted = true;
        }

        string Change()
        {
            LotDesigner designer = LotTool._.lotDesigner;
            bool changed = false;
            if (command["maxFloors"] != null)
            {
                if (lot.rci == RCI.S) return "The height of a service building can't change this way: see expand_service.";
                int floors = (int)command["maxFloors"];
                if (floors < 1 || floors > byte.MaxValue) return "maxFloors must be 1 or more.";
                draft.data.zoningMaxFloors = (byte)Math.Max(EstateUtils.StepToFloors(lot.estate, EstateUtils.FloorsToStep(lot.estate, floors)), lot.data.floorsReal);
                data["maxFloors"] = new[] { (int)lot.data.zoningMaxFloors, (int)draft.data.zoningMaxFloors };
                changed = true;
            }
            if (command["classes"] is JArray classes)
            {
                if (lot.rci == RCI.S) return "classes is for homes and businesses.";
                List<string> wanted = classes.Select(name => ((string)name).ToLowerInvariant()).ToList();
                if (wanted.Any(name => !classNames.Contains(name))) return "classes may hold low, middle and upper.";
                for (int i = 0; i < 3; i++) draft.data.booleans[3 + i] = wanted.Contains(classNames[i]);
                if (EstateUtils.GetAllowedEstates(lot.rci, draft.data.booleans).Length == 0) return "These classes leave nothing to build. Businesses have middle and upper only.";
                changed = true;
            }
            if (command["color"] != null)
            {
                int color = (int)command["color"];
                if (color < 0 || color >= ColorManager._.wallColorSets.Length) return "color must be 0 to " + (ColorManager._.wallColorSets.Length - 1) + ".";
                draft.data.colors = new (byte, byte)[] { ((byte)color, 255), (255, 255), ((byte)color, 255), (255, 255), (255, 255) }; // LotDesigner.ApplyRegulations
                changed = true;
            }
            bool parking = false;
            if (command["parking"] != null)
            {
                int percent = (int)command["parking"];
                if (percent < designer.parkingFootprint.minValue * 10 || percent > designer.parkingFootprint.maxValue * 10) return "parking must be " + designer.parkingFootprint.minValue * 10 + " to " + designer.parkingFootprint.maxValue * 10 + ".";
                draft.data.parkingFootprint = (byte)(percent / 10);
                parking = true;
            }
            if (command["garage"] != null) { draft.data.booleans[1] = (bool)command["garage"]; parking = true; }

            // LotDesigner.RedrawLot: the game draws the whole lot again, or only its parking
            if (command["footprint"] != null)
            {
                float share = (float)command["footprint"], least = LotBuilding.FootprintCoverage(designer.buildingFootprint.minValue) * 100, most = LotBuilding.FootprintCoverage(designer.buildingFootprint.maxValue) * 100;
                if (share < Mathf.Floor(least) || share > Mathf.Ceil(most)) return "footprint must be " + Mathf.Floor(least) + " to " + Mathf.Ceil(most) + ": the part of the lot under the building, in percent.";
                float chosen = designer.buildingFootprint.value; // The game reads the player's slider
                try
                {
                    designer.buildingFootprint.SetValueWithoutNotify(Mathf.Round((share / 100 - LotBuilding.FootprintCoverage(0)) / (LotBuilding.FootprintCoverage(1) - LotBuilding.FootprintCoverage(0))));
                    for (int x = 0; x < draft.data.xSize; x++)
                        for (int z = 0; z < draft.data.zSize; z++)
                        {
                            LotTile tile = draft.data.grid[x, z];
                            if (tile.exists) draft.data.grid[x, z] = new LotTile(tile.x, tile.z, tile.position);
                        }
                    draft.DesignLayout();
                }
                finally { designer.buildingFootprint.SetValueWithoutNotify(chosen); }
                changed = true;
            }
            else if (parking)
            {
                draft.data.SetOccupants(LotBuilding.CountInhabitedBlocks(draft, draft.estate, draft.data.floorsReal));
                draft.DesignParking();
            }
            changed |= parking;

            if (command["paint"] is JArray strokes)
            {
                foreach (JToken stroke in strokes)
                {
                    string wrong = Paint(designer, stroke);
                    if (wrong != null) return wrong;
                }
                changed = true;
            }
            return changed ? null : "Give footprint, parking, garage, maxFloors, classes, color or paint.";
        }

        // {"cells": [[x, z], ...], "type": "Building", "level": 2}: as the brush of the lot editor, cell by cell in this order
        string Paint(LotDesigner designer, JToken stroke)
        {
            if (!Enum.TryParse((string)stroke["type"], true, out TileType type) || !Enum.IsDefined(typeof(TileType), type)) return "type must be one of " + string.Join(", ", Enum.GetNames(typeof(TileType))) + ".";
            int level = (int?)stroke["level"] ?? 2;
            if (level < 0 || level > 2) return "level must be 0, 1 or 2 (2: the full height).";
            if (!(stroke["cells"] is JArray cells) || cells.Count == 0) return "Every stroke needs cells: [[x, z], ...].";
            bool parks = type == TileType.ParkingSlot || type == TileType.ParkingAccess;
            foreach (JToken cell in cells)
            {
                int x = (int)cell[0], z = (int)cell[1];
                LotTile tile = x < 0 || z < 0 || x >= draft.data.xSize || z >= draft.data.zSize ? default : draft.GetTileAt(x, z);
                if (!tile.exists) return "Cell [" + x + ", " + z + "] is not part of this lot.";
                // LotDesigner.BrushRefusal
                string refusal = parks ? LotParking.ParkingRefusal(draft, tile, type)
                    : (type == TileType.Building || type == TileType.WalkingAccess) && !draft.CanPave(tile, type == TileType.Building) ? "tooSteep" : null;
                if (refusal != null) return "Cell [" + x + ", " + z + "]: " + Loc._.Text(refusal) + " (" + refusal + ")";
                if (type == TileType.Building && !draft.CanBuildOnTile(tile)) return "Cell [" + x + ", " + z + "]: this building must stay off the edge of its lot.";
                if (parks)
                {
                    LotManager.parking.DrawParking(draft, tile, type);
                    redesignAround.Invoke(designer, new object[] { draft, tile, type });
                }
                else paintTile.Invoke(designer, new object[] { draft, tile, type, level });
            }
            return null;
        }

        // One text per row from the road side (z = 0) to the back; the position in the text is x
        public static string[] Map(LotUnit lot)
        {
            const string letters = "BPAWOTF";
            string[] rows = new string[lot.data.zSize];
            for (int z = 0; z < rows.Length; z++)
                rows[z] = new string(Enumerable.Range(0, lot.data.xSize).Select(x =>
                {
                    LotTile tile = lot.data.grid[x, z];
                    return !tile.exists ? '.' : tile.type == (byte)TileType.Building && tile.level < 2 ? (char)('0' + tile.level) : letters[tile.type];
                }).ToArray());
            return rows;
        }

        public static void Inspect(LotUnit lot, Dictionary<string, object> data, out string error)
        {
            error = lot == null ? "No lot there." : null;
            if (error != null) return;
            data["index"] = lot.data.lotIndex;
            data["finished"] = lot.finished;
            data["layout"] = Map(lot);
            data["legend"] = "Rows from the road side to the back. B building at full height, 1 and 0 lower parts, P parking space, A driveway, W path, O object, T tree, F free, . outside the lot";
            data["maxFloors"] = lot.data.zoningMaxFloors;
            data["floors"] = lot.data.floorsReal;
            data["parking"] = lot.data.parkingFootprint * 10;
            data["garage"] = lot.data.booleans[1];
            if (lot.rci != RCI.S) data["classes"] = classNames.Where((name, i) => lot.data.booleans[3 + i]).ToArray();
            data["color"] = lot.data.colors?[0].Item1;
        }
    }
}
