using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using FLOW;
using UnityEngine;

namespace ClaudeBridge
{
    // Parks, plazas, ponds and single trees of game 2.0, through the game's own tools. A new park is zoned: see ZoningJob
    static class Greenery
    {
        const double TreePrice = 5, PondPrice = 500, PondUpkeep = 150; // As the game's terrain tool
        const float PondReach = 5, CellSize = 4;
        const int MaxTrees = 500;

        static readonly MethodInfo planPlaza = AccessTools.Method(typeof(PlazaTool), "Plan"), placePlaza = AccessTools.Method(typeof(PlazaTool), "Place"), clearPlaza = AccessTools.Method(typeof(PlazaTool), "ClearPreview");
        static readonly FieldInfo plazaPoints = AccessTools.Field(typeof(PlazaTool), "points"), plazaShape = AccessTools.Field(typeof(PlazaTool), "shape"), plazaCenter = AccessTools.Field(typeof(PlazaTool), "center"),
            plazaRadius = AccessTools.Field(typeof(PlazaTool), "radius"), plazaTurn = AccessTools.Field(typeof(PlazaTool), "turn"), plazaPreview = AccessTools.Field(typeof(PlazaTool), "preview"),
            plazaRefusal = AccessTools.Field(typeof(PlazaTool), "refusal"), plazaBuilt = AccessTools.Field(typeof(PlazaTool), "built");
        static readonly MethodInfo planPond = AccessTools.Method(typeof(TerrainTool), "PlanPond");
        static readonly FieldInfo pondLevel = AccessTools.Field(typeof(TerrainTool), "pondLevel"), pondBottom = AccessTools.Field(typeof(TerrainTool), "pondBottom"),
            pondFlooded = AccessTools.Field(typeof(TerrainTool), "pondFlooded"), pondVertices = AccessTools.Field(typeof(TerrainTool), "pondVertices");

        static readonly string[] measures = Enum.GetNames(typeof(ParkKind));

        // For state.json
        public static object Export() => new
        {
            styles = Enum.GetNames(typeof(ParkTool.Layout)),
            pavings = Surfaces._.pavings.Select(paving => paving.name).ToArray(),
            plazaShapes = new[] { "points", "curve" }.Concat(ToolManager._.plazaTool.Shapes.Select(shape => shape.name)).ToArray(),
            trees = VPIGFloraManager._.prototypes.Select(prototype => prototype.prototypeName).ToArray(),
            parks = Parks._.parks.Select((park, i) => new
            {
                index = i, center = Flat(park.middle), bordered = park.border != null, score = R(park.score), potential = R(park.potential), upkeep = Math.Round(park.weight * 20 * Budget._.WageIndex()),
                park.visits, park.visitsWanted, park.entrances, park.entrancesWanted, park.deadEnds, variety = R(park.variety), treeShare = R(park.treeShare),
                have = Named(park.have), wanted = Named(park.wanted), objects = park.members.Count
            }).ToArray(),
            ponds = TerrainManager._.ponds.Where(pond => pond != null).Select(pond => Flat(pond.transform.position)).ToArray()
        };

        static Dictionary<string, double?> Named(float[] values) => values.Select((value, i) => (value, i)).Where(pair => pair.i > 0 && pair.i < measures.Length).ToDictionary(pair => measures[pair.i], pair => R(pair.value));
        static double? R(float value) => float.IsNaN(value) || float.IsInfinity(value) ? (double?)null : Math.Round(value, 2);
        static double[] Flat(Vector3 at) => new[] { Math.Round(at.x, 1), Math.Round(at.z, 1) };

        static bool Quote(JObject command) => (bool?)command["quote"] ?? false;

