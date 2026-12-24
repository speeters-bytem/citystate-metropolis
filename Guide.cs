using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ClaudeBridge
{
    // Guidance inside the game, in a window with two tabs. Overview: tips with their numbers, which the mod works out itself (Tips.cs), without an AI.
    // Ask Claude: the player asks, the AI answers there and marks the spots, the player builds.
    // question.json goes out, guide.json comes in. Nothing here can change the city, and it works with "Accept commands" off.
    // With the window closed nothing of it is on the screen, and with it open the mouse wheel and the keys stay the game's
    public class Guide : MonoBehaviour
    {
        const float PollSeconds = 0.5f, SlowSeconds = 180;
        const int MaxText = 2000, MaxMarks = 8, MaxLabel = 40, Kept = 20;
        const float Width = 1000, Height = 880, Inner = Width - 96, TabHeight = 76, PageHeight = Height - 168 - TabHeight;
        const float RefreshSeconds = 2;     // The overview, at most; it only changes with the game's day

        BridgeMod mod;
        BridgeRunner runner;
        SGModDraw drawing;
        SGModKey key;
        readonly List<(bool player, string text)> talk = new List<(bool, string)>();
        readonly List<Vector3> marks = new List<Vector3>();
        RectTransform window, rows;
        TMP_InputField input;
        TextMeshProUGUI status;
        UnityEngine.UI.ScrollRect scroll;
        Vector3? spot;                      // The ground under the mouse when the player pressed the key
        string lastAnswer;                  // The id of the last guide.json that was shown
        string waitingFor;                  // The id of the question without an answer
        float askedAt, nextPoll;
        int scrollDown;
        bool freeKeys;                      // Take the focus from the text field, next frame
        class Line { public Tip tip; public GameObject row; public UnityEngine.UI.Image light; public TextMeshProUGUI title, advice; public UnityEngine.UI.Button show; }
        readonly List<Line> lines = new List<Line>();
        RectTransform overviewPage, askPage;
        UnityEngine.UI.Button overviewTab, askTab;
        TextMeshProUGUI overviewNote;
        bool asking, unread;                // Which tab the player looks at, and an answer they haven't seen
        float nextTips;
        int tipsDay = -1, tipsMonth = -1;
        static Guide open;                  // The guide while its window is on the screen

        public void Init(BridgeMod mod, BridgeRunner runner, SGModKey key)
        {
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
                if (open == this && input.isFocused && Input.GetAxis("Mouse ScrollWheel") != 0) freeKeys = true;
                if (freeKeys && !EventSystem.current.alreadySelecting) { freeKeys = false; EventSystem.current.SetSelectedGameObject(null); }
                if (key.Down)
                {
                    if (!Raycaster.overUI && Raycaster.targetTerrain != null) spot = Raycaster.hit.point;
                    Open();
                    Draw();
                }
                if (Time.unscaledTime >= nextPoll) { nextPoll = Time.unscaledTime + PollSeconds; Read(); ShowStatus(); }
                if (open == this && !asking && Time.unscaledTime >= nextTips) ShowTips(false);
                // The list knows its new height one frame after a row was added
                if (scrollDown > 0 && --scrollDown == 0 && scroll != null) scroll.verticalNormalizedPosition = 0;
            }
            catch (Exception exception) { mod.LogError("Guide: " + exception); nextPoll = Time.unscaledTime + 10; }
        }

        // ---------------------------------------------------------------- The window

        void Open()
        {
            if (open == this) { ShowStatus(); return; }
            SGModUIResources kit = SGModUIResources._;
            window = kit.CreateWindow("Claude, your guide", Width, Height, out RectTransform content, Closed);
            open = this;
            window.anchorMin = window.anchorMax = window.pivot = new Vector2(1, 0.5f); // At the right, so that the city stays in view
            window.anchoredPosition = new Vector2(-60, 150); // Above the captions
            float half = (Inner - 16) / 2;
            overviewTab = kit.CreateButton(content, "Overview", 0, 0, half, 64, () => ShowTab(false));
            askTab = kit.CreateButton(content, "Ask Claude", half + 16, 0, half, 64, () => ShowTab(true));
            overviewPage = SGModUIResources.CreateContainer(content, "Overview", 0, TabHeight, Inner, PageHeight);
            askPage = SGModUIResources.CreateContainer(content, "Ask", 0, TabHeight, Inner, PageHeight);
            overviewNote = kit.CreateLabel(overviewPage, "", 0, 0, Inner, 64, 26);
            lines.Clear();
            content = askPage;
            scroll = kit.CreateScrollList(content, 0, 0, Inner, 340, out rows);
            status = kit.CreateLabel(content, "", 0, 348, Inner, 48, 26);
            input = kit.CreateInput(content, "", 0, 404, Inner - 216, 64, TMP_InputField.ContentType.Standard, text =>
            {
                if (Input.GetKey(KeyCode.Return) || Input.GetKey(KeyCode.KeypadEnter)) AskTyped(); // Not when the player only clicks elsewhere
            });
            input.characterLimit = 500;
            kit.CreateButton(content, "Ask", Inner - 200, 404, 200, 64, AskTyped);
            kit.CreateButton(content, "What should I do next?", 0, 484, half, 64, () => Ask("next", "What should I do next?"));
            kit.CreateButton(content, "What should I do here?", half + 16, 484, half, 64, () =>
            {
                if (spot == null) SGModAPI.Notify("Point at the ground and press " + SGInput._.FormatInputKey(key.key) + " first");
                else Ask("here", "What should I do here?");
            });
            kit.CreateButton(content, "Done, check it", 0, 560, half, 64, () => Ask("done", "Done, check it"));
            kit.CreateButton(content, "Show me where", half + 16, 560, half, 64, ShowWhere);
            foreach ((bool player, string text) in talk) AddRow(player, text);
            ShowTab(asking || unread);
        }

        void ShowTab(bool ask)
        {
            if (open != this) return;
            asking = ask;
            if (ask) unread = false;
            overviewPage.gameObject.SetActive(!ask);
            askPage.gameObject.SetActive(ask);
            SGModUIResources._.SetButtonColors(overviewTab, !ask);
            SGModUIResources._.SetButtonColors(askTab, ask);
            freeKeys = true;
            scrollDown = 2;
            ShowStatus();
            if (!ask) ShowTips(true);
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
                ColorManager colors = ColorManager._;
                line.light.color = line.tip.level == Tips.Act ? colors.lightRedSG : line.tip.level == Tips.Look ? colors.lightGoldSG : line.tip.level == Tips.Good ? colors.lightGreenSG : colors.darkWhiteSG;
                line.title.text = line.tip.name + ": " + line.tip.number;
                line.advice.text = line.tip.advice;
                line.show.gameObject.SetActive(line.tip.at != null);
            }
        }

        static int Place(List<string> order, Tip tip) { int place = order.IndexOf(tip.id); return place < 0 ? order.Count : place; }

        Line NewLine(int index)
        {
            const float RowSpace = 78, Text = Inner - 40 - 216;
            SGModUIResources kit = SGModUIResources._;
            RectTransform row = SGModUIResources.CreateContainer(overviewPage, "Tip", 0, index * RowSpace, Inner, RowSpace - 8);
            Line line = new Line { row = row.gameObject };
            line.light = kit.CreateImage(row, null, 0, 14, 20, 42);
            line.title = kit.CreateLabel(row, "", 40, 0, Text, 36, 26);
            line.advice = kit.CreateLabel(row, "", 40, 36, Text, 32, 22);
            line.title.richText = line.advice.richText = false;
            line.advice.color = ColorManager._.darkWhiteSG;
            line.show = kit.CreateButton(row, "Show", Inner - 208, 6, 100, 56, () => { if (line.tip?.at != null) GoTo(line.tip.at); }, 24);
            kit.CreateButton(row, "Ask", Inner - 100, 6, 100, 56, () =>
            {
                if (line.tip == null) return;
                Tip tip = line.tip;
                Ask("tip", tip.name + ": " + tip.number + ". " + tip.advice + ". Why, and what should I do?", tip.at);
                ShowTab(true);
            }, 24);
            return line;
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
            spot = null;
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

        // The game doesn't zoom with the mouse over a window. Over this one it does, except on a talk that is long enough to scroll
        static bool WheelIsForTheCity()
        {
            if (!(OnScreen() is Rect place)) return false;
            Vector2 mouse = Input.mousePosition;
            if (!place.Contains(new Vector2(mouse.x, Screen.height - mouse.y))) return false;
            if (!open.asking) return true; // Nothing to scroll on the overview
            RectTransform view = open.scroll.viewport;
            Canvas canvas = open.window.GetComponentInParent<Canvas>().rootCanvas;
            Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            return open.rows.rect.height <= view.rect.height + 1 || !RectTransformUtility.RectangleContainsScreenPoint(view, mouse, camera);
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

        void AddRow(bool player, string text)
        {
            if (open != this) return;
            float width = Inner - 80;
            string shown = (player ? "You: " : "Claude: ") + text;
            RectTransform row = SGModUIResources.AddRow(rows, 64);
            TextMeshProUGUI label = SGModUIResources._.CreateLabel(row, "", 8, 0, width, 64, 30, TextAlignmentOptions.TopLeft, true);
            label.richText = false; // Written by an AI: shown as it is
            label.text = shown;
            if (player) label.color = ColorManager._.lightGoldSG;
            float height = Mathf.Max(48, label.GetPreferredValues(shown, width, 0).y + 16);
            SGModUIResources.Place(label, 8, 0, width, height);
            row.GetComponent<UnityEngine.UI.LayoutElement>().preferredHeight = height;
            scrollDown = 2;
        }

        void Say(bool player, string text)
        {
            talk.Add((player, text));
            if (talk.Count > Kept) talk.RemoveAt(0);
            AddRow(player, text);
        }

        void ShowStatus()
        {
            if (open != this) return;
            string place = spot is Vector3 at ? "Here = x " + Mathf.RoundToInt(at.x) + ", z " + Mathf.RoundToInt(at.z) + ".  " : "";
            askTab.GetComponentInChildren<TextMeshProUGUI>(true).text = unread ? "Ask Claude (new answer)" : "Ask Claude";
            status.text = place + (waitingFor == null ? "" : Time.unscaledTime - askedAt < SlowSeconds ? "Claude is looking at your city..." : "No answer yet. Is the AI running and listening?");
        }

        // ---------------------------------------------------------------- Asking

        void AskTyped()
        {
            string text = input.text.Trim();
            if (text == "") return;
            input.SetTextWithoutNotify("");
            Ask("question", text);
        }

        void Ask(string kind, string text, float[] at = null)
        {
            freeKeys = true;
            waitingFor = Guid.NewGuid().ToString("N").Substring(0, 12);
            askedAt = Time.unscaledTime;
            Say(true, text);
            ShowStatus();
            runner.RequestExport(true); // The AI must see the city as it is now, also while the game is paused
            BridgeFiles.Write(Path.Combine(runner.folder, "question.json"), new Dictionary<string, object>
            {
                ["id"] = waitingFor, ["city"] = runner.city, ["kind"] = kind, ["text"] = text,
                ["at"] = at != null ? new[] { Mathf.Round(at[0]), Mathf.Round(at[1]) } : kind != "tip" && spot is Vector3 here ? new[] { Mathf.Round(here.x), Mathf.Round(here.z) } : null,
                ["month"] = World._.totalMonths, ["day"] = World._.day, ["askedAtUtc"] = DateTime.UtcNow.ToString("o")
            }, mod);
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
            string text = ((string)answer["text"] ?? "").Trim();
            if (text.Length > MaxText) text = text.Substring(0, MaxText) + "...";
            if ((string)answer["replyTo"] == waitingFor) waitingFor = null;

            marks.Clear();
            labels.Clear();
            foreach (JToken mark in answer["marks"] as JArray ?? new JArray())
            {
                if (marks.Count == MaxMarks || !(mark["at"] is JArray at) || at.Count != 2) continue;
                Vector3 point = new Vector3((float)at[0], 0, (float)at[1]);
                point.y = SGModEdit.GroundHeight(point) + 1;
                string label = (string)mark["label"] ?? "";
                marks.Add(point);
                labels.Add(label.Length > MaxLabel ? label.Substring(0, MaxLabel) : label);
            }
            Draw();
            if (text == "") return;
            Say(false, text);
            if (open != this || !asking) unread = true;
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
        }

        void ShowWhere()
        {
            if (marks.Count > 0) Metropolis_Camera._.MoveCameraTo(marks[0], false, 300);
            else SGModAPI.Notify("This advice has no spot on the map");
        }

        void OnDestroy()
        {
            if (open == this) open = null;
            drawing?.Dispose();
        }
    }
}
