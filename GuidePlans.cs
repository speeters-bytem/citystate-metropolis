using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;

namespace ClaudeBridge
{
    // The Plans tab: the player says what they want, the AI sends plans as steps, the mod prices them and draws them on the ground.
    // Nothing is built from here. "Let Claude build it" only tells the AI that it may, for this one plan and up to its price
    public partial class Guide
    {
        const int MostPlans = 4, MostShapes = 300, MostShown = 6;
        const float CellSize = 9;           // Of the small map of a plot

        class Planning                      // Plans that are being worked out
        {
            public string message;          // The id in guide.json, for the answer to the AI
            public bool draft;              // Only for the AI: not shown
            public JArray left;
            public int next;
            public PlanReader reader;
            public IEnumerator<int> steps;
            public Plan plan;
            public readonly List<Plan> done = new List<Plan>();
            public readonly List<Task<TrafficGuess>> traffic = new List<Task<TrafficGuess>>();
        }

        readonly Queue<Planning> toPlan = new Queue<Planning>();
        Planning planning;
        List<Plan> plans = new List<Plan>();
        Plan shown;                         // Drawn on the ground
        bool newPlans;                      // Not looked at yet
        Vector3? there;                     // The second place: "like there"
        TMP_InputField planInput;
        TextMeshProUGUI planStatus;
        UnityEngine.UI.ScrollRect planScroll;
        RectTransform planRows;
        readonly List<Texture2D> plotMaps = new List<Texture2D>();

        void MakePlansPage(RectTransform page)
        {
            SGModUIResources kit = SGModUIResources._;
            planStatus = kit.CreateLabel(page, "", 0, 0, Inner, 44, 24);
            planInput = kit.CreateInput(page, "", 0, 52, Inner - 216, 56, TMP_InputField.ContentType.Standard, text =>
            {
                if (Input.GetKey(KeyCode.Return) || Input.GetKey(KeyCode.KeypadEnter)) PlanTyped();
            });
            planInput.characterLimit = 500;
            Told(kit.CreateButton(page, "Plan it", Inner - 200, 52, 200, 56, PlanTyped), "Ask the AI for two or three plans for what you typed, such as: homes for 1,500 people. Nothing is built");
            float width = (Inner - 48) / 4;
            string point = "Point at the ground and press " + SGInput._.FormatInputKey(key.key) + " first. ";
            (string text, string wish, string tooltip)[] wishes =
            {
                ("Less traffic here", "Less traffic here", "Plans against the queues around the place you pointed at"),
                ("More homes here", "Room for more homes here", "Plans for new homes around the place you pointed at"),
                ("Greener here", "Make this street greener", "Trees, benches or a small park along the street you pointed at"),
                ("Like there", "Make this like the example I pointed at", "Point at your building and press " + SGInput._.FormatInputKey(key.key) + ", then at the example and press it again")
            };
            for (int i = 0; i < wishes.Length; i++)
            {
                (string text, string wish, string tooltip) = wishes[i];
                bool second = i == 3;
                Told(kit.CreateButton(page, text, i * (width + 16), 116, width, 52, () =>
                {
                    if (spot == null) SGModAPI.Notify(point.Trim());
                    else if (second && there == null) SGModAPI.Notify("Now point at the example and press " + SGInput._.FormatInputKey(key.key));
                    else AskPlans(wish);
                }, 24), tooltip + (second ? "" : ". " + point.Trim()));
            }
            planScroll = kit.CreateScrollList(page, 0, 180, Inner, PageHeight - 180, out planRows, 12);
        }

        void PlanTyped()
        {
            string text = planInput.text.Trim();
            if (text == "") return;
            planInput.SetTextWithoutNotify("");
            AskPlans(text);
        }

        void AskPlans(string wish) => Ask("plan", wish);

        string Place(string name, Vector3? at) => at is Vector3 point ? name + " = x " + Mathf.RoundToInt(point.x) + ", z " + Mathf.RoundToInt(point.z) + ".  " : "";

