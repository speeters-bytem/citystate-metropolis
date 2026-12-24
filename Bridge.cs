using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

// File bridge between the running city and an outside program. In <SettingsFolder>/bridge:
//   state.json     written each game day and after every batch: stats, junctions, roads
//   lots.json      written each game month and after every batch
//   commands.json  written by the client, picked up and deleted here
//   results.json   one entry per command of the last batch
// The protocol is described in README.md.
namespace ClaudeBridge
{
    public class BridgeMod : SGCodeMod
    {
        public const string Version = "0.23"; // As in mod.json. Scripts ask for it before they use what an older mod would misread

        [Serializable]
        public class Settings { public bool acceptCommands = true; public bool fairPlay = true; public bool lightMode = false; public bool chargeBudget = true; public bool pauseWhenBroke = true; public bool showPosition = true; public bool showDate = true; public bool followWork = true; public bool showCaptions = true; public bool warnUtilities = true; public bool warnTraffic = true; public bool calmLoad = true; public bool guide = true; public bool talk = false; public bool readAloud = false; }

        public Settings settings;
        public bool Charges => settings.chargeBudget || settings.fairPlay;
        BridgeRunner runner;
        SGModKey guideKey, talkKey;

        public override void OnLoad()
        {
            settings = SGModSettings.Load<Settings>(this);
            try { guideKey = SGModAPI.RegisterKey(this, "guide", "Claude Bridge: ask the guide", KeyCode.G); talkKey = SGModAPI.RegisterKey(this, "talk", "Claude Bridge: hold to talk", KeyCode.V); }
            catch (Exception exception) { LogError("The guide window is off, the rest works: " + exception); }
            try { Guide.LetWheelThrough(Harmony); }
            catch (Exception exception) { LogError("No zooming with the mouse over the guide window, the rest works: " + exception); }
            try { Harmony.PatchAll(typeof(BridgeMod).Assembly); ZoningJob.patched = true; }
            catch (Exception exception) { LogError("Zoning is off, the rest works: " + exception); }
            SGModAPI.DayPassed += () => { if (runner != null) runner.RequestExport(false); };
            SGModAPI.DayPassed += () => { if (runner != null) City.Try("fair play", () => { FairPlay.Day(); return true; }); };
            SGModAPI.LotBuilt += lot => { if (runner != null && runner.city != null) City.Try("diary", () => { Diary.Built(lot); return true; }); };
            SGModAPI.LotRemoved += lot => { if (runner != null && runner.city != null) City.Try("diary", () => { Diary.Removed(lot); return true; }); };
            SGModAPI.MonthStarted += () =>
            {
                if (runner == null) return;
                City.Try("fair play", () => { FairPlay.Settle(settings.fairPlay, World._.totalMonths - 1); return true; }); // First: the rest looks at the money
                City.Try("diary", () => { Diary.MonthStarted(World._.totalMonths, this); return true; });
                if (settings.pauseWhenBroke) Money.Guard(World._.totalMonths, 3);
                City.Try("utility warning", () => { Utilities.MonthStarted(World._.totalMonths); if (settings.warnUtilities) Utilities.Announce(); return true; });
                City.Try("traffic history", () => { Traffic.History.Record(World._.totalMonths - 1, this); return true; });
                City.Try("city history", () => { CityHistory.Record(World._.totalMonths - 1, this); return true; });
                City.Try("choices", () => { Choices.MonthStarted(World._.totalMonths, this); return true; });
                City.Try("traffic warning", () => { Traffic.Announce(settings.warnTraffic); return true; });
                runner.RequestExport(true);
            };
            SGModAPI.PassCompleted += Standstill.Passed;
            SGModAPI.PassCompleted += () => { if (runner != null) City.Try("fair play", () => { FairPlay.Counted(); return true; }); };
            SGModAPI.TrafficUpdated += () => { if (runner == null) return; runner.SampleFlow(); City.Try("traffic figures", () => { Traffic.Sample(); return true; }); };
        }

        public override void OnSceneReady()
        {
            runner = new GameObject("Claude Bridge").AddComponent<BridgeRunner>();
            runner.gameObject.AddComponent<ScreenText>().settings = settings;
            runner.Init(this, Path.Combine(SettingsFolder, "bridge"));
            if (guideKey != null && talkKey != null) runner.gameObject.AddComponent<Guide>().Init(this, runner, guideKey, talkKey);
        }

        public override void OnCityReady(bool loadedFromSave)
        {
            Loading.parked = 0;
            Standstill.Passed();
            if (loadedFromSave && settings.calmLoad) City.Try("calm loading", () => { Loading.KeepShoppersInside(); return true; });
            if (loadedFromSave && settings.calmLoad) City.Try("spread departures", () => { Log("Spread the departures of " + Loading.SpreadDepartures() + " parked commuters."); return true; });
            if (Loading.parked > 0) Log("Kept " + Loading.parked + " shoppers in the shops: loading had put their cars on the road.");
            runner.CityReady();
            Log("Bridge folder: " + runner.folder);
        }

        public override void OnSceneUnloading()
        {
            if (runner != null) runner.CityGone();
            runner = null;
        }

        public override void OnSettingsUI(SGModSettingsUI ui)
        {
            ui.AddHeader("Claude Bridge");
            ui.AddToggle("Accept commands", settings.acceptCommands, on => { settings.acceptCommands = on; SGModSettings.Save(this, settings); });
            ui.AddToggle("Guide: ask the AI for advice in the game", settings.guide, on => { settings.guide = on; SGModSettings.Save(this, settings); });
            ui.AddToggle("Light mode: for an AI with a small allowance", settings.lightMode, on => { settings.lightMode = on; SGModSettings.Save(this, settings); });
            ui.AddToggle("Fair play: no payday trick, no job swaps, always pay", settings.fairPlay, on => { settings.fairPlay = on; SGModSettings.Save(this, settings); });
            ui.AddToggle("Charge the city budget (always with fair play)", settings.chargeBudget, on => { settings.chargeBudget = on; SGModSettings.Save(this, settings); });
            ui.AddToggle("Pause when the money runs out", settings.pauseWhenBroke, on => { settings.pauseWhenBroke = on; SGModSettings.Save(this, settings); });
            ui.AddToggle("Warn before power, water or waste runs out", settings.warnUtilities, on => { settings.warnUtilities = on; SGModSettings.Save(this, settings); });
            ui.AddToggle("Warn before a road jams", settings.warnTraffic, on => { settings.warnTraffic = on; SGModSettings.Save(this, settings); });
            ui.AddToggle("Help prevent the jam after loading a city", settings.calmLoad, on => { settings.calmLoad = on; SGModSettings.Save(this, settings); });
            ui.AddToggle("Show the month and day", settings.showDate, on => { settings.showDate = on; SGModSettings.Save(this, settings); });
            ui.AddToggle("Show coordinates and direction", settings.showPosition, on => { settings.showPosition = on; SGModSettings.Save(this, settings); });
            ui.AddToggle("Move the camera to the work", settings.followWork, on => { settings.followWork = on; SGModSettings.Save(this, settings); });
            ui.AddToggle("Show what is being built and why", settings.showCaptions, on => { settings.showCaptions = on; SGModSettings.Save(this, settings); });
            ui.AddHeader("Voice");
            ui.AddText("Works on your PC, without the internet. It needs a helper that you start yourself: voice.ps1, with the scripts on the GitHub page. Windows understands English by itself; other languages need a free extra. docs/VOICE.md there tells how.");
            ui.AddToggle("Hold a button or key to ask by voice", settings.talk, on => { settings.talk = on; SGModSettings.Save(this, settings); });
            ui.AddToggle("Read new answers aloud", settings.readAloud, on => { settings.readAloud = on; SGModSettings.Save(this, settings); });
        }
    }