        // Null when the city may spend this much
        static string Refuse(JObject command, double cost, bool mayBorrow)
        {
            if (cost > ((double?)command["maxCost"] ?? double.MaxValue)) return "It costs " + Math.Round(cost) + ", more than maxCost.";
            if (cost > Math.Max(0, Budget._.balance) && !mayBorrow) return "It costs " + Math.Round(cost) + " and the city has " + Math.Round(Budget._.balance) + ". Set allowLoan to borrow the rest.";
            return null;
        }

        // Everything in the park with its border, as the bulldozer does with a whole park
        public static double RemovePark(JObject command, Vector3 at, Dictionary<string, object> data, out string error)
        {
            error = null;
            Bulldozer bulldozer = ToolManager._.bulldozer;
            if (bulldozer.enabled) { error = "The player has the bulldozer open."; return 0; }
            Parks.Park park = Parks._.At(at);
            if (park == null) { error = "No park there."; return 0; }
            data["objects"] = park.members.Count;
            data["score"] = R(park.score);
            double cost = bulldozer.SelectPark(park, destroy: false); // Below 0: the game pays back
            bulldozer.selection.Clear();
            if (Quote(command)) { data["quote"] = Math.Round(cost, 2); return 0; }
            bulldozer.SelectPark(park, destroy: true);
            return cost;
        }

        // points: a closed outline, curved: true to round it. Or shape: a number from plazaShapes with at, radius and turn. paving: a number from pavings
        public static double AddPlaza(JObject command, Func<JToken, string, Vector3> point, bool mayBorrow, Dictionary<string, object> data, out string error)
        {
            error = null;
            PlazaTool tool = ToolManager._.plazaTool;
            if (planPlaza == null || placePlaza == null || clearPlaza == null || new[] { plazaPoints, plazaShape, plazaCenter, plazaRadius, plazaTurn, plazaPreview, plazaRefusal, plazaBuilt }.Any(field => field == null)) { error = "This game version has another plaza tool: the mod needs an update."; return 0; }
            if (tool.enabled) { error = "The player has the plaza tool open."; return 0; }
            int paving = (int?)command["paving"] ?? 0, shape = (int?)command["shape"] ?? ((bool?)command["curved"] ?? false ? PlazaTool.FreeCurve : PlazaTool.Free);
            if (paving < 0 || paving >= Surfaces._.pavings.Length) { error = "paving must be 0 to " + (Surfaces._.pavings.Length - 1) + ". See greenery.pavings in state.json."; return 0; }
            if (shape < 0 || shape >= tool.Shapes.Length + 2) { error = "shape must be 0 to " + (tool.Shapes.Length + 1) + ". See greenery.plazaShapes in state.json."; return 0; }
            // The plaza tool paints a refused plaza with a colour of the prop tool, which only exists once the player has opened that tool
            if (PropTool._ == null) PropTool._ = ToolManager._.propTool;
            if (PropTool._.blockedTint == null) PropTool._.blockedTint = new MaterialPropertyBlock();
            List<Vector3> corners = (List<Vector3>)plazaPoints.GetValue(tool);
            object chosen = plazaShape.GetValue(tool), radius = plazaRadius.GetValue(tool), turn = plazaTurn.GetValue(tool);
            var chosenPaving = ToolManager._.paving;
            try
            {
                corners.Clear();
                Vector3 cursor;
                if (shape <= PlazaTool.FreeCurve)
                {
                    if (!(command["points"] is JArray outline) || outline.Count < 3) { error = "Give points: at least three corners [x, z]."; return 0; }
                    foreach (JToken corner in outline) corners.Add(point(corner, "points"));
                    cursor = corners[0];
                }
                else
                {
                    float size = (float?)command["radius"] ?? 12;
                    if (size < 3 || size > 50) { error = "radius must be 3 to 50."; return 0; }
                    cursor = point(command["at"], "at");
                    plazaCenter.SetValue(tool, cursor);
                    plazaRadius.SetValue(tool, size);
                    plazaTurn.SetValue(tool, (float?)command["turn"] ?? 0f);
                }
                plazaShape.SetValue(tool, shape);
                ToolManager._.paving = paving;
                plazaRefusal.SetValue(tool, null);
                planPlaza.Invoke(tool, new object[] { cursor, true });
                Surface preview = plazaPreview.GetValue(tool) as Surface;
                if (preview == null) { error = "The outline crosses itself."; return 0; }
                string refused = (string)plazaRefusal.GetValue(tool);
                if (refused != null) { error = refused; return 0; }
                float area = PlazaTool.Area(preview.loops);
                double cost = PlazaTool.Cost(preview.loops);
                data["area"] = Math.Round(area);
                data["upkeep"] = Math.Round(area / PlazaTool.FenceArea * 20 * Budget._.WageIndex(), 1);
                if (Quote(command)) { data["quote"] = cost; return 0; }
                error = Refuse(command, cost, mayBorrow);
                if (error != null) return 0;
                double before = Budget._.balance;
                placePlaza.Invoke(tool, null);
                return before - Budget._.balance;
            }
            finally
            {
                clearPlaza.Invoke(tool, null);
                corners.Clear();
                ((List<Surface>)plazaBuilt.GetValue(tool)).Clear();
                plazaShape.SetValue(tool, chosen);
                plazaRadius.SetValue(tool, radius);
                plazaTurn.SetValue(tool, turn);
                ToolManager._.paving = chosenPaving;
            }
        }

