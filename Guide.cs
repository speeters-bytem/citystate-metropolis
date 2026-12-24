using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;

namespace ClaudeBridge
{
    // Guidance inside the game: the player asks in a window, the AI answers there and marks the spots, the player builds.
    // question.json goes out, guide.json comes in. Nothing here can change the city, and it works with "Accept commands" off
    public class Guide : MonoBehaviour
    {
        const float PollSeconds = 0.5f, SlowSeconds = 180;
        const int MaxText = 2000, MaxMarks = 8, MaxLabel = 40, Kept = 20;
        const float Width = 1100, Height = 1100, Inner = Width - 96;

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

        public void Init(BridgeMod mod, BridgeRunner runner, SGModKey key)
        {
            this.mod = mod;
            this.runner = runner;
            this.key = key;
            drawing = new SGModDraw();
        }

        void Update()
        {
            if (!mod.settings.guide || runner.city == null || DataManager._ == null || DataManager._.operationActive) return;
            try
            {
                if (key.Down)
                {
                    if (!Raycaster.overUI && Raycaster.targetTerrain != null) { spot = Raycaster.hit.point; Draw(); }
                    Open();
                }
                if (Time.unscaledTime >= nextPoll) { nextPoll = Time.unscaledTime + PollSeconds; Read(); ShowStatus(); }
                // The list knows its new height one frame after a row was added
                if (scrollDown > 0 && --scrollDown == 0 && scroll != null) scroll.verticalNormalizedPosition = 0;
            }
            catch (Exception exception) { mod.LogError("Guide: " + exception); nextPoll = Time.unscaledTime + 10; }
        }

        // ---------------------------------------------------------------- The window

        void Open()
        {
            if (window != null) { ShowStatus(); return; }
            SGModUIResources kit = SGModUIResources._;
            window = kit.CreateWindow("Claude, your guide", Width, Height, out RectTransform content);
            window.anchorMin = window.anchorMax = window.pivot = new Vector2(1, 0.5f); // At the right, so that the city stays in view
            window.anchoredPosition = new Vector2(-60, 0);
            scroll = kit.CreateScrollList(content, 0, 0, Inner, 620, out rows);
            status = kit.CreateLabel(content, "", 0, 632, Inner, 48, 26);
            input = kit.CreateInput(content, "", 0, 692, Inner - 216, 64, TMP_InputField.ContentType.Standard, text =>
            {
                if (Input.GetKey(KeyCode.Return) || Input.GetKey(KeyCode.KeypadEnter)) AskTyped(); // Not when the player only clicks elsewhere
            });
            input.characterLimit = 500;
            kit.CreateButton(content, "Ask", Inner - 200, 692, 200, 64, AskTyped);
            float half = (Inner - 16) / 2;
            kit.CreateButton(content, "What should I do next?", 0, 772, half, 64, () => Ask("next", "What should I do next?"));
            kit.CreateButton(content, "What should I do here?", half + 16, 772, half, 64, () =>
            {
                if (spot == null) SGModAPI.Notify("Point at the ground and press " + SGInput._.FormatInputKey(key.key) + " first");
                else Ask("here", "What should I do here?");
            });
            kit.CreateButton(content, "Done, check it", 0, 852, half, 64, () => Ask("done", "Done, check it"));
            kit.CreateButton(content, "Show me where", half + 16, 852, half, 64, ShowWhere);
            foreach ((bool player, string text) in talk) AddRow(player, text);
            scrollDown = 2;
            ShowStatus();
        }

        void AddRow(bool player, string text)
        {
            if (window == null) return;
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
            if (window == null) return;
            string place = spot is Vector3 at ? "Here = x " + Mathf.RoundToInt(at.x) + ", z " + Mathf.RoundToInt(at.z) + ".  " : "";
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

        void Ask(string kind, string text)
        {
            waitingFor = Guid.NewGuid().ToString("N").Substring(0, 12);
            askedAt = Time.unscaledTime;
            Say(true, text);
            ShowStatus();
            runner.RequestExport(true); // The AI must see the city as it is now, also while the game is paused
            BridgeFiles.Write(Path.Combine(runner.folder, "question.json"), new Dictionary<string, object>
            {
                ["id"] = waitingFor, ["city"] = runner.city, ["kind"] = kind, ["text"] = text,
                ["at"] = spot is Vector3 at ? new[] { Mathf.Round(at.x), Mathf.Round(at.z) } : null,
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
            if (window == null) SGModAPI.Notify("Claude has advice: press " + SGInput._.FormatInputKey(key.key), 6);
        }

        readonly List<string> labels = new List<string>();

        void Draw()
        {
            drawing.Clear();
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

        void OnDestroy() => drawing?.Dispose();
    }
}
