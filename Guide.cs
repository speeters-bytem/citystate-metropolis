using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ClaudeBridge
{
    // Guidance inside the game, in a window with four tabs. Overview: tips with their numbers, which the mod works out itself (Tips.cs), without an AI.
    // Plans: GuidePlans.cs. Year: GuideYear.cs.
    // Ask Claude: the player asks, the AI answers there and marks the spots, the player builds.
    // question.json goes out, guide.json comes in. Nothing here can change the city, and it works with "Accept commands" off.
    // With the window closed nothing of it is on the screen, and with it open the mouse wheel and the keys stay the game's
    public partial class Guide : MonoBehaviour
    {
        const float PollSeconds = 0.5f;
        const int MaxText = 2000, MaxMarks = 8, MaxLabel = 40, Kept = 20, MaxSteps = 4;
        const float Width = 1130, Height = 880, Inner = Width - 96, TabHeight = 76, PageHeight = Height - 168 - TabHeight;
        const float Larger = 1.25f, Margin = 20, Below = 290; // Below: from the middle of the screen to the bottom of the window, above the captions
        const float RefreshSeconds = 2;     // The overview, at most; it only changes with the game's day

        BridgeMod mod;
        BridgeRunner runner;
        SGModDraw drawing;
        SGModKey key;
        readonly List<(string who, string text)> talk = new List<(string, string)>(); // who: You, Claude, or Other AI for a pasted answer
        readonly List<Vector3> marks = new List<Vector3>();
        RectTransform window, rows;
        Vector2 shownFor;                   // The size of the screen that the window was fitted to
        TMP_InputField input;
        TextMeshProUGUI status;
        UnityEngine.UI.ScrollRect scroll;
        Vector3? spot;                      // The ground under the mouse when the player pressed the key
        string lastAnswer;                  // The id of the last guide.json that was shown
        string waitingFor;                  // The id of the question without an answer
        string openQuestion = "";           // Its text
        readonly HashSet<string> unanswered = new HashSet<string>(), cleared = new HashSet<string>(); // Questions; cleared: their answer is still to come and must not be shown
        UnityEngine.UI.Button clear;
        float askedAt, heardAt, nextPoll;   // heardAt: the question, or the last sign of the AI
        int scrollDown;
        readonly List<string> steps = new List<string>(); // What the AI said it is doing, for the question that is open
        Listener.Is listener;               // Whether an AI is there
        string workShown;                   // The text of workRow
        RectTransform workRow;              // Shows them, and goes when the answer is there
        bool freeKeys;                      // Take the focus from the text field, next frame
        class Line { public Tip tip; public GameObject row; public UnityEngine.UI.Image light; public TextMeshProUGUI title, advice; public UnityEngine.UI.RawImage chart; public Texture2D drawing; public string drawn; }
        readonly List<Line> lines = new List<Line>();
        class DetailRow { public Detail detail; public RectTransform row; public UnityEngine.UI.Image light; public TextMeshProUGUI title, text; }
        readonly Dictionary<string, DetailRow> detailRows = new Dictionary<string, DetailRow>();
        string detailed;                    // The id of the tip whose details are open, in place of the overview
        TextMeshProUGUI detailTitle;
        UnityEngine.UI.ScrollRect detailScroll;
        RectTransform detailList;
        int detailDay = -1, detailMonth = -1;
        enum Page { Overview, Plans, Year, Ask }
        RectTransform overviewPage, detailPage, plansPage, yearPage, askPage;
        readonly UnityEngine.UI.Button[] tabs = new UnityEngine.UI.Button[4];
        TextMeshProUGUI overviewNote, bottomNote;
        Page page;                          // Which tab the player looks at
        bool unread;                        // An answer they haven't seen
        float nextTips;
        int tipsDay = -1, tipsMonth = -1;
        static Guide open;                  // The guide while its window is on the screen

        public void Init(BridgeMod mod, BridgeRunner runner, SGModKey key, SGModKey talkKey)
        {
            this.talkKey = talkKey;
            this.mod = mod;
            this.runner = runner;
            this.key = key;
            drawing = new SGModDraw();
        }

        void Update()
        {
            if (!mod.settings.guide && open == this) SGModUIResources.CloseWindow(window.gameObject, Closed); // Turned off in the options
            if (!mod.settings.guide || runner.city == null || DataManager._ == null || DataManager._.operationActive) return;
            try
            {
                // While a text field has the focus, the game keeps the whole camera still for the player. The typed text stays
                if (open == this && (input.isFocused || planInput.isFocused) && Input.GetAxis("Mouse ScrollWheel") != 0) freeKeys = true;
                if (freeKeys && !EventSystem.current.alreadySelecting) { freeKeys = false; EventSystem.current.SetSelectedGameObject(null); }
                if (key.Down)
                {
                    if (!Raycaster.overUI && Raycaster.targetTerrain != null) PointAt(Raycaster.hit.point);
                    Open();
                    Draw();
                }
                if (Time.unscaledTime >= nextPoll) { nextPoll = Time.unscaledTime + PollSeconds; if (open == this) FitScreen(); LookForHelper(); Read(); answersKnown = true; listener = Listener.Read(runner.folder, steps.Count > 0 || unanswered.Count > (waitingFor == null ? 0 : 1)) ?? listener; if (waitingFor != null && WorkText() != workShown) ShowWork(); ShowStatus(); }
                WorkOnPlans();
                WorkOnVoice();
                if (open == this && page == Page.Overview && Time.unscaledTime >= nextTips) { if (detailed == null) ShowTips(false); else ShowDetails(false); }
                if (open == this && page == Page.Year && yearMonth != World._.totalMonths) ShowYear();
                // The list knows its new height one frame after a row was added
                if (scrollDown > 0 && --scrollDown == 0 && scroll != null) scroll.verticalNormalizedPosition = 0;
            }
            catch (Exception exception) { mod.LogError("Guide: " + exception); nextPoll = Time.unscaledTime + 10; }
        }

        // On the Plans tab the second place is the example: "like there". A third press starts again
        void PointAt(Vector3 point)
        {
            bool example = open == this && page == Page.Plans && spot != null && there == null;
            if (example) there = point; else { spot = point; there = null; }
        }

        // ---------------------------------------------------------------- The window

        // How large and how high the window stands on a screen of this size, in the units of the interface: everything in it grows along, but it always fits
        public static (float scale, float y) Fit(float width, float height)
        {
            float scale = Mathf.Min(Larger, width * 0.65f / Width, (height - 2 * Margin) / Height); // Room at the left for the explanations
            float half = Height * scale / 2;
            return (scale, Mathf.Clamp(half - Below, 0, Mathf.Max(0, height / 2 - Margin - half)));
        }

        // Again when the screen or the interface scale changes; otherwise it stays where the player dragged it
        void FitScreen()
        {
            Vector2 screen = ((RectTransform)window.parent).rect.size;
            if (screen == shownFor || screen.x <= 0 || screen.y <= 0) return;
            shownFor = screen;
            (float scale, float y) = Fit(screen.x, screen.y);
            window.localScale = new Vector3(scale, scale, 1);
            window.anchoredPosition = new Vector2(-60, y);
        }

        void Open()
        {
            if (open == this) { ShowStatus(); return; }
            SGModUIResources kit = SGModUIResources._;
            window = kit.CreateWindow("Claude, your guide", Width, Height, out RectTransform content, Closed);
            open = this;
            window.anchorMin = window.anchorMax = window.pivot = new Vector2(1, 0.5f); // At the right, so that the city stays in view
            shownFor = Vector2.zero;
            FitScreen();
            float half = (Inner - 16) / 2;
            // The cross of the window
            Told(window.Find("Title")?.GetComponentInChildren<UnityEngine.UI.Button>(), "Close the guide and take its marks off the map. The talk is kept");
            float quarter = (Inner - 48) / 4;
            (string name, string tooltip)[] all =
            {
                ("Overview", "Eight tips about your city with their numbers, the worst on top. Works without an AI"),
                ("Plans", "Say what you want and get two or three plans with their price, drawn on the ground. Needs an AI that is listening"),
                ("Year", "What changed most in the last year, why, and one goal for the next. Works without an AI"),
                ("Ask Claude", "Ask the AI about your city and read its answers. Needs an AI that is listening")
            };
            for (int i = 0; i < all.Length; i++)
            {
                Page wanted = (Page)i;
                tabs[i] = Told(kit.CreateButton(content, all[i].name, i * (quarter + 16), 0, quarter, 64, () => { if (wanted == Page.Overview) detailed = null; ShowTab(wanted); }, 26), all[i].tooltip);
            }
            overviewPage = SGModUIResources.CreateContainer(content, "Overview", 0, TabHeight, Inner, PageHeight);
            askPage = SGModUIResources.CreateContainer(content, "Ask", 0, TabHeight, Inner, PageHeight);
            overviewNote = kit.CreateLabel(overviewPage, "", 0, 0, Inner, 64, 26);
            bottomNote = kit.CreateLabel(overviewPage, "", 40, 8 * RowSpace + 2, Inner - 40, 36, 22);
            bottomNote.color = ColorManager._.darkWhiteSG;
            SGModUIResources.SetTooltip(bottomNote, "Fair play is a switch in the options of the mod. The goal comes from the Year tab");
            plansPage = SGModUIResources.CreateContainer(content, "Plans", 0, TabHeight, Inner, PageHeight);
            MakePlansPage(plansPage);
            yearPage = SGModUIResources.CreateContainer(content, "Year", 0, TabHeight, Inner, PageHeight);
            MakeYearPage(yearPage);
            DropCharts();
            detailPage = SGModUIResources.CreateContainer(content, "Details", 0, TabHeight, Inner, PageHeight);
            Told(kit.CreateButton(detailPage, "Back", 0, 0, 140, 56, () => { detailed = null; ShowTab(Page.Overview); }, 26), "Back to all tips");
            detailTitle = kit.CreateLabel(detailPage, "", 164, 0, Inner - 164 - 216, 56, 30);
            Told(kit.CreateButton(detailPage, "Ask", Inner - 200, 0, 200, 56, () => { ShowTips(false); AskAbout(lines.Find(line => line.tip?.id == detailed)?.tip); }, 26), "Ask the AI why this is so, and what you should do");
            detailScroll = kit.CreateScrollList(detailPage, 0, 68, Inner, PageHeight - 68, out detailList, 4);
            detailRows.Clear();
            content = askPage;
            scroll = kit.CreateScrollList(content, 0, 0, Inner, 324, out rows);
            status = kit.CreateLabel(content, "", 0, 332, Inner - 156, 44, 24);
            clear = Told(kit.CreateButton(content, "Clear", Inner - 140, 332, 140, 44, Clear, 24), "Empty this talk, drop the plans you didn't choose, and take all marks off the map. A question without an answer is dropped too");
            input = kit.CreateInput(content, "", 0, 384, Inner - 216, 56, TMP_InputField.ContentType.Standard, text =>
            {
                if (Input.GetKey(KeyCode.Return) || Input.GetKey(KeyCode.KeypadEnter)) AskTyped(); // Not when the player only clicks elsewhere
            });
            input.characterLimit = 500;
            Told(kit.CreateButton(content, "Ask", Inner - 200, 384, 200, 56, AskTyped), "Send the question you typed. Enter does the same");
            MakeTalkButton(content);
            Told(kit.CreateButton(content, "What should I do next?", 0, 448, half, 56, () => Ask("next", "What should I do next?")), "Ask the AI for the best next step for the whole city");
            Told(kit.CreateButton(content, "What should I do here?", half + 16, 448, half, 56, () =>
            {
                if (spot == null) SGModAPI.Notify("Point at the ground and press " + SGInput._.FormatInputKey(key.key) + " first");
                else Ask("here", "What should I do here?");
            }), "Ask the AI about one place: point at the ground, press " + SGInput._.FormatInputKey(key.key) + ", then press this");
            Told(kit.CreateButton(content, "Done, check it", 0, 512, half, 56, () => Ask("done", "Done, check it")), "Let the AI check what you built after its last advice");
            Told(kit.CreateButton(content, "Show me where", half + 16, 512, half, 56, ShowWhere), "Move the camera to the first spot of the last answer");
            Told(kit.CreateButton(content, "Copy for another AI", 0, 576, half, 56, CopyQuestion), "Copy your question with a short summary of the city, for any AI chat, also a free one in a browser. With nothing typed it copies the question that is still open, or asks what to do next");
            Told(kit.CreateButton(content, "Paste the answer", half + 16, 576, half, 56, PasteAnswer), "Show the answer you copied from the other AI here, and mark the places it names. It is only shown, never carried out");
            foreach ((string who, string text) in talk) AddRow(who, text);
            workRow = null;
            ShowWork();
            ShowTab(unread ? Page.Ask : newPlans ? Page.Plans : page);
        }

        void ShowTab(Page wanted)
        {
            if (open != this) return;
            page = wanted;
            if (page == Page.Ask) unread = false;
            if (page == Page.Plans) newPlans = false;
            overviewPage.gameObject.SetActive(page == Page.Overview && detailed == null);
            detailPage.gameObject.SetActive(page == Page.Overview && detailed != null);
            plansPage.gameObject.SetActive(page == Page.Plans);
            yearPage.gameObject.SetActive(page == Page.Year);
            askPage.gameObject.SetActive(page == Page.Ask);
            for (int i = 0; i < tabs.Length; i++) SGModUIResources._.SetButtonColors(tabs[i], i == (int)page);
            freeKeys = true;
            scrollDown = 2;
            ShowStatus();
            if (page == Page.Plans) ShowPlans();
            if (page == Page.Year) ShowYear();
            if (page != Page.Overview) return;
            if (detailed == null || lines.Count == 0) ShowTips(true); // Also after opening the window again, for the title and Ask of the details
            if (detailed != null) ShowDetails(true);
        }

        // ---------------------------------------------------------------- The overview

        // Sorted again only when the tab opens and at the start of a month, so that a row doesn't move away under the mouse
        void ShowTips(bool sort)
        {
            nextTips = Time.unscaledTime + RefreshSeconds;
            if (!sort && tipsDay == World._.day && tipsMonth == World._.totalMonths) return;
            sort |= tipsMonth != World._.totalMonths;
            tipsDay = World._.day;
            tipsMonth = World._.totalMonths;
            List<Tip> tips = City.Try("overview", Overview.Tips, new List<Tip>());
            bottomNote.text = City.Try("the line under the tips", BottomLine, "");
            overviewNote.text = tips.Count > 0 ? "" : "The city was just loaded: the numbers come in a few days";
            if (!sort && lines.Count > 0)
            {
                List<string> order = lines.ConvertAll(line => line.tip?.id);
                tips.Sort((a, b) => Place(order, a).CompareTo(Place(order, b)));
            }
            while (lines.Count < tips.Count) lines.Add(NewLine(lines.Count));
            for (int i = 0; i < lines.Count; i++)
            {
                Line line = lines[i];
                line.tip = i < tips.Count ? tips[i] : null;
                line.row.SetActive(line.tip != null);
                if (line.tip == null) continue;
                line.light.color = Colour(line.tip.level);
                line.title.text = line.tip.name + ": " + line.tip.number;
                line.advice.text = line.tip.advice;
                DrawChart(line);
            }
        }

        // From the second month on that the mod keeps
        void DrawChart(Line line)
        {
            string wanted = line.tip.history + " " + tipsMonth;
            if (line.drawn == wanted) return;
            line.drawn = wanted;
            List<(int month, double value)> points = line.tip.history == null ? new List<(int month, double value)>() : CityHistory.Series(line.tip.history, Chart.Months);
            line.chart.gameObject.SetActive(points.Count > 1);
            if (points.Count < 2) return;
            line.drawing.SetPixels32(Chart.Draw(points, new Color32(255, 255, 255, 220), new Color32(255, 255, 255, 40)));
            line.drawing.Apply();
            SGModUIResources.SetTooltip(line.chart, Chart.Told(line.tip.history, points));
        }

        void DropCharts()
        {
            foreach (Line line in lines) Destroy(line.drawing);
            lines.Clear();
        }

        static int Place(List<string> order, Tip tip) { int place = order.IndexOf(tip.id); return place < 0 ? order.Count : place; }

        const float RowSpace = 74;

        Line NewLine(int index)
        {
            const float Text = Inner - 40 - 216 - Chart.Width - 16;
            SGModUIResources kit = SGModUIResources._;
            RectTransform row = SGModUIResources.CreateContainer(overviewPage, "Tip", 0, index * RowSpace, Inner, RowSpace - 8);
            Line line = new Line { row = row.gameObject };
            line.light = kit.CreateImage(row, null, 0, 14, 20, 42);
            line.title = kit.CreateLabel(row, "", 40, 0, Text, 36, 26);
            line.advice = kit.CreateLabel(row, "", 40, 36, Text, 32, 22);
            line.title.richText = line.advice.richText = false;
            line.advice.color = ColorManager._.darkWhiteSG;
            line.drawing = new Texture2D(Chart.Width, Chart.Height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            line.chart = SGModUIResources.CreateContainer(row, "Chart", Inner - 216 - Chart.Width, 8, Chart.Width, Chart.Height).gameObject.AddComponent<UnityEngine.UI.RawImage>();
            line.chart.texture = line.drawing;
            Told(kit.CreateButton(row, "Details", Inner - 216, 6, 120, 56, () => { if (line.tip != null) { detailed = line.tip.id; ShowTab(Page.Overview); } }, 24), "What is behind this tip: every part of it, the places on the map, and what to do");
            Told(kit.CreateButton(row, "Ask", Inner - 88, 6, 88, 56, () => AskAbout(line.tip), 24), "Ask the AI why this is so, and what you should do");
            return line;
        }

        // ---------------------------------------------------------------- The details of one tip

        // The numbers follow the game's day. Rows only come, go or move when the details open and at the start of a month, as in the overview
        void ShowDetails(bool rebuild)
        {
            nextTips = Time.unscaledTime + RefreshSeconds;
            if (!rebuild && detailDay == World._.day && detailMonth == World._.totalMonths) return;
            bool opened = rebuild;
            rebuild |= detailMonth != World._.totalMonths || detailRows.ContainsKey("none");
            detailDay = World._.day;
            detailMonth = World._.totalMonths;
            string tip = detailed;
            detailTitle.text = lines.Find(line => line.tip?.id == tip)?.tip.name ?? "";
            List<Detail> details = City.Try("details of " + tip, () => Overview.Details(tip), new List<Detail>());
            if (rebuild)
            {
                foreach (DetailRow old in detailRows.Values) { old.row.gameObject.SetActive(false); Destroy(old.row.gameObject); }
                detailRows.Clear();
                if (details.Count == 0) details.Add(new Detail { key = "none", level = Tips.Neutral, title = "No details now", text = "The game gave no numbers for this" });
            }
            foreach (Detail detail in details)
            {
                if (!detailRows.TryGetValue(detail.key, out DetailRow row))
                {
                    if (!rebuild) continue;
                    detailRows[detail.key] = row = NewDetailRow(detail.at != null);
                }
                Fill(row, detail);
            }
            if (!opened) return;
            detailScroll.StopMovement();
            detailList.anchoredPosition = Vector2.zero;
        }

        const float DetailWidth = Inner - 60, ShowWidth = 100; // Beside the scroll bar

        DetailRow NewDetailRow(bool place)
        {
            SGModUIResources kit = SGModUIResources._;
            float left = place ? 76 : 36, width = DetailWidth - left - (place ? ShowWidth + 16 : 0);
            DetailRow made = new DetailRow { row = SGModUIResources.AddRow(detailList, 64) };
            made.light = kit.CreateImage(made.row, null, left - 32, 8, 16, 28);
            made.title = kit.CreateLabel(made.row, "", left, 0, width, 40, place ? 24 : 28, TextAlignmentOptions.TopLeft, true);
            made.text = kit.CreateLabel(made.row, "", left, 40, width, 32, 22, TextAlignmentOptions.TopLeft, true);
            made.title.richText = made.text.richText = false;
            made.text.color = ColorManager._.darkWhiteSG;
            if (place) Told(kit.CreateButton(made.row, "Show", DetailWidth - ShowWidth, 4, ShowWidth, 48, () => { if (made.detail?.at != null) GoTo(made.detail.at); }, 24), "Move the camera to this place");
            return made;
        }

        static void Fill(DetailRow row, Detail detail)
        {
            row.detail = detail;
            row.light.color = Colour(detail.level);
            row.title.text = detail.title;
            row.text.text = detail.text;
            float left = detail.at != null ? 76 : 36, width = DetailWidth - left - (detail.at != null ? ShowWidth + 16 : 0);
            float title = row.title.GetPreferredValues(detail.title, width, 0).y + 4, text = detail.text == "" ? 0 : row.text.GetPreferredValues(detail.text, width, 0).y + 4;
            SGModUIResources.Place(row.title, left, 4, width, title);
            SGModUIResources.Place(row.text, left, 4 + title, width, text);
            row.row.GetComponent<UnityEngine.UI.LayoutElement>().preferredHeight = Mathf.Max(detail.at != null ? 56 : 40, title + text + 12);
        }

        static Color Colour(int level)
        {
            ColorManager colors = ColorManager._;
            return level == Tips.Act ? colors.lightRedSG : level == Tips.Look ? colors.lightGoldSG : level == Tips.Good ? colors.lightGreenSG : colors.darkWhiteSG;
        }

        // Every button of the guide says what it does
        static UnityEngine.UI.Button Told(UnityEngine.UI.Button button, string tooltip)
        {
            if (button != null) SGModUIResources.SetTooltip(button, tooltip);
            return button;
        }

        void AskAbout(Tip tip)
        {
            if (tip == null) return;
            Ask("tip", tip.name + ": " + tip.number + ". " + tip.advice + ". Why, and what should I do?", tip.at);
            ShowTab(Page.Ask);
        }

        static void GoTo(float[] at)
        {
            Vector3 point = new Vector3(at[0], 0, at[1]);
            point.y = SGModEdit.GroundHeight(point);
            Metropolis_Camera._.MoveCameraTo(point, false, 300);
        }

        // By its button or Escape. The talk and the marks of the last answer are back when the player opens it again
        void Closed()
        {
            if (open == this) open = null;
            DropTalk();
            Quiet();
            DropCharts();
            DropPlotMaps();
            spot = there = null;
            freeKeys = true;
            Draw();
        }

        // Where the window is, from the top left as in OnGUI; null when it is closed
        public static Rect? OnScreen()
        {
            if (open == null || open.window == null || !open.window.gameObject.activeInHierarchy) return null; // Also while the player hides the interface
            Canvas canvas = open.window.GetComponentInParent<Canvas>().rootCanvas;
            Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            Vector3[] corners = new Vector3[4]; // From the bottom left, clockwise
            open.window.GetWorldCorners(corners);
            Vector2 low = RectTransformUtility.WorldToScreenPoint(camera, corners[0]), high = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
            return new Rect(low.x, Screen.height - high.y, high.x - low.x, high.y - low.y);
        }

        // The game doesn't zoom with the mouse over a window. Over this one it does, except on a talk or details that are long enough to scroll
        static bool WheelIsForTheCity()
        {
            if (!(OnScreen() is Rect place)) return false;
            Vector2 mouse = Input.mousePosition;
            if (!place.Contains(new Vector2(mouse.x, Screen.height - mouse.y))) return false;
            if (open.page == Page.Overview && open.detailed == null) return true; // Nothing to scroll on the overview
            RectTransform view = open.page == Page.Ask ? open.scroll.viewport : open.page == Page.Plans ? open.planScroll.viewport : open.page == Page.Year ? open.yearScroll.viewport : open.detailScroll.viewport;
            RectTransform list = open.page == Page.Ask ? open.rows : open.page == Page.Plans ? open.planRows : open.page == Page.Year ? open.yearRows : open.detailList;
            Canvas canvas = open.window.GetComponentInParent<Canvas>().rootCanvas;
            Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            return list.rect.height <= view.rect.height + 1 || !RectTransformUtility.RectangleContainsScreenPoint(view, mouse, camera);
        }

        // Apart from the other patches: without it only this kind of zooming is missing
        public static void LetWheelThrough(Harmony harmony) =>
            harmony.Patch(AccessTools.Method(typeof(Metropolis_Camera), "HandleScrollWheelZoom"),
                new HarmonyMethod(typeof(Guide), nameof(BeforeWheel)), new HarmonyMethod(typeof(Guide), nameof(AfterWheel)));

        static void BeforeWheel(out bool __state)
        {
            __state = false;
            try { if (Raycaster.overUI && WheelIsForTheCity()) { __state = true; Raycaster.overUI = false; } }
            catch (Exception) { } // The camera must go on
        }

        static void AfterWheel(bool __state) { if (__state) Raycaster.overUI = true; }

        void AddRow(string who, string text)
        {
            if (open != this) return;
            NewRow(who + ": " + text, who == "You" ? ColorManager._.lightGoldSG : (Color?)null);
        }

        // The last steps in one row under the question. Straight after asking it says that the question is on its way
        string WorkText() => steps.Count == 0 ? Listener.Waiting(listener) : string.Join("\n", steps);

        void ShowWork()
        {
            if (open != this) return;
            if (workRow != null) { workRow.gameObject.SetActive(false); Destroy(workRow.gameObject); workRow = null; }
            if (waitingFor == null) return;
            workShown = WorkText();
            workRow = NewRow(workShown, steps.Count == 0 && listener == Listener.Is.Absent ? ColorManager._.lightRedSG : ColorManager._.darkWhiteSG);
        }

        RectTransform NewRow(string shown, Color? color)
        {
            float width = Inner - 80;
            RectTransform row = SGModUIResources.AddRow(rows, 64);
            TextMeshProUGUI label = SGModUIResources._.CreateLabel(row, "", 8, 0, width, 64, 30, TextAlignmentOptions.TopLeft, true);
            label.richText = false; // Written by an AI: shown as it is
            label.text = shown;
            if (color != null) label.color = color.Value;
            float height = Mathf.Max(48, label.GetPreferredValues(shown, width, 0).y + 16);
            SGModUIResources.Place(label, 8, 0, width, height);
            row.GetComponent<UnityEngine.UI.LayoutElement>().preferredHeight = height;
            scrollDown = 2;
            return row;
        }

        void Say(string who, string text)
        {
            talk.Add((who, text));
            if (talk.Count > Kept) talk.RemoveAt(0);
            AddRow(who, text);
        }

        void ShowStatus()
        {
            if (open != this) return;
            tabs[(int)Page.Ask].GetComponentInChildren<TextMeshProUGUI>(true).text = unread ? "Ask (new)" : "Ask Claude";
            tabs[(int)Page.Plans].GetComponentInChildren<TextMeshProUGUI>(true).text = newPlans ? "Plans (new)" : "Plans";
            clear.interactable = talk.Count > 0 || marks.Count > 0 || plans.Count > 0;
            string waiting = Listener.Status(listener, waitingFor == null ? (double?)null : Time.unscaledTime - askedAt, Time.unscaledTime - heardAt, steps.Count > 0);
            status.text = VoiceStatus() ?? Place("Here", spot) + waiting;
            ShowPlanStatus(waiting);
        }

        // ---------------------------------------------------------------- Asking

        void AskTyped()
        {
            string text = input.text.Trim();
            if (text == "") return;
            input.SetTextWithoutNotify("");
            Ask("question", text);
        }

        void Ask(string kind, string text, float[] at = null, JObject plan = null)
        {
            freeKeys = true;
            waitingFor = Guid.NewGuid().ToString("N").Substring(0, 12);
            openQuestion = text;
            askedAt = heardAt = Time.unscaledTime;
            steps.Clear();
            if (workRow != null) { workRow.gameObject.SetActive(false); Destroy(workRow.gameObject); workRow = null; }
            bool first = talk.Count == 0;
            unanswered.Add(waitingFor);
            Say("You", text);
            ShowWork();
            ShowStatus();
            runner.RequestExport(true); // The AI must see the city as it is now, also while the game is paused
            BridgeFiles.Write(Path.Combine(runner.folder, "question.json"), new Dictionary<string, object>
            {
                ["id"] = waitingFor, ["city"] = runner.city, ["kind"] = kind, ["text"] = text, ["first"] = first,
                ["light"] = mod.settings.lightMode, ["summary"] = City.Try("summary", () => Overview.Short(SpotFor(kind, at), mod.settings.fairPlay)),
                ["at"] = SpotFor(kind, at), ["there"] = there is Vector3 example ? new[] { Mathf.Round(example.x), Mathf.Round(example.z) } : null, ["plan"] = plan, ["mayBuild"] = mod.settings.acceptCommands,
                ["plots"] = kind == "plan" ? new { here = PlotAt(spot), there = PlotAt(there) } : null,
                ["month"] = World._.totalMonths, ["day"] = World._.day, ["askedAtUtc"] = DateTime.UtcNow.ToString("o")
            }, mod);
        }

        // The building the player pointed at, with its layout: the AI can't ask for it when "Accept commands" is off
        static Dictionary<string, object> PlotAt(Vector3? at)
        {
            if (!(at is Vector3 point)) return null;
            LotUnit lot = City.Lots().Where(one => one.finished && Utils.Distance2D(one.data.center, point) <= Mathf.Max(one.data.xSize, one.data.zSize) * 3).OrderBy(one => Utils.Distance2D(one.data.center, point)).FirstOrDefault();
            if (lot == null) return null;
            Dictionary<string, object> data = new Dictionary<string, object> { ["at"] = new[] { lot.data.center.x, lot.data.center.z }, ["what"] = Overview.Name(lot) };
            EditLotJob.Inspect(lot, data, out string _);
            return data;
        }

        // The place a question is about: that of the tip, or where the player pointed
        float[] SpotFor(string kind, float[] at) =>
            at != null ? new[] { Mathf.Round(at[0]), Mathf.Round(at[1]) } : kind != "tip" && spot is Vector3 here ? new[] { Mathf.Round(here.x), Mathf.Round(here.z) } : null;

        // ---------------------------------------------------------------- Another AI, without a connection: over the clipboard

        void CopyQuestion()
        {
            freeKeys = true;
            string text = input.text.Trim();
            if (text == "" && waitingFor != null) text = openQuestion;
            if (text == "") text = spot == null ? "What should I do next?" : "What should I do here?";
            string summary = City.Try("summary", () => Overview.Short(SpotFor("copy", null), mod.settings.fairPlay));
            if (summary == null) { SGModAPI.Notify("The summary could not be made. See Player.log"); return; }
            GUIUtility.systemCopyBuffer = Summary.Prompt(summary, text);
            input.SetTextWithoutNotify("");
            Say("You", text + " (copied for another AI)");
            ShowStatus();
            SGModAPI.Notify("Copied. Paste it in an AI chat, copy the answer, and press Paste the answer");
        }

        // Only here the clipboard is read. What is in it is shown and marked, nothing more
        void PasteAnswer()
        {
            freeKeys = true;
            string text = (GUIUtility.systemCopyBuffer ?? "").Trim();
            if (text == "") { SGModAPI.Notify("The clipboard is empty. Copy the answer of the other AI first"); return; }
            if (Summary.IsPrompt(text)) { SGModAPI.Notify("That is your question. Copy the answer of the other AI first"); return; }
            if (text.Length > MaxText) text = text.Substring(0, MaxText) + "...";
            (float[] min, float[] max) = Map();
            marks.Clear();
            labels.Clear();
            foreach (float[] at in Summary.Spots(text, min, max, MaxMarks))
            {
                marks.Add(OnGround(at));
                labels.Add(marks.Count.ToString());
            }
            Draw();
            Say("Other AI", text);
            ShowStatus();
        }

        static (float[], float[]) Map()
        {
            float[] min = { float.MaxValue, float.MaxValue }, max = { float.MinValue, float.MinValue };
            foreach (Terrain terrain in Terrain.activeTerrains)
            {
                Vector3 low = terrain.transform.position, high = low + terrain.terrainData.size;
                min = new[] { Mathf.Min(min[0], low.x), Mathf.Min(min[1], low.z) };
                max = new[] { Mathf.Max(max[0], high.x), Mathf.Max(max[1], high.z) };
            }
            return (min, max);
        }

        static Vector3 OnGround(float[] at)
        {
            Vector3 point = new Vector3(at[0], 0, at[1]);
            point.y = SGModEdit.GroundHeight(point) + 1;
            return point;
        }

        // An empty talk, as before the first question. The place the player pointed at and the text they are typing stay: those are for the next question
        void Clear()
        {
            freeKeys = true;
            talk.Clear();
            marks.Clear();
            labels.Clear();
            steps.Clear();
            cleared.UnionWith(unanswered);
            Quiet();
            unanswered.Clear();
            waitingFor = null;
            unread = false;
            // Without the question an AI that wasn't listening yet doesn't pick it up any more, and guide.py knows that nobody waits for the answer
            try { File.Delete(Path.Combine(runner.folder, "question.json")); }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException) { } // Being read; the answer is dropped here all the same
            workRow = null;
            DropPlans();
            if (open == this) foreach (Transform row in rows) { row.gameObject.SetActive(false); Destroy(row.gameObject); }
            Draw();
            ShowStatus();
        }

        // ---------------------------------------------------------------- The answer

        void Read()
        {
            string path = Path.Combine(runner.folder, "guide.json");
            if (!File.Exists(path)) return;
            JObject answer;
            try { answer = JObject.Parse(File.ReadAllText(path)); }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is JsonException) { return; } // Still being written
            string id = (string)answer["id"];
            if (id == null || id == lastAnswer || (string)answer["city"] != runner.city) return;
            lastAnswer = id;
            bool draft = (bool?)answer["draft"] ?? false;
            if (answer["plans"] is JArray && (draft || (string)answer["replyTo"] == null || !cleared.Contains((string)answer["replyTo"]))) StartPlanning(answer, draft);
            if (draft) return; // Only for the figures: it answers nothing
            string text = ((string)answer["text"] ?? "").Trim();
            if (text.Length > MaxText) text = text.Substring(0, MaxText) + "...";
            string progressFor = (string)answer["progressFor"];
            if (progressFor != null)
            {
                if (progressFor != waitingFor || text == "") return; // For an older question
                heardAt = Time.unscaledTime;
                steps.Add(text);
                if (steps.Count > MaxSteps) steps.RemoveAt(0);
                ShowWork();
                return;
            }
            string replyTo = (string)answer["replyTo"];
            if (replyTo != null)
            {
                if (cleared.Remove(replyTo)) return; // Only its answer: advice that comes later is new
                unanswered.Remove(replyTo);
                if (replyTo == waitingFor) { waitingFor = null; ShowWork(); }
            }

            marks.Clear();
            labels.Clear();
            foreach (JToken mark in answer["marks"] as JArray ?? new JArray())
            {
                if (marks.Count == MaxMarks || !(mark["at"] is JArray at) || at.Count != 2) continue;
                string label = (string)mark["label"] ?? "";
                marks.Add(OnGround(new[] { (float)at[0], (float)at[1] }));
                labels.Add(label.Length > MaxLabel ? label.Substring(0, MaxLabel) : label);
            }
            Draw();
            if (text == "") return;
            Say("Claude", text);
            if (!(answer["plans"] is JArray)) ReadAloud(id, text, (string)answer["language"]);
            if (open != this || page != Page.Ask) unread = !(answer["plans"] is JArray); // The plans have their own tab
        }

        readonly List<string> labels = new List<string>();

        void Draw()
        {
            drawing.Clear();
            if (open != this) return;
            for (int i = 0; i < marks.Count; i++)
            {
                drawing.Marker(marks[i], ColorManager._.lightGoldSG, 24);
                if (labels[i] != "") drawing.Label(marks[i] + Vector3.up * 15, labels[i], Color.white);
            }
            if (spot is Vector3 at) drawing.Marker(at + Vector3.up, Color.white, 10);
            if (there is Vector3 example) { drawing.Marker(example + Vector3.up, Color.white, 10); drawing.Label(example + Vector3.up * 12, "Like there", Color.white); }
            if (shown != null) DrawPlan(shown);
        }

        void ShowWhere()
        {
            if (marks.Count > 0) Metropolis_Camera._.MoveCameraTo(marks[0], false, 300);
            else SGModAPI.Notify("There is no advice with a spot on the map");
        }

        void OnDestroy()
        {
            if (open == this) open = null;
            DropTalk();
            Quiet();
            DropCharts();
            DropPlotMaps();
            drawing?.Dispose();
        }
    }
}