        public static double RemovePlaza(JObject command, Vector3 at, Dictionary<string, object> data, out string error)
        {
            error = null;
            Bulldozer bulldozer = ToolManager._.bulldozer;
            if (bulldozer.enabled) { error = "The player has the bulldozer open."; return 0; }
            Surface plaza = DataManager._.allPlazas.FirstOrDefault(found => found != null && found.path == null && found.Covers(new Vector2(at.x, at.z)));
            if (plaza == null) { error = "No plaza there."; return 0; }
            double cost = Bulldozer.DemolitionCost(plaza);
            if (Quote(command)) { data["quote"] = Math.Round(cost, 2); return 0; }
            bulldozer.selection.Clear();
            bulldozer.selection.Add(plaza);
            bulldozer.DestroySelection();
            return cost;
        }

        // The water fills the hollow around the point up to its lowest rim
        public static double AddPond(JObject command, Vector3 at, bool mayBorrow, Dictionary<string, object> data, out string error)
        {
            error = null;
            TerrainTool tool = ToolManager._.terrainTool;
            if (planPond == null || new[] { pondLevel, pondBottom, pondFlooded, pondVertices }.Any(field => field == null)) { error = "This game version has another pond tool: the mod needs an update."; return 0; }
            if (tool.enabled) { error = "The player has the terrain tool open."; return 0; }
            if (Pond(at) != null) { error = "There is a pond already."; return 0; }
            FlowSimulation water = TerrainManager._.flowSimulation;
            Vector3 pixel = water.GetWorldToPixelMatrix().MultiplyPoint(at);
            planPond.Invoke(tool, new object[] { new Vector2Int(Mathf.RoundToInt(pixel.x), Mathf.RoundToInt(pixel.y)) });
            float level = (float)pondLevel.GetValue(tool);
            if (float.IsNaN(level)) { error = Loc._.Text("pond_nohollow"); return 0; }
            Vector2Int bottom = (Vector2Int)pondBottom.GetValue(tool);
            Vector3 position = water.GetPixelToWorldMatrix().MultiplyPoint(new Vector3(bottom.x, bottom.y, 0));
            position.y = level;

            // The game doesn't look at what stands in the hollow
            HashSet<(int, int)> wet = new HashSet<(int, int)>(((List<Vector3>)pondVertices.GetValue(tool)).Select(corner => Cell(corner)));
            int lots = City.Lots().Count(lot => lot.data.grid != null && lot.data.grid.Cast<LotTile>().Any(tile => tile.exists && wet.Contains(Cell(tile.position))));
            data["position"] = Flat(position);
            data["level"] = R(level);
            data["area"] = ((List<int>)pondFlooded.GetValue(tool)).Count * CellSize * CellSize;
            data["lotsFlooded"] = lots;
            data["upkeep"] = Math.Round(PondUpkeep * Budget._.WageIndex());
            if (Quote(command)) { data["quote"] = PondPrice; return 0; }
            if (lots > 0 && !((bool?)command["allowFlood"] ?? false)) { error = "The water would reach " + lots + " lots. Set allowFlood to accept that."; return 0; }
            error = Refuse(command, PondPrice, mayBorrow);
            if (error != null) return 0;
            TerrainTool.AddPond(position);
            Budget._.Charge(PondPrice);
            return PondPrice;
        }