    public class BridgeRunner : MonoBehaviour
    {
        const float PollSeconds = 0.5f;
        const int FramesBetweenEdits = 3;   // Each edit commits (rebuilds traffic around it): leave the game some air
        const int BusyRetries = 1200;       // Frames to wait for the player's own road tool
        const int ProgressEvery = 25;       // Commands between two progress writes of results.json
        const int MaxProbeSamples = 10000;
        const int NodesPerRoad = 20;        // TrafficManager.GetAllNodesIndex(road, node) = road * 20 + node

        public string folder;
        BridgeMod mod;
        bool ready;
        public string city;                 // New for every loaded city: commands planned for another one are refused
        float nextPoll;

        bool exportWanted, exportLots;
        bool flowWanted, flowReady;
        int exportWait;
        float[] flowMin = new float[0], flowMean = new float[0];

        static readonly HashSet<string> silent = new HashSet<string> { "look_at", "say", "probe", "export", "inspect_junction", "inspect_lot", "set_speed", "rethink_trips", "swap_jobs" };

        string batchId;                     // null: no batch running
        JArray commands;
        bool stopOnError;
        int next, wait, retries, failed;
        double spent;
        List<object> results;
        Job job;                            // The command that takes more than one frame
        IEnumerator jobSteps;
        Dictionary<string, object> jobData;

        public void Init(BridgeMod mod, string folder)
        {
            this.mod = mod;
            this.folder = folder;
            Directory.CreateDirectory(folder);
        }

        public void CityReady()
        {
            city = Guid.NewGuid().ToString("N");
            ready = true;
            Utilities.Reset();
            Overview.Reset();
            Traffic.Reset();
            Transit.Forget(); SaveJob.last = null;
            City.Try("traffic history", () => { Traffic.History.Load(folder, DataUI._.CityName(), World._.totalMonths); return true; });
            City.Try("city history", () => { CityHistory.Load(folder, DataUI._.CityName(), World._.totalMonths); return true; });
            City.Try("fair play", () => { FairPlay.Reset(); return true; });
            City.Try("diary", () => { Diary.Load(folder, DataUI._.CityName(), World._.totalMonths); return true; });
            City.Try("choices", () => { Choices.Load(folder, DataUI._.CityName(), World._.totalMonths); return true; });
            RequestExport(true);
        }

        public void CityGone()
        {
            City.Try("diary", () => { Diary.Save(mod); return true; });
            EndJob();
            if (batchId != null) FinishBatch("aborted", "The city was closed.");
            ready = false;
        }

        public void RequestExport(bool lots)
        {
            exportWanted = true;
            exportLots |= lots;
        }

        void Update()
        {
            if (!ready) return;
            try
            {
                // Saving and loading read the same roads: wait
                if (DataManager.isSaving || DataManager._.operationActive) return;
                if (batchId != null) RunBatch();
                else if (mod.settings.acceptCommands && Time.unscaledTime >= nextPoll)
                {
                    nextPoll = Time.unscaledTime + PollSeconds;
                    PickUpCommands();
                }
                if (exportWanted) TryExport();
            }
            catch (Exception exception)
            {
                mod.LogError(exception.ToString());
                EndJob();
                if (batchId != null) FinishBatch("aborted", exception.Message);
            }
        }

        // ---------------------------------------------------------------- Commands

        void PickUpCommands()
        {
            string path = Path.Combine(folder, "commands.json");
            if (!File.Exists(path)) return;
            string text;
            try { text = File.ReadAllText(path); File.Delete(path); }
            catch (IOException) { return; } // Still being written: next poll

            next = wait = retries = failed = 0;
            spent = 0;
            results = new List<object>();
            commands = new JArray();
            batchId = "unknown";
            try
            {
                JObject batch = JObject.Parse(text);
                batchId = (string)batch["batch"] ?? "unknown";
                stopOnError = (bool?)batch["stopOnError"] ?? false;
                commands = batch["commands"] as JArray ?? new JArray();
                if ((string)batch["city"] != city)
                {
                    FinishBatch("rejected", "These commands were planned for another loaded city. Read state.json again.");
                    return;
                }
            }
            catch (Exception exception) when (exception is JsonException || exception is FormatException || exception is ArgumentException || exception is InvalidCastException)
            {
                FinishBatch("rejected", "commands.json could not be read: " + exception.Message);
                return;
            }
            mod.Log("Batch " + batchId + ": " + commands.Count + " commands.");
        }

        void RunBatch()
        {
            if (wait > 0) { wait--; return; }
            if (next >= commands.Count) { FinishBatch("done", null); return; }

            string error = null;
            Dictionary<string, object> data = jobData ?? new Dictionary<string, object>();
            JObject command = commands[next] as JObject;
            try
            {
                if (command == null) error = "A command must be an object.";
                else if (job == null) Execute(command, data, out error);
                if (job != null)
                {
                    jobData = data;
                    if (error == null && jobSteps.MoveNext()) return; // More next frame
                    error = job.error;
                    if (error == null && (job.charged != 0 || job is ZoningJob)) ChargeJob(job.charged, data);
                }
            }
            catch (Exception exception)
            {
                Exception cause = exception is System.Reflection.TargetInvocationException && exception.InnerException != null ? exception.InnerException : exception;
                error = cause.GetType().Name + ": " + cause.Message;
                if (job != null) mod.LogError(cause.ToString());
            }
            EndJob();

            if (error != null && error.StartsWith("The road tool is building", StringComparison.Ordinal) && retries++ < BusyRetries) return;
            retries = 0;

            data["index"] = next;
            if (command != null && command["id"] != null) data["id"] = (string)command["id"];
            data["ok"] = error == null;
            if (error != null) { data["error"] = error; failed++; }
            else if (command != null) City.Try("diary", () => { Diary.Did(command, data); return true; });
            results.Add(data);
            next++;
            wait = FramesBetweenEdits;

            if (error != null && stopOnError) FinishBatch("stopped", "Stopped at the first refused command.");
            else if (next % ProgressEvery == 0 && next < commands.Count) WriteResults("running", null);
        }

