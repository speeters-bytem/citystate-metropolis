using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

// Commands that take more than one frame
namespace ClaudeBridge
{
    abstract class Job
    {
        public string error;
        public double charged;          // What the game took from the budget
        public abstract IEnumerator Run();
    }

    // Another width or type for a road that stays where it is, as the game's own "change road type". Its junctions, lots and bus stops stay.
    // What stands in the way of a wider road is demolished, as in the game: only with demolish
    class RoadChangeJob : Job
    {
        static readonly MethodInfo validate = AccessTools.Method(typeof(RoadTool), "ValidateRoadTypeChange");

        readonly JObject command;
        readonly Dictionary<string, object> data;
        readonly SplineComputer road;
        readonly bool mayBorrow;

        public RoadChangeJob(JObject command, Dictionary<string, object> data, SplineComputer road, bool mayBorrow)
        {
            this.command = command;
            this.data = data;
            this.road = road;
            this.mayBorrow = mayBorrow;
        }

        public override IEnumerator Run()
        {
            RoadTool tool = RoadTool._;
            Bulldozer bulldozer = ToolManager._.bulldozer;
            if (validate == null) { error = "This game version has another road tool: change_road needs an update of the mod."; yield break; }
            if (tool.isBusy) { error = "The road tool is building a road: try again next frame."; yield break; }
            if (tool.enabled || bulldozer.enabled) { error = "The player has the road tool or the bulldozer open."; yield break; }
            RoadData old = road.roadData;
            int width = (int?)command["width"] ?? old.halfSize * 2, style = (int?)command["style"] ?? 0;
            if (width != 6 && width != 12 && width != 18 && width != 24) { error = "width must be 6, 12, 18 or 24."; yield break; }
            if (style < 0 || style >= Assets._.RoadMeshes(width).Length) { error = "Width " + width + " has styles 0 to " + (Assets._.RoadMeshes(width).Length - 1) + "."; yield break; }
            if (width == old.halfSize * 2 && style == old.roadMeshIndex) { error = "The road is of that type already."; yield break; }

            RoadData wanted = tool.roadDesigner.RoadMeshToRoadData((byte)style, width / 2);
            int stops = Transit.StopsOn(road);
            if (stops > 0) data["busStops"] = stops;
            if (stops > 0 && !Transit.CanWait(wanted.RoadMesh())) { error = "Buses stop on this road and the new type has no pavement: the game would delete their lines. Remove those lines first."; yield break; }

            List<UnityEngine.Object> inTheWay = InTheWay(tool, bulldozer, wanted, out Vector3? blocked);
            if (blocked != null) { error = "Another road or junction is in the way at [" + Mathf.RoundToInt(blocked.Value.x) + ", " + Mathf.RoundToInt(blocked.Value.z) + "]."; yield break; }
            List<LotUnit> lots = inTheWay.OfType<LotUnit>().ToList();
            double price = Math.Max(0, old.splineLength * (double)RoadManager._.GetRoadUpkeepRate(wanted) - RoadManager._.GetRoadUpkeep(old)) * Budget.ROAD_COST * (road.IsBridge() ? Budget.BRIDGE_COST : 1);
            double demolition = inTheWay.Sum(Bulldozer.DemolitionCost);
            data["demolishes"] = lots.Count;
            data["residents"] = lots.Sum(lot => lot.data.residents);
            data["workers"] = lots.Sum(lot => lot.data.workers);
            data["demolitionCost"] = Math.Round(demolition, 2);
            bool access = LotManager.Zonable(wanted.RoadMesh()) || !City.Lots().Any(lot => lot.data.accessAllRoadsIndex == road.allRoadsIndex);
            if (!access) data["losesAccess"] = true;
            if ((bool?)command["quote"] ?? false) { data["quote"] = Math.Round(price + demolition, 2); yield break; }

            bool demolish = (bool?)command["demolish"] ?? false;
            if (lots.Count > 0 && !demolish) { error = lots.Count + " buildings with " + data["residents"] + " residents and " + data["workers"] + " workers stand in the way. Set demolish to take them down."; yield break; }
            if (!access && !demolish) { error = "Buildings along this road would lose their access. Set demolish to go on."; yield break; }
            if (price + demolition > ((double?)command["maxCost"] ?? double.MaxValue)) { error = "It costs " + Math.Round(price + demolition) + ", more than maxCost."; yield break; }
            if (price + demolition > Math.Max(0, Budget._.balance) && !mayBorrow) { error = "It costs " + Math.Round(price + demolition) + " and the city has " + Math.Round(Budget._.balance) + ". Set allowLoan to borrow the rest."; yield break; }

            int[] lines = Transit.LinesThrough(road.allRoadsIndex);
            if (inTheWay.Count > 0)
            {
                bulldozer.selection.Clear();
                bulldozer.selection.AddRange(inTheWay);
                bulldozer.DestroySelection(); // Charges the demolition itself
                charged += demolition;
                yield return null; // As the game does: the buildings go first
                while (tool.isBusy) yield return null;
                if (road == null || road.allRoadsIndex < 0) { error = "The road is gone."; yield break; }
            }
            Budget._.Charge(price);
            charged += price;
            WithType(tool, wanted, () => tool.roadTypes.ChangeRoadType(road));
            for (int i = 0; i < 3; i++) yield return null;
            if (stops > 0) data["busStopsKept"] = Transit.StopsOn(road);
            int[] lost = lines.Where(line => !TrafficManager._.transitBusLines.Contains(line)).ToArray();
            if (lost.Length > 0) data["busLinesLost"] = lost;
            data["length"] = Math.Round(road.roadData.splineLength, 2);
        }