        void ShowPlanStatus(string waiting)
        {
            if (planStatus == null) return;
            string work = planning != null && !planning.draft ? "Working out the plans" : waitingFor != null && steps.Count > 0 ? steps[steps.Count - 1] : waiting;
            planStatus.text = Place("Here", spot) + Place("Like there", there) + (work == Listener.Status(Listener.Is.Listening, null, 0, false) && spot == null && plans.Count == 0 ? "Say what you want. You get plans with their price, and nothing is built" : work);
        }

        // ---------------------------------------------------------------- Working plans out

        void StartPlanning(JObject message, bool draft)
        {
            JArray wanted = new JArray((message["plans"] as JArray).OfType<JObject>().Take(MostPlans));
            if (toPlan.Count < 4) toPlan.Enqueue(new Planning { message = (string)message["id"], draft = draft, left = wanted });
        }

        // One step in a frame, and only while no order is being carried out
        void WorkOnPlans()
        {
            if (planning == null)
            {
                if (toPlan.Count == 0 || !runner.Idle) return;
                planning = toPlan.Dequeue();
                try { planning.reader = new PlanReader(runner); }
                catch (Exception exception) { FailPlanning(exception); return; }
            }
            try
            {
                Planning now = planning;
                if (now.steps == null && now.next < now.left.Count)
                {
                    now.plan = new Plan();
                    now.steps = now.reader.Read((JObject)now.left[now.next++], now.plan, work => now.traffic.Add(Task.Run(work))).GetEnumerator();
                }
                if (now.steps != null)
                {
                    if (!runner.Idle || now.steps.MoveNext()) return;
                    now.steps = null;
                    now.done.Add(now.plan);
                    return;
                }
                if (now.traffic.Any(task => !task.IsCompleted)) return;
                CouncilFacts facts = PlanReader.Facts();
                facts.memory = Choices.Memory();
                (int count, double off, double bias) record = Choices.Record();
                for (int i = 0; i < now.done.Count; i++)
                {
                    if (now.traffic[i].IsFaulted) mod.LogError("Traffic of a plan: " + now.traffic[i].Exception.InnerException);
                    now.done[i].traffic = now.traffic[i].IsFaulted ? new TrafficGuess() : now.traffic[i].Result;
                    if (now.done[i].traffic.at != null)
                    {
                        if (record.count >= 3) now.done[i].traffic.Widen(record.off);
                        now.done[i].notes.Add(Choices.Told(record));
                    }
                    now.done[i].council = Council.Judge(now.done[i], facts);
                }
                TellFigures(now, null);
                planning = null;
                if (now.draft) return;
                plans = now.done;
                shown = null;
                newPlans = open != this || page != Page.Plans;
                ShowPlans();
                ShowStatus();
                Draw();
            }
            catch (Exception exception) { FailPlanning(exception); }
        }

        void FailPlanning(Exception exception)
        {
            mod.LogError("Plans: " + exception);
            TellFigures(planning, exception.Message);
            planning = null;
            ShowStatus();
        }

        // For the AI: what the mod made of its plans
        void TellFigures(Planning from, string error) => BridgeFiles.Write(Path.Combine(runner.folder, "plan-figures.json"), new
        {
            message = from.message, runner.city, from.draft, error,
            plans = from.done.Select(plan => new
            {
                plan.id, plan.name, plan.price, priceKnown = !plan.unpriced, plan.monthly, plan.homes, plan.homesLost, plan.jobs, plan.jobsLost, plan.wealth, plan.steps,
                figures = Council.Figures(plan), traffic = plan.traffic, problems = plan.problems.ToArray(), notes = plan.notes.Distinct().ToArray(), plan.before, plan.after,
                council = plan.council.Select(voice => new { voice.who, voice.view, voice.text }).ToArray()
            }).ToArray()
        }, mod);

        // ---------------------------------------------------------------- The cards

        void DropPlotMaps()
        {
            foreach (Texture2D map in plotMaps) Destroy(map);
            plotMaps.Clear();
        }