        // What a step of a plan would cost, for the planner in the guide window. Nothing is built, also with "Accept commands" off
        public bool Idle => ready && batchId == null && job == null && !DataManager.isSaving;

        public Dictionary<string, object> Price(JObject command, out string error)
        {
            Dictionary<string, object> data = new Dictionary<string, object>();
            JObject asked = (JObject)command.DeepClone();
            asked["quote"] = true;
            asked["allowLoan"] = true;          // The price, also of what the city can't pay now
            asked.Remove("maxCost");
            error = null;
            if (!quotable.Contains((string)asked["type"])) { error = "This step has no price"; return data; }
            try
            {
                Execute(asked, data, out error);
                for (int steps = 0; error == null && job != null && steps < 100 && jobSteps.MoveNext();) steps++;
                if (error == null && job != null) error = job.error;
            }
            catch (Exception exception) { error = (exception.InnerException ?? exception).Message; }
            finally { EndJob(); }
            return data;
        }

        void FinishBatch(string status, string message)
        {
            WriteResults(status, message);
            mod.Log("Batch " + batchId + " " + status + ": " + (results.Count - failed) + " ok, " + failed + " refused. " + message);
            if (ready && status != "rejected") Announce();
            batchId = null;
            RequestExport(true);
        }

        // On the player's screen: only what was meant to change the city. Price checks and questions stay silent
        void Announce()
        {
            int done = 0, impossible = 0;
            for (int i = 0; i < results.Count && i < commands.Count; i++)
            {
                JObject command = commands[i] as JObject;
                if (command == null || ((bool?)command["quote"] ?? false) || silent.Contains((string)command["type"])) continue;
                if ((bool)((Dictionary<string, object>)results[i])["ok"]) done++; else impossible++;
            }
            if (done + impossible == 0) return;
            SGModAPI.Notify("Claude: " + done + " done" + (impossible > 0 ? ", " + impossible + " not possible here" : ""), 3);
        }

        static string[] Warnings() => City.Try("standstill", Standstill.Warnings, new string[0]).Concat(City.Try("warnings", Utilities.Warnings, new string[0])).Concat(City.Try("traffic warnings", Traffic.Warnings, new string[0])).ToArray();

        void WriteResults(string status, string message)
        {
            Dictionary<string, object> file = new Dictionary<string, object>
            {
                ["batch"] = batchId, ["status"] = status, ["message"] = message, ["city"] = city,
                ["total"] = commands == null ? 0 : commands.Count, ["refused"] = failed, ["charged"] = Math.Round(spent, 2),
                ["warnings"] = ready && status != "running" ? Warnings() : new string[0],
                ["results"] = results.ToArray()
            };
            BridgeFiles.Write(Path.Combine(folder, "results.json"), file, mod);
        }

        // Commands that answer a "quote" without doing anything, and those that never change the city. The others must refuse a quote, not carry it out
        static readonly HashSet<string> quotable = new HashSet<string>
        {
            "add_road", "change_road", "remove_road", "zone", "zone_row", "add_park", "remove_park", "add_plaza", "remove_plaza", "add_pond", "add_trees", "remove_trees", "remove_lot", "edit_lot",
            "set_tax", "set_land_tax", "set_tickets", "set_school", "set_roundabout", "expand_service", "set_funding", "add_bus_line",
            "inspect_lot", "inspect_junction", "inspect_tip", "probe", "export", "say", "look_at"
        };

        void Execute(JObject command, Dictionary<string, object> data, out string error)
        {
            if (((bool?)command["quote"] ?? false) && !quotable.Contains((string)command["type"])) { error = (string)command["type"] + " can't be quoted. Nothing was done."; return; }
            if (mod.settings.fairPlay && FairPlay.refused.Contains((string)command["type"])) { error = "Fair play is on, and the game has no button for " + (string)command["type"] + ". Nothing was done. The player can turn it off in the mod's options."; return; }
            switch ((string)command["type"])
            {
                case "add_road": AddRoad(command, data, out error); break;
                case "change_road": ChangeRoad(command, data, out error); break;
                case "save_city": error = null; Begin(new SaveJob(command, data)); break;
                case "remove_road": RemoveRoad(command, data, out error); break;
                case "move_junction": MoveJunction(command, out error); break;
                case "set_road_curve": SetCurve(command, out error); break;
                case "zone": StartZoning(command, data, false, out error); break;
                case "add_park": StartZoning(command, data, false, out error); break;
                case "remove_park": GameCharged(Greenery.RemovePark(command, Point(command["at"], "at", 0), data, out error), data); break;
                case "add_plaza": GameCharged(Greenery.AddPlaza(command, (token, name) => Point(token, name, 0), MayBorrow(command), data, out error), data); break;
                case "remove_plaza": GameCharged(Greenery.RemovePlaza(command, Point(command["at"], "at", 0), data, out error), data); break;
                case "add_pond": GameCharged(Greenery.AddPond(command, Point(command["at"], "at", 0), MayBorrow(command), data, out error), data); break;
                case "remove_pond": Greenery.RemovePond(Point(command["at"], "at", 0), out error); break;
                case "add_trees": GameCharged(Greenery.AddTrees(command, (token, name) => Point(token, name, 0), MayBorrow(command), data, out error), data); break;
                case "remove_trees": Greenery.RemoveTrees(command, Point(command["at"], "at", 0), Mathf.Clamp((float?)command["radius"] ?? 2, 0, 100), data, out error); break;
                case "zone_row": StartZoning(command, data, true, out error); break;
                case "remove_lot": RemoveLot(command, data, out error); break;
                case "set_tax": SetTax(command, data, out error); break;
                case "edit_lot": error = null; Begin(new EditLotJob(command, data, LotAt(command))); break;
                case "inspect_lot": EditLotJob.Inspect(LotAt(command), data, out error); break;
                case "set_land_tax": SetLandTax(command, data, out error); break;
                case "set_tickets": Transit.SetTickets(command, data, out error); break;
                case "set_school": Services.SetSchool(LotAt(command), command, data, out error); break;
                case "set_roundabout": error = null; Begin(new RoundaboutJob(command, data, Anchor(command["at"], "at"), !mod.Charges || ((bool?)command["allowLoan"] ?? false))); break;
                case "set_speed": Money.SetSpeed(command, data, out error); break;
                case "move_fund": Money.MoveFund(command, data, out error); break;
                case "repay_loan": Money.Repay(command, data, out error); break;
                case "expand_service": Services.Expand(LotAt(command), command, Budget._.balance, !mod.Charges || ((bool?)command["allowLoan"] ?? false), data, out error); if (error == null && data.ContainsKey("built")) { spent += (double)data["price"]; data["cost"] = data["price"]; } break;
                case "set_funding": Services.SetFunding(LotAt(command), command, data, out error); break;
                case "add_bus_line": AddBusLine(command, data, out error); break;
                case "swap_jobs": Swap.Run(command, data, out error); break;
                case "rethink_trips": Transit.RethinkTrips(command, data, out error); break;
                case "remove_bus_line": Transit.RemoveLine(command, out error); break;
                case "add_props": AddProps(command, data, out error); break;
                case "remove_props": Props.Remove(Point(command["at"], "at", 0), Math.Min((float?)command["radius"] ?? 2, 100), data, out error); break;
                case "set_signals": Junctions.SetSignals(command, Anchor(command["at"], "at"), data, out error); break;
                case "set_lanes": Junctions.SetLanes(command, Anchor(command["at"], "at"), data, out error); break;
                case "inspect_junction": Junctions.Inspect(Anchor(command["at"], "at"), data, out error); break;
                case "inspect_tip": InspectTip(command, data, out error); break;
                case "say": Say(command, data, out error); break;
                case "look_at": LookAt(command, data, out error); break;
                case "probe": Probe(command, data, out error); break;
                case "export": error = null; break; // Every batch ends with an export
                default: error = "Unknown command type: " + (string)command["type"]; break;
            }
        }