        List<UnityEngine.Object> InTheWay(RoadTool tool, Bulldozer bulldozer, RoadData wanted, out Vector3? blocked)
        {
            List<UnityEngine.Object> found = new List<UnityEngine.Object>();
            object[] arguments = { road, null, null };
            bool free = false;
            WithType(tool, wanted, () =>
            {
                free = (bool)validate.Invoke(tool, arguments);
                found.AddRange(bulldozer.selection);
                bulldozer.selection.Clear();
            });
            blocked = free ? (Vector3?)null : (Vector3)arguments[2];
            return found;
        }

        // The game's tool holds the type to build: give the player's own choice back at once
        static void WithType(RoadTool tool, RoadData type, Action act)
        {
            RoadData chosen = tool.currentRoadData;
            tool.roadTypes.LoadRoadType(type);
            try { act(); }
            finally { if (chosen != null) tool.roadTypes.LoadRoadType(chosen); }
        }
    }

    // A new save next to the others, through the game's own save window. It never writes over one: the game puts the time in the folder's name
    class SaveJob : Job
    {
        public class Saved { public string name; public int month, day; }

        public static Saved last;       // Of this loaded city

        const float StartWait = 10, PictureWait = 30;
        static readonly MethodInfo startNewSave = AccessTools.Method(typeof(DataUI), "StartNewSave");
        static readonly FieldInfo processing = AccessTools.Field(typeof(DataUI), "saveUiProcessing");

        readonly JObject command;
        readonly Dictionary<string, object> data;

        public SaveJob(JObject command, Dictionary<string, object> data)
        {
            this.command = command;
            this.data = data;
        }

        public override IEnumerator Run()
        {
            DataUI window = DataUI._;
            DataManager manager = DataManager._;
            if (startNewSave == null || processing == null) { error = "This game version saves in another way: save_city needs an update of the mod."; yield break; }
            // As the game's own field: letters, digits and single spaces
            string asked = (string)command["name"] ?? "Claude month " + World._.totalMonths + " day " + World._.day;
            string name = string.Join(" ", new string(asked.Where(c => char.IsLetterOrDigit(c) || c == ' ').ToArray()).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
            if (name.Length > 40) name = name.Substring(0, 40).Trim();
            if (name == "" || name.Equals("autosave", StringComparison.OrdinalIgnoreCase)) { error = "name needs letters or digits, and can't be autosave."; yield break; }
            if (!window.cityApproved || manager.operationActive || (bool)processing.GetValue(window)) { error = "The game can't save now."; yield break; }

            bool? success = null;
            Action<bool> completed = result => success = result;
            manager.SaveCompleted += completed;
            try
            {
                int month = World._.totalMonths, day = World._.day;
                float started = Time.realtimeSinceStartup;
                startNewSave.Invoke(window, new object[] { name });
                // The bridge itself stands still while the game saves: this only waits when nothing happens
                while (success == null)
                {
                    if (!manager.operationActive && Time.realtimeSinceStartup - started > StartWait) { error = "The game did not start the save."; yield break; }
                    yield return null;
                }
                data["seconds"] = Math.Round(Time.realtimeSinceStartup - started, 1);
                if (success == false) { error = "The save failed: " + manager.operationMessage; yield break; }
                data["name"] = name;
                data["folder"] = Path.GetFileName(manager.completedSaveFolder);
                data["warnings"] = manager.saveWarnings;
                if (manager.saveWarnings > 0) data["warningDetails"] = manager.saveWarningDetails;
                last = new Saved { name = name, month = month, day = day };
                float saved = Time.realtimeSinceStartup;
                while ((bool)processing.GetValue(window) && Time.realtimeSinceStartup - saved < PictureWait) yield return null; // The picture for the list
            }
            finally { manager.SaveCompleted -= completed; }
        }
    }
}