        void ShowPlans()
        {
            if (open != this || planRows == null || page != Page.Plans) return; // The tab makes them when it opens
            foreach (Transform row in planRows) { row.gameObject.SetActive(false); Destroy(row.gameObject); }
            DropPlotMaps();
            foreach (Plan plan in plans) PlanCard(plan);
            List<Choice> chosen = Choices.Latest.Take(MostShown).ToList();
            if (chosen.Count > 0) Card("Your earlier choices", new List<(string, float, Color)>());
            foreach (Choice one in chosen) ChoiceCard(one);
            planScroll.StopMovement();
            planRows.anchoredPosition = Vector2.zero;
        }

        const float CardWidth = Inner - 60;

        // Rows of text under each other. Returns the row and where the next thing goes
        (RectTransform row, float y) Card(string title, List<(string text, float size, Color color)> texts, float titleSize = 28)
        {
            RectTransform row = SGModUIResources.AddRow(planRows, 64);
            float y = 0;
            foreach ((string text, float size, Color color) in new[] { (title, titleSize, ColorManager._.lightGoldSG) }.Concat(texts))
            {
                if (text == "") continue;
                TextMeshProUGUI label = SGModUIResources._.CreateLabel(row, "", 8, y, CardWidth - 8, 32, size, TextAlignmentOptions.TopLeft, true);
                label.richText = false; // Partly written by an AI
                label.text = text;
                label.color = color;
                float height = label.GetPreferredValues(text, CardWidth - 8, 0).y + 6;
                SGModUIResources.Place(label, 8, y, CardWidth - 8, height);
                y += height;
            }
            Finish(row, y);
            return (row, y);
        }

        static void Finish(RectTransform row, float height) => row.GetComponent<UnityEngine.UI.LayoutElement>().preferredHeight = height + 8;

        void PlanCard(Plan plan)
        {
            ColorManager colors = ColorManager._;
            List<(string, float, Color)> texts = new List<(string, float, Color)> { (plan.summary, 24, Color.white), (Council.Figures(plan), 24, Color.white) };
            foreach (Voice voice in plan.council) texts.Add((voice.who + ", " + voice.view + ": " + voice.text, 22, voice.view == "for" ? colors.lightGreenSG : voice.view == "against" ? colors.lightRedSG : colors.lightGoldSG));
            string notes = string.Join("; ", plan.notes.Distinct());
            if (notes != "") texts.Add(("Note: " + notes, 20, colors.darkWhiteSG));
            foreach (string problem in plan.problems.Take(3)) texts.Add(("Not possible now: " + problem, 20, colors.lightRedSG));
            Choice made = Choices.Find(plan.id);
            if (made != null) texts.Add((made.how == "claude" ? "Claude has your permission to build this" : "You are building this. The drawing stays on the ground while it is shown", 22, colors.lightGreenSG));
            (RectTransform row, float y) = Card(plan.name, texts);
            SGModUIResources kit = SGModUIResources._;
            if (plan.before != null) y = PlotMaps(row, plan, y);
            float third = (CardWidth - 8 - 32) / 3;
            Told(kit.CreateButton(row, shown == plan ? "Hide" : "Show", 8, y, third, 52, () => ShowOnGround(shown == plan ? null : plan), 24), "Draw this plan on the ground: gold for new roads, blue for plots, green for greenery, white for changes, red for what goes");
            if (made == null)
            {
                Told(kit.CreateButton(row, "I'll build it", 24 + third, y, third, 52, () => Choose(plan, false), 24), "Keep the drawing as a guide and build it yourself. In a year the card shows what came of it");
                if (mod.settings.acceptCommands && !plan.unpriced && plan.problems.Count == 0)
                    Told(kit.CreateButton(row, "Let Claude build it", 40 + 2 * third, y, third, 52, () => Choose(plan, true), 24), "Your permission for this one plan, for at most " + Council.N(plan.price) + ". Claude stops when the game refuses a step");
            }
            Finish(row, y + 56);
        }