        // The details behind a tip of the guide window, as the player sees them
        void InspectTip(JObject command, Dictionary<string, object> data, out string error)
        {
            error = null;
            string tip = (string)command["tip"];
            List<Detail> details = Overview.Details(tip);
            if (details.Count == 0) error = "No tip '" + tip + "'. See the ids under tips in state.json.";
            else data["details"] = details;
        }

        void AddRoad(JObject command, Dictionary<string, object> data, out string error)
        {
            Vector3 start = Anchor(command["start"], "start"), end = Anchor(command["end"], "end");
            Vector3 startHandle, endHandle;
            bool hasStart = Has(command["startHandle"]), hasEnd = Has(command["endHandle"]);
            if (hasStart != hasEnd) { error = "Give both startHandle and endHandle, or neither for a straight road."; return; }
            if (hasStart)
            {
                startHandle = Point(command["startHandle"], "startHandle", Mathf.Lerp(start.y, end.y, 1f / 3));
                endHandle = Point(command["endHandle"], "endHandle", Mathf.Lerp(start.y, end.y, 2f / 3));
            }
            else SGModEdit.StraightHandles(start, end, out startHandle, out endHandle);

            int width = (int?)command["width"] ?? 12;
            int style = (int?)command["style"] ?? 0;
            if (width != 6 && width != 12 && width != 18 && width != 24) { error = "width must be 6, 12, 18 or 24."; return; }
            if (style < 0 || style >= Assets._.RoadMeshes(width).Length) { error = "Width " + width + " has styles 0 to " + (Assets._.RoadMeshes(width).Length - 1) + "."; return; }

            error = Unaffordable(command, start, startHandle, endHandle, end, UpkeepRate(width, style));
            if (error != null) return;
            if ((bool?)command["quote"] ?? false)
            {
                float length = Utils.CalculateBezierLength2DGeminiSample(start, startHandle, endHandle, end, 32);
                data["length"] = R(length);
                bool bridge = NeedsBridge(start, startHandle, endHandle, end, out float _, out float water);
                data["bridge"] = bridge;
                data["overWater"] = R(water);
                data["quote"] = R((float)(length * UpkeepRate(width, style) * Budget.ROAD_COST * (bridge ? Budget.BRIDGE_COST : 1)));
                return;
            }
            if (command["maxCost"] != null)
            {
                bool high = NeedsBridge(start, startHandle, endHandle, end, out float way, out float _);
                double price = way * UpkeepRate(width, style) * Budget.ROAD_COST * (high ? Budget.BRIDGE_COST : 1);
                if (price > (double)command["maxCost"]) { error = "It costs " + Math.Round(price) + ", more than maxCost."; return; }
            }
            if (!SGModEdit.TryAddRoad(start, startHandle, endHandle, end, width, (byte)style, out SGModEdit.Road added, out error)) return;
            Vector3 middle = SGModEdit.PointOn(added, 0.5f);
            SGModEdit.Commit();
            data["mid"] = V(middle);

            // The length exists after the commit, and the commit may have given the road another slot
            if (!SGModEdit.TryGetRoad(SGModEdit.RoadAt(middle), out SGModEdit.Road road)) return;
            data["length"] = R(road.length);
            data["bridge"] = road.bridge;
            data["tunnel"] = road.tunnel;
            double cost = road.length * (double)RoadManager._.GetRoadUpkeepRate(road.spline.roadData) * Budget.ROAD_COST;
            if (road.bridge) cost *= Budget.BRIDGE_COST;
            Charge(cost, data);
            RestoreStops(command, data);
        }

        // Bus stops of a road that was removed come back when a road lies there again
        void RestoreStops(JObject command, Dictionary<string, object> data)
        {
            if (!Transit.Waiting) return;
            bool mayBorrow = !mod.Charges || ((bool?)command["allowLoan"] ?? false);
            double cost = City.Try("bus stops", () => Transit.Restore(Budget._.balance, mayBorrow, data));
            if (cost <= 0) return;
            data["busStopCost"] = Math.Round(cost, 2);
            double road = (double)data["cost"];
            Charge(cost, data);
            data["cost"] = Math.Round(road + cost, 2);
        }

        public static double UpkeepRate(int width, int style)
        {
            return RoadManager._.GetRoadUpkeepRate(RoadTool._.roadDesigner.RoadMeshToRoadData((byte)style, width / 2));
        }