        static (int, int) Cell(Vector3 at) => (Mathf.FloorToInt(at.x / CellSize), Mathf.FloorToInt(at.z / CellSize));

        static FlowModifier Pond(Vector3 at) => TerrainManager._.ponds.FirstOrDefault(pond => pond != null && Mathf.Abs(pond.transform.position.x - at.x) < PondReach && Mathf.Abs(pond.transform.position.z - at.z) < PondReach);

        public static void RemovePond(Vector3 at, out string error)
        {
            FlowModifier pond = Pond(at);
            error = pond == null ? "No pond source there. See greenery.ponds in state.json." : null;
            if (error != null) return;
            TerrainManager._.ponds.Remove(pond);
            UnityEngine.Object.Destroy(pond.gameObject);
        }

        // One tree per cell of 4 m. species: a name from greenery.trees
        public static double AddTrees(JObject command, Func<JToken, string, Vector3> point, bool mayBorrow, Dictionary<string, object> data, out string error)
        {
            error = null;
            string species = (string)command["species"];
            int prototype = VPIGFloraManager._.prototypes.FindIndex(found => found.prototypeName == species);
            if (prototype < 0) { error = "No tree is called '" + species + "'. See greenery.trees in state.json."; return 0; }
            if (!(command["points"] is JArray places) || places.Count == 0 || places.Count > MaxTrees) { error = "Give points: 1 to " + MaxTrees + " places [x, z]."; return 0; }
            FenceTool fences = ToolManager._.fenceTool;
            List<Vector3> free = places.Select(place => point(place, "points")).GroupBy(Cell).Select(cell => cell.First()).Where(place => !fences.Blocked(place, 1)).ToList();
            double cost = free.Count * TreePrice;
            data["blocked"] = places.Count - free.Count;
            data["trees"] = free.Count;
            if (Quote(command)) { data["quote"] = cost; return 0; }
            if (free.Count == 0) { error = "Every place is taken."; return 0; }
            error = Refuse(command, cost, mayBorrow);
            if (error != null) return 0;
            foreach (Vector3 place in free) FloraMatrix._.SetFloraAtWorldPosition((byte)prototype, place);
            Budget._.Charge(cost);
            return cost;
        }

        // Free, as with the bulldozer
        public static void RemoveTrees(JObject command, Vector3 at, float radius, Dictionary<string, object> data, out string error)
        {
            int found = 0;
            bool quote = Quote(command);
            for (float x = -radius; x <= radius; x += CellSize)
                for (float z = -radius; z <= radius; z += CellSize)
                {
                    if (x * x + z * z > radius * radius) continue;
                    int cell = FloraMatrix.CellAt(at + new Vector3(x, 0, z), out TerrainID terrain);
                    if (terrain == null || terrain.cellPrototype[cell] == byte.MaxValue || terrain.cellMatrixIndex[cell] == -1) continue;
                    found++;
                    if (!quote) FloraMatrix._.DisableTree(terrain.cellPrototype[cell], terrain.cellMatrixIndex[cell], cell, terrain);
                }
            data["trees"] = found;
            error = found == 0 ? "No tree there." : null;
        }
    }
}