        void ChoiceCard(Choice one)
        {
            ColorManager colors = ColorManager._;
            int left = Choices.Wait - (World._.totalMonths - one.month);
            (RectTransform row, float y) = Card(one.name, new List<(string, float, Color)>
            {
                ("Month " + one.month + ", " + (one.how == "claude" ? "built by Claude" : "built by you") + (one.price > 0 ? ", " + Council.N(one.price) : ""), 20, colors.darkWhiteSG),
                (one.putBack ? "Put back" : one.result ?? "The result comes in " + Math.Max(1, left) + (left <= 1 ? " month" : " months"), 22, Color.white)
            }, 24);
            if (one.undo == null || one.undo.Count == 0 || one.putBack || !mod.settings.acceptCommands) return;
            Told(SGModUIResources._.CreateButton(row, "Put it back", 8, y, 240, 52, () => PutBack(one), 24), "Your permission for Claude to give the changed plots their old layout again, at the game's price for that");
            Finish(row, y + 56);
        }

        // Before and after, the road at the bottom
        float PlotMaps(RectTransform row, Plan plan, float y)
        {
            float x = 8, height = 0;
            foreach ((string name, List<string> map) in new[] { ("Before, the road at the bottom", plan.before), ("After", plan.after) })
            {
                Texture2D picture = PlotMap(map);
                plotMaps.Add(picture);
                float size = Mathf.Min(CellSize, (CardWidth / 2 - 32) / picture.width, 180f / picture.height) ;
                SGModUIResources._.CreateLabel(row, name, x, y, CardWidth / 2 - 16, 30, 20);
                RectTransform place = SGModUIResources.CreateContainer(row, "Plot", x, y + 32, picture.width * size, picture.height * size);
                UnityEngine.UI.RawImage image = place.gameObject.AddComponent<UnityEngine.UI.RawImage>();
                image.texture = picture;
                SGModUIResources.SetTooltip(image, "White building, grey parking, light grey driveway, yellow path, green trees, brown objects, dark green free");
                height = Mathf.Max(height, picture.height * size);
                x += CardWidth / 2;
            }
            return y + 40 + height;
        }

        public static Color32 CellColour(char cell) => cell == 'B' ? new Color32(235, 235, 235, 255) : cell == '1' ? new Color32(205, 205, 215, 255) : cell == '0' ? new Color32(175, 175, 190, 255) : cell == 'P' ? new Color32(95, 95, 100, 255)
            : cell == 'A' ? new Color32(140, 140, 145, 255) : cell == 'W' ? new Color32(220, 200, 130, 255) : cell == 'T' ? new Color32(60, 170, 75, 255) : cell == 'O' ? new Color32(150, 110, 70, 255) : cell == 'F' ? new Color32(45, 85, 50, 255) : new Color32(0, 0, 0, 0);

        static Texture2D PlotMap(List<string> map)
        {
            int width = map.Max(row => row.Length);
            Texture2D picture = new Texture2D(width, map.Count, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int z = 0; z < map.Count; z++)
                for (int x = 0; x < width; x++) picture.SetPixel(x, z, CellColour(x < map[z].Length ? map[z][x] : '.')); // Row 0 is the road side, and pixel rows start at the bottom
            picture.Apply();
            return picture;
        }

        // ---------------------------------------------------------------- Choosing

        void ShowOnGround(Plan plan)
        {
            freeKeys = true;
            shown = plan;
            ShowPlans();
            Draw();
            float[] first = plan?.shapes.Select(shape => shape.points.FirstOrDefault()).FirstOrDefault(point => point != null);
            if (first != null) GoTo(first);
        }