        // The game borrows by itself when the balance runs out: refuse before that, from an estimate of the price.
        // A road that hangs over the ground is priced as the bridge the game will make of it
        string Unaffordable(JObject command, Vector3 a, Vector3 b, Vector3 c, Vector3 d, double rate)
        {
            if (!mod.Charges || ((bool?)command["allowLoan"] ?? false)) return null;
            bool bridge = NeedsBridge(a, b, c, d, out float length, out float _);
            double cost = length * rate * Budget.ROAD_COST * (bridge ? Budget.BRIDGE_COST : 1);
            if (cost <= Budget._.balance) return null;
            return "It costs about " + Math.Round(cost) + " and the city has " + Math.Round(Budget._.balance) + ". Set allowLoan to borrow the rest.";
        }

        // High above the ground or over water. Lengths in metres
        public static bool NeedsBridge(Vector3 a, Vector3 b, Vector3 c, Vector3 d, out float length, out float overWater)
        {
            length = overWater = 0;
            bool high = false;
            Vector3 last = a;
            int steps = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(a, d) / 8), 32, 400);
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps, u = 1 - t;
                Vector3 point = u * u * u * a + 3 * u * u * t * b + 3 * u * t * t * c + t * t * t * d;
                float step = Vector3.Distance(last, point), ground = SGModEdit.GroundHeight(point);
                length += step;
                high |= point.y - ground > 4;
                if (point.y > ground - 2 && Water.At(point)) overWater += step; // Deeper is a tunnel
                last = point;
            }
            return high || overWater > 0;
        }

        void RemoveRoad(JObject command, Dictionary<string, object> data, out string error)
        {
            if (!FindRoad(command, out SGModEdit.Road road, out error)) return;
            double cost = Bulldozer.DemolitionCost(road.spline);
            int stops = Transit.StopsOn(road.spline);
            if (stops > 0) data["busStops"] = stops;
            if ((bool?)command["quote"] ?? false) { data["quote"] = Math.Round(cost, 2); return; }
            error = TooExpensive(command, cost);
            if (error != null) return;
            if (stops > 0 && ((bool?)command["keepStops"] ?? true)) Transit.Remember(road.spline);
            if (SGModEdit.TryRemoveRoad(road.index, out SGModEdit.Road _, out error)) Charge(cost, data);
        }

        void MoveJunction(JObject command, out string error)
        {
            int junction = SGModEdit.JunctionAt(Anchor(command["at"], "at"), 3);
            if (junction < 0) { error = "No junction there."; return; }
            if (!SGModEdit.TryMoveJunction(junction, Point(command["to"], "to", null), out error)) return;
            SGModEdit.Commit();
        }

        void SetCurve(JObject command, out string error)
        {
            if (!FindRoad(command, out SGModEdit.Road road, out error)) return;
            Vector3 startHandle = Point(command["startHandle"], "startHandle", road.startHandle.y);
            Vector3 endHandle = Point(command["endHandle"], "endHandle", road.endHandle.y);
            if (!SGModEdit.TrySetRoadCurve(road.index, startHandle, endHandle, out error)) return;
            SGModEdit.Commit();
        }

        bool MayBorrow(JObject command) => !mod.Charges || ((bool?)command["allowLoan"] ?? false);

        void StartZoning(JObject command, Dictionary<string, object> data, bool row, out string error)
        {
            error = null;
            Begin(new ZoningJob(command, data, Point(command["at"], "at", null), row));
        }

        void Begin(Job started)
        {
            job = started;
            jobSteps = job.Run();
        }

        void ChangeRoad(JObject command, Dictionary<string, object> data, out string error)
        {
            if (!FindRoad(command, out SGModEdit.Road road, out error)) return;
            Begin(new RoadChangeJob(command, data, road.spline, !mod.Charges || ((bool?)command["allowLoan"] ?? false)));
        }

        // Null when the price is fine. The price of a demolition can be below zero: the game gives part of a road or service back
        string TooExpensive(JObject command, double cost)
        {
            if (cost > ((double?)command["maxCost"] ?? double.MaxValue)) return "It costs " + Math.Round(cost) + ", more than maxCost.";
            if (cost <= Math.Max(0, Budget._.balance) || !mod.Charges || ((bool?)command["allowLoan"] ?? false)) return null;
            return "It costs " + Math.Round(cost) + " and the city has " + Math.Round(Budget._.balance) + ". Set allowLoan to borrow the rest.";
        }

        void EndJob()
        {
            (jobSteps as IDisposable)?.Dispose(); // Runs its clean-up when it was cut short
            job = null;
            jobSteps = null;
            jobData = null;
        }

        // The game has charged it itself: give it back when the player doesn't want charges
        void GameCharged(double cost, Dictionary<string, object> data)
        {
            if (cost != 0) ChargeJob(cost, data);
        }

        void ChargeJob(double cost, Dictionary<string, object> data)
        {
            data["cost"] = Math.Round(cost, 2);
            if (mod.Charges) spent += cost;
            else Budget._.Charge(-cost);
        }

        // Switched off in the options, it does nothing and says so: a batch must not fail on it
        void LookAt(JObject command, Dictionary<string, object> data, out string error)
        {
            Vector3 at = Point(command["at"], "at", null);
            float distance = Mathf.Clamp((float?)command["distance"] ?? 300, 60, 2000);
            error = null;
            data["moved"] = mod.settings.followWork;
            if (mod.settings.followWork) Metropolis_Camera._.MoveCameraTo(at, false, distance);
            if (Has(command["text"])) Say(command, data, out error);
        }

        // A caption for whoever watches: what is being built, and why
        void Say(JObject command, Dictionary<string, object> data, out string error)
        {
            string text = ((string)command["text"] ?? "").Trim();
            error = text.Length == 0 ? "text is empty." : text.Length > ScreenText.MaxLength ? "text has " + text.Length + " characters, more than " + ScreenText.MaxLength + "." : null;
            if (error != null) return;
            data["shown"] = mod.settings.showCaptions;
            GetComponent<ScreenText>().Show(text, Mathf.Clamp((float?)command["seconds"] ?? 0, 0, 60));
        }

        void RemoveLot(JObject command, Dictionary<string, object> data, out string error)
        {
            LotUnit nearest = LotAt(command);
            if (nearest == null) { error = "No lot has its center within 5 m of that point."; return; }
            double cost = Bulldozer.DemolitionCost(nearest);
            data["residents"] = nearest.data.residents;
            data["workers"] = nearest.data.workers;
            if ((bool?)command["quote"] ?? false) { data["quote"] = Math.Round(cost, 2); error = null; return; }
            error = TooExpensive(command, cost);
            if (error != null) return;
            if (SGModEdit.TryRemoveLot(nearest, out error)) Charge(cost, data);
        }

        public LotUnit LotAt(JObject command)
        {
            Vector3 at = Point(command["at"], "at", 0);
            LotUnit nearest = null;
            float best = 5;
            for (int i = 0; i < Math.Min(LotManager.lots.Length, LotManager._.nextAvailableIndex); i++)
            {
                LotUnit lot = LotManager.lots[i];
                if (lot == null || lot.data == null) continue;
                float distance = Vector2.Distance(new Vector2(lot.data.center.x, lot.data.center.z), new Vector2(at.x, at.z));
                if (distance >= best) continue;
                best = distance;
                nearest = lot;
            }
            return nearest;
        }

        void AddProps(JObject command, Dictionary<string, object> data, out string error)
        {
            JArray points = command["points"] as JArray ?? new JArray(command["at"]);
            bool mayBorrow = !mod.Charges || ((bool?)command["allowLoan"] ?? false);
            int placed = Props.Add(command, points.Select(point => Point(point, "points", null)).ToList(), Budget._.balance, mayBorrow, data, out error);
            if (placed > 0) Charge(Props.Cost(placed), data);
        }

        void AddBusLine(JObject command, Dictionary<string, object> data, out string error)
        {
            JArray stops = command["stops"] as JArray;
            if (stops == null) { error = "stops must be a list of points [x, z]."; return; }
            bool mayBorrow = !mod.Charges || ((bool?)command["allowLoan"] ?? false);
            double cost = Transit.AddLine(command, stops.Select(stop => Point(stop, "stops", null)).ToList(), Budget._.balance, mayBorrow, data, out error);
            if (cost > 0) Charge(cost, data);
        }

        // As the budget panel: a rate in percent for one group of residents or businesses
        void SetTax(JObject command, Dictionary<string, object> data, out string error)
        {
            string name = (string)command["estate"];
            Estate estate = World._.estateManager.estates.FirstOrDefault(candidate => candidate.estate.ToString() == name);
            if (estate == null) { error = "No group '" + name + "'. See estates in state.json."; return; }
            float? rate = (float?)command["rate"];
            if (!(rate >= 0 && rate <= Budget.TaxRateLeavingNoIncome)) { error = "rate must be 0 to " + Budget.TaxRateLeavingNoIncome + "."; return; }
            data["was"] = R(estate.taxRate);
            City.Try("tax forecast", () => { Taxes.Forecast(estate, rate.Value, data); return true; });
            error = null;
            if ((bool?)command["quote"] ?? false) { data["quotedRate"] = R(rate.Value); return; }
            estate.taxRate = rate.Value;
            data["rate"] = R(estate.taxRate);
            News._.CountTaxChange();
        }

        // As the budget panel: what every occupied lot pays a month for each of its cells
        void SetLandTax(JObject command, Dictionary<string, object> data, out string error)
        {
            float? rate = (float?)command["rate"];
            if (!(rate >= 0 && rate <= 1)) { error = "rate must be 0 to 1. The game's own is " + Budget.LandTaxDefault + "."; return; }
            float wanted = Mathf.Round(rate.Value * 10) / 10; // The steps of the game's buttons
            data["was"] = R(Budget._.landTax);
            City.Try("land tax forecast", () => { Taxes.ForecastLand(wanted, data); return true; });
            error = null;
            if ((bool?)command["quote"] ?? false) { data["quotedRate"] = R(wanted); return; }
            Budget._.landTax = wanted;
            data["rate"] = R(wanted);
        }

        // Terrain heights, and on request water depths, on a grid: rows of increasing z, each of increasing x
        void Probe(JObject command, Dictionary<string, object> data, out string error)
        {
            Vector3 min = Point(command["min"], "min", 0), max = Point(command["max"], "max", 0);
            float step = (float?)command["step"] ?? 50;
            if (!(step > 0) || max.x < min.x || max.z < min.z) { error = "step must be positive, and max beyond min."; return; }
            double columns = Math.Floor((max.x - min.x) / step) + 1, rows = Math.Floor((max.z - min.z) / step) + 1;
            if (!(columns * rows <= MaxProbeSamples)) { error = "More than " + MaxProbeSamples + " samples: use a larger step."; return; }
            float[][] heights = new float[(int)rows][];
            for (int z = 0; z < heights.Length; z++)
            {
                heights[z] = new float[(int)columns];
                for (int x = 0; x < heights[z].Length; x++) heights[z][x] = R(SGModEdit.GroundHeight(new Vector3(min.x + x * step, 0, min.z + z * step)));
            }
            data["min"] = new[] { R(min.x), R(min.z) };
            data["step"] = step;
            data["heights"] = heights;
            if ((bool?)command["water"] ?? false)
            {
                data["depths"] = heights.Select((row, z) => row.Select((_, x) => R(Water.Depth(new Vector3(min.x + x * step, 0, min.z + z * step)))).ToArray()).ToArray();
                data["waterFrom"] = R(Water.Limit);
            }
            error = null;
        }

        void Charge(double cost, Dictionary<string, object> data)
        {
            data["cost"] = Math.Round(cost, 2);
            if (!mod.Charges) return;
            Budget._.Charge(cost);
            spent += cost;
        }

        bool FindRoad(JObject command, out SGModEdit.Road road, out string error)
        {
            Vector3 at = Point(command["at"], "at", null);
            int index = SGModEdit.RoadAt(at);
            if (index < 0 && ((JArray)command["at"]).Count == 2) index = RoadNear(ref at);
            if (SGModEdit.TryGetRoad(index, out road)) { error = null; return true; }
            error = "No road passes within 1 m of that point.";
            return false;
        }

        // ---------------------------------------------------------------- Points: [x, z] on the ground, or [x, y, z]

        static bool Has(JToken token) => token != null && token.Type != JTokenType.Null;

        public static Vector3 Point(JToken token, string name, float? height)
        {
            JArray array = token as JArray;
            if (array == null || (array.Count != 2 && array.Count != 3)) throw new ArgumentException(name + " must be [x, z] or [x, y, z].");
            if (array.Count == 3) return new Vector3((float)array[0], (float)array[1], (float)array[2]);
            Vector3 point = new Vector3((float)array[0], 0, (float)array[1]);
            point.y = height ?? SGModEdit.GroundHeight(point);
            return point;
        }

        // An [x, z] road end takes the height of the junction or road it lands on, so that it connects there
        public static Vector3 Anchor(JToken token, string name)
        {
            Vector3 point = Point(token, name, null);
            if (((JArray)token).Count == 3) return point;
            int junction = SGModEdit.JunctionAt(point, 3);
            if (junction >= 0 && SGModEdit.TryGetJunction(junction, out SGModEdit.Junction found)) return found.center;
            RoadNear(ref point);
            return point;
        }

        static int RoadNear(ref Vector3 point)
        {
            for (float offset = 0; offset <= 3; offset += 0.75f)
                foreach (float side in new[] { 1f, -1f })
                {
                    Vector3 candidate = point + Vector3.up * (offset * side);
                    int road = SGModEdit.RoadAt(candidate);
                    if (road < 0) continue;
                    point = candidate;
                    return road;
                }
            return -1;
        }

        // ---------------------------------------------------------------- Export

        // Traffic flow per road, from the game's misleadingly named allNodeCongestion: 1 = free, towards 0 = jammed.
        // The traffic data may only be read inside TrafficUpdated: the export asks for a sample and is written a frame later
        public void SampleFlow()
        {
            if (!flowWanted) return;
            flowWanted = false;
            float[] nodes = TrafficManager.allNodeCongestion;
            TrafficNode[] allNodes = TrafficManager.allNodes;
            if (nodes == null || allNodes == null) return;
            int slots = SGModEdit.RoadSlots;
            if (flowMin.Length < slots) { flowMin = new float[slots + 256]; flowMean = new float[slots + 256]; }
            int limit = Math.Min(nodes.Length, allNodes.Length);
            for (int road = 0; road < slots; road++)
            {
                float min = 1, sum = 0;
                int count = 0;
                for (int i = road * NodesPerRoad; i < Math.Min((road + 1) * NodesPerRoad, limit); i++)
                {
                    // As the game's own traffic overlay: driving lanes that lead somewhere
                    if (!allNodes[i].exists || allNodes[i].commute != 0 || allNodes[i].connections == null || allNodes[i].connections.Length == 0) continue;
                    min = Math.Min(min, nodes[i]);
                    sum += nodes[i];
                    count++;
                }
                flowMin[road] = min;
                flowMean[road] = count == 0 ? 1 : sum / count;
            }
            flowReady = true;
        }

        void TryExport()
        {
            if (exportWait == 0) { flowReady = false; flowWanted = true; exportWait = 5; return; }
            if (!flowReady && --exportWait > 0) return; // No traffic in an empty city: export without it
            exportWait = 0;
            flowWanted = false;
            exportWanted = false;
            bool lots = exportLots;
            exportLots = false;
            BridgeFiles.Write(Path.Combine(folder, "state.json"), State(), mod);
            if (lots) BridgeFiles.Write(Path.Combine(folder, "lots.json"), Lots(), mod);
        }

        object State()
        {
            World world = World._;
            Economy economy = world.economy;
            Budget budget = Budget._;

            List<object> roads = new List<object>();
            for (int i = 0; i < SGModEdit.RoadSlots; i++)
                if (SGModEdit.TryGetRoad(i, out SGModEdit.Road road))
                {
                    bool sampled = flowReady && i < flowMin.Length;
                    roads.Add(new
                    {
                        index = i, start = V(road.start), startHandle = V(road.startHandle), endHandle = V(road.endHandle), end = V(road.end),
                        mid = V(SGModEdit.PointOn(road, 0.5f)), road.startJunction, road.endJunction, road.width, road.style,
                        length = R(road.length), road.bridge, road.tunnel,
                        flowMin = sampled ? R(flowMin[i]) : (float?)null, flowMean = sampled ? R(flowMean[i]) : (float?)null,
                        speedLimit = City.Try("speed limits", () => R(RoadManager._.GetRoad(i).roadData.speedLimit)), drivingSpeed = City.Try("driving speeds", () => R(TrafficNetwork.roadDrivingSpeeds[i])),
                        towardStart = City.Try("road figures", () => Traffic.Export(i, 0)), towardEnd = City.Try("road figures", () => Traffic.Export(i, 1)),
                        carsParked = RoadManager._.GetRoad(i)?.streetSpotsTaken, slowedByParking = RoadManager._.GetRoad(i)?.SlowedByStreetParking()
                    });
                }

            List<object> junctions = new List<object>();
            for (int i = 0; i < SGModEdit.JunctionSlots; i++)
                if (SGModEdit.TryGetJunction(i, out SGModEdit.Junction junction))
                    junctions.Add(new { index = i, center = V(junction.center), roads = (int[])junction.roads.Clone(), junction.bridge, junction.tunnel, roundabout = City.Try("roundabouts", () => RoundaboutJob.Describe(i)), signals = City.Try("signals", () => Junctions.Describe(i)) });

            List<object> styles = new List<object>();
            foreach (int width in new[] { 6, 12, 18, 24 })
            {
                RoadMesh[] meshes = Assets._.RoadMeshes(width);
                for (int i = 0; i < meshes.Length; i++)
                    styles.Add(new { width, style = i, lanes = meshes[i].laneType.ToString(), meshes[i].busStreet, sidewalk = meshes[i].sidewalkType.ToString(), offsets = meshes[i].lanesOffset, uses = meshes[i].lanesCommute.Select(use => use.ToString()).ToArray(), costPerMetre = R((float)(UpkeepRate(width, i) * Budget.ROAD_COST)), upkeepPerMetre = Math.Round(UpkeepRate(width, i), 3) });
            }

            List<object> terrains = new List<object>();
            foreach (Terrain terrain in Terrain.activeTerrains)
                terrains.Add(new { min = V(terrain.transform.position), size = V(terrain.terrainData.size) });

            double[] taxBases = City.Try("tax bases", Taxes.Bases);
            return new
            {
                protocol = 1, bridgeVersion = BridgeMod.Version, trafficHistory = Traffic.History.FileName, history = CityHistory.FileName, trafficTick = Traffic.Tick, people = City.Try("people", Traffic.ExportPeople), lastSave = SaveJob.last, shoppersKeptInside = Loading.parked, city, exportedAtUtc = DateTime.UtcNow.ToString("o"), gameVersion = world.version,
                month = world.totalMonths, world.day,
                acceptsCommands = mod.settings.acceptCommands, chargesBudget = mod.Charges, fairPlay = new { on = mod.settings.fairPlay, refuses = mod.settings.fairPlay ? FairPlay.refused.ToArray() : new string[0], lastSettlement = FairPlay.settled, settledMonth = FairPlay.settledMonth }, diary = Diary.FileName,
                stats = new
                {
                    world.population, world.activeWorkforce, world.unemployedWorkforce, world.businessJobs, world.businessWorkers,
                    trafficHoursLost = R(world.trafficHoursLost), unemployment = economy.unemployment,
                    demand = new { residential = economy.residentialDemand, commercial = economy.commercialDemand, industrial = economy.industrialDemand },
                    demandForecast = new { residential = economy.residentialDemandForecast, commercial = economy.commercialDemandForecast, industrial = economy.industrialDemandForecast }
                },
                scores = new[] { Indicator.QoL, Indicator.LandValue, Indicator.Traffic, Indicator.Commute, Indicator.Health, Indicator.Education, Indicator.Employment, Indicator.Productivity, Indicator.Security, Indicator.Pollution, Indicator.Wealth }
                    .ToDictionary(indicator => indicator.ToString(), indicator => N(World.GetIndicator(indicator))),
                speed = MainInterface._.gameSpeed, alarm = Money.alarm,
                budget = new { fund = budget.reservesTotal, wageIndex = N(budget.WageIndex()), roadsUpkeep = budget.roadsUpkeep, landTax = R(budget.landTax), landTaxIncome = Math.Round(budget.landTaxIncome), budget.balance, budget.monthlyCashFlow, budget.totalTaxRevenue, budget.totalExpenses, budget.debtTotal, budget.gdp, budget.inflationRate },
                estates = world.estateManager.estates.Where(estate => estate.maxDemand != 0 || estate.population != 0).Select(estate => new
                {
                    type = estate.estate.ToString(), estate.demand, estate.maxDemand, estate.population, estate.taxRate, estate.taxIncome, taxPoint = taxBases == null ? (double?)null : Math.Round(taxBases[(int)estate.estate] / 100, 1), estate.expenses
                }).ToArray(),
                utilities = new { power = N(MainInterface._.powerLoad), water = N(MainInterface._.waterLoad), waste = N(MainInterface._.wasteLoad) },
                utilityForecast = City.Try("utility forecast", Utilities.Export), warnings = Warnings(), milestones = City.Try("milestones", Milestones.Export), tips = City.Try("overview", Overview.Tips),
                transit = City.Try("bus lines", Transit.Export), propTypes = City.Try("prop types", Props.Types), parksUpkeep = budget.parksUpkeep, greenery = City.Try("greenery", Greenery.Export),
                zoning = new
                {
                    missing = ZoningJob.Missing(),
                    presets = LotTool._.lotDesigner.devPresets.Select(preset => new { use = preset.rci.ToString(), density = preset.density.ToString(), width = preset.lotWidth, depth = preset.lotDepth }).ToArray(),
                    services = LotTool._.lotDesigner.servicePresets.Concat(LotTool._.lotDesigner.servicePresets.Where(preset => preset.presetName == "Elementary" || preset.presetName == "HighSchool")).Select((preset, i) => new { service = (i < LotTool._.lotDesigner.servicePresets.Count ? "" : "Private") + preset.presetName, density = preset.density.ToString(), width = preset.lotWidth, depth = preset.lotDepth }).ToArray()
                },
                cursor = V(Raycaster.hit.point), terrains, roadStyles = styles, junctions, roads
            };
        }

        object Lots()
        {
            List<object> list = new List<object>();
            int count = Math.Min(LotManager.lots.Length, LotManager._.nextAvailableIndex);
            for (int i = 0; i < count; i++)
            {
                LotUnit lot = LotManager.lots[i];
                if (lot == null || lot.data == null) continue;
                LotData data = lot.data;
                list.Add(new
                {
                    index = i, center = V(data.center), estate = ((EstateType)data.estate).ToString(), service = ((ServiceType)data.service).ToString(),
                    state = data.state.ToString(), data.residents, data.jobs, data.workers, floors = data.floorsReal, cells = new[] { data.xSize, data.zSize },
                    road = data.accessAllRoadsIndex, landValue = R(lot.realtime.landValue), airQuality = R(lot.realtime.airQuality), quietness = R(lot.realtime.quietness),
                    security = R(lot.realtime.security), qualityOfLife = R(lot.realtime.qualityOfLife), commute = R(lot.realtime.commuteWork), shopsNearby = R(lot.realtime.retailNearby),
                    productivity = R(lot.realtime.productivity), data.health, education = R(data.education), nature = R(lot.realtime.parksNature), environment = R(lot.realtime.environment),
                    landValueNeeded = lot.rci == RCI.S ? null : N(Economy.LandValueNeeded(lot.estate, data.floorsReal)), landValueTooLow = lot.rci != RCI.S && data.state == LotState.Built && World._.economy.LandValueIsTooLow(lot),
                    capacity = lot.rci == RCI.S ? N(lot.GetServiceCapacity()) : null, monthlyCost = lot.rci == RCI.S ? N(data.GetServiceCost(data.workers)) : null, funding = lot.rci == RCI.S ? (int?)data.budget : null, schoolMode = Services.SchoolMode(lot),
                    tiles = lot.realtime.lotTiles, landTax = N(LotUtils.GetLandTax(lot)), landTaxPoints = N(lot.realtime.landTaxPoints),
                    parking = N(lot.realtime.parking), carSpaces = lot.realtime.carSlots, carShare = N(lot.realtime.carShare),
                    context = lot.estate == EstateType.EDU ? N(lot.realtime.socioEconomic) : null
                });
            }
            return new { protocol = 1, city, month = World._.totalMonths, World._.day, lots = list };
        }

        static float? N(float value) => float.IsNaN(value) || float.IsInfinity(value) ? (float?)null : R(value);
        static float R(float value) => float.IsNaN(value) || float.IsInfinity(value) ? 0 : (float)Math.Round(value, 2);
        static float[] V(Vector3 v) => new[] { R(v.x), R(v.y), R(v.z) };
    }

    // Serializes and writes away from the main thread, in order; readers never see a half-written file
    static class BridgeFiles
    {
        static Task queue = Task.CompletedTask;

        public static void Write(string path, object content, SGCodeMod mod)
        {
            queue = queue.ContinueWith(_ =>
            {
                try
                {
                    string temporary = path + ".tmp";
                    File.WriteAllText(temporary, JsonConvert.SerializeObject(content));
                    for (int attempt = 0; ; attempt++)
                        try
                        {
                            if (File.Exists(path)) File.Delete(path);
                            File.Move(temporary, path);
                            return;
                        }
                        catch (Exception exception) when (attempt < 40 && (exception is IOException || exception is UnauthorizedAccessException)) { Thread.Sleep(50); } // The client is reading it
                }
                catch (Exception exception) { Debug.LogError("[Claude Bridge] " + path + ": " + exception.Message); }
            }, TaskScheduler.Default);
        }
    }
}