        void Choose(Plan plan, bool claude)
        {
            freeKeys = true;
            shown = plan;
            TrafficGuess traffic = plan.traffic ?? new TrafficGuess();
            Choices.Add(new Choice
            {
                id = plan.id, name = plan.name, how = claude ? "claude" : "player", month = World._.totalMonths, price = plan.price, monthly = plan.monthly, monthlyBefore = Budget._.monthlyCashFlow,
                view = traffic.view, at = traffic.at, loadBefore = traffic.before, expected = traffic.after, cityLoad = City.Try("the traffic now", () => Traffic.Net(new Dictionary<int, int>()).Load),
                roads = plan.shapes.Where(shape => shape.kind == "road" && shape.points.Length > 1).Select(shape => shape.points[shape.points.Length / 2]).ToList(), low = traffic.low, high = traffic.high, population = World._.population, undo = City.Try("the old plots", () => OldPlots(plan))
            }, mod);
            JObject sent = new JObject { ["id"] = plan.id, ["name"] = plan.name, ["price"] = plan.price, ["commands"] = JArray.Parse(plan.commands) };
            Ask(claude ? "build" : "chosen", claude ? "Build the plan " + plan.name + ", for at most " + Council.N(plan.price) : "I will build the plan " + plan.name + " myself", null, sent);
            ShowPlans();
            Draw();
        }

        // What is needed to give every changed plot its old layout again
        List<JObject> OldPlots(Plan plan)
        {
            List<JObject> old = new List<JObject>();
            foreach (JObject command in JArray.Parse(plan.commands).OfType<JObject>().Where(one => (string)one["type"] == "edit_lot"))
            {
                Dictionary<string, object> data = new Dictionary<string, object>();
                EditLotJob.Inspect(runner.LotAt(command), data, out string error);
                if (error != null) continue;
                JObject one = JObject.FromObject(data);
                one["at"] = command["at"];
                old.Add(one);
            }
            return old;
        }

        void PutBack(Choice one)
        {
            one.putBack = true;
            Choices.Save(mod);
            Ask("undo", "Put back the plots of " + one.name, null, new JObject { ["id"] = one.id, ["name"] = one.name, ["plots"] = new JArray(one.undo) });
            ShowPlans();
        }

        // ---------------------------------------------------------------- On the ground

        void DrawPlan(Plan plan)
        {
            ColorManager colors = ColorManager._;
            foreach (Shape shape in plan.shapes.Take(MostShapes))
            {
                Color color = shape.kind == "road" || shape.kind == "stop" ? colors.lightGoldSG : shape.kind == "remove" ? colors.lightRedSG : shape.kind == "green" ? colors.lightGreenSG : shape.kind == "lot" ? new Color(0.4f, 0.7f, 1) : Color.white;
                List<Vector3> way = new List<Vector3>();
                int count = shape.points.Length;
                if (count == 1) drawing.Marker(OnGround(shape.points[0]), color, shape.kind == "green" ? 6 : 16);
                else for (int i = 0; i < (shape.closed ? count : count - 1); i++)
                {
                    float[] a = shape.points[i], b = shape.points[(i + 1) % count];
                    int parts = Mathf.Clamp(Mathf.CeilToInt(Vector2.Distance(new Vector2(a[0], a[1]), new Vector2(b[0], b[1])) / 10), 1, 50); // Over hills
                    for (int k = 0; k < parts; k++) way.Add(OnGround(new[] { Mathf.Lerp(a[0], b[0], k / (float)parts), Mathf.Lerp(a[1], b[1], k / (float)parts) }));
                }
                if (count > 1 && !shape.closed) way.Add(OnGround(shape.points[count - 1]));
                if (way.Count > 1) drawing.Polyline(way, color, shape.kind == "road" ? 5 : 2.5f, shape.closed);
                if (!string.IsNullOrEmpty(shape.label)) drawing.Label(OnGround(shape.points[shape.closed ? 0 : count / 2]) + Vector3.up * 12, shape.label, Color.white);
            }
        }

        // Another city, or the talk was cleared
        void DropPlans()
        {
            toPlan.Clear();
            planning = null;
            plans.Clear();
            shown = null;
            newPlans = false;
            there = null;
            ShowPlans();
        }
    }
}
