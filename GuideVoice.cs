using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ClaudeBridge
{
    // Voice in the guide window: hold to talk, and answers read aloud. It can only fill the Ask field: it never presses Ask, and never builds. See Speech.cs and voice.ps1
    public partial class Guide
    {
        const float VoiceBeat = 0.5f, VoicePoll = 0.1f, VoicePatience = 7, WorkPatience = 45; // Seconds

        SGModKey talkKey;
        Speech.Helper helper;                // What voice.ps1 can do, if it runs
        UnityEngine.UI.Button talkButton;
        string press;                       // The id of the press that is held, or whose text is still to come
        bool held, byKey;
        string pressState;
        float releasedAt, nextBeat, nextHeard, noteUntil;
        string voiceNote;                   // Why nothing came of the last press
        string sayId, sayText, sayLanguage; // The answer that is read aloud
        string lastNote;                    // What the helper lacks, shown once
        bool answersKnown;                  // The answer that was there when the city was loaded is old

        class HoldButton : MonoBehaviour, IPointerDownHandler
        {
            public Action pressed;
            public void OnPointerDown(PointerEventData data) { if (data.button == PointerEventData.InputButton.Left) pressed(); }
        }

        void MakeTalkButton(RectTransform content)
        {
            talkButton = Told(SGModUIResources._.CreateButton(content, "Hold to talk", Inner - 416, 384, 200, 56, () => { }, 26),
                "Hold this and ask. Let go, check the text, and press Ask: nothing is sent by itself. The microphone is only on while you hold it. Holding " + SGInput._.FormatInputKey(talkKey.key) + " does the same");
            talkButton.gameObject.AddComponent<HoldButton>().pressed = () => { if (helper.reading && sayId != null) Quiet(); else if (mod.settings.talk) StartTalking(false); };
            ShowTalkButton();
        }

        // Nothing about voice as long as both options are off
        void ShowTalkButton()
        {
            if (open != this || talkButton == null) return;
            bool on = mod.settings.talk || mod.settings.readAloud, reads = helper.there && helper.reading && sayId != null;
            bool shown = on && (reads || mod.settings.talk || !helper.there);
            talkButton.GetComponentInChildren<TextMeshProUGUI>(true).text = reads ? "Stop reading" : helper.there ? "Hold to talk" : "Voice is off";
            talkButton.interactable = reads || helper.there && helper.ears;
            if (talkButton.gameObject.activeSelf != shown) talkButton.gameObject.SetActive(shown);
            SGModUIResources.Place(input, 0, 384, Inner - (shown ? 432 : 216), 56);
        }

        void LookForHelper()
        {
            helper = mod.settings.talk || mod.settings.readAloud ? Speech.Read(runner.folder) ?? helper : new Speech.Helper();
            if (helper.note != lastNote && !string.IsNullOrEmpty(helper.note) && mod.settings.readAloud) { Note(helper.note); ShowStatus(); }
            lastNote = helper.note;
            ShowTalkButton();
        }

        void WorkOnVoice()
        {
            float now = Time.unscaledTime;
            if (open == this && mod.settings.talk && talkKey.Down) StartTalking(true); // Never without the window: the microphone always shows
            if (held)
            {
                if (!mod.settings.talk || !(byKey ? Input.GetKey(talkKey.key) : Input.GetMouseButton(0))) StopTalking();
                else if (now >= nextBeat) WriteVoice();
            }
            if (press == null || now < nextHeard) return;
            nextHeard = now + VoicePoll;
            (string state, string text, string error) = Speech.Heard(runner.folder, press);
            if (state == "done" || state == "error")
            {
                bool still = held;
                held = false;
                press = null;
                if (still) WriteVoice();
                if (state == "error") Note("No voice: " + error);
                else if (text == "") Note("I didn't catch that");
                else input.SetTextWithoutNotify(Speech.Join(input.text, text, input.characterLimit));
            }
            else if (!held && now - releasedAt > (state == "working" ? WorkPatience : VoicePatience))
            {
                press = null;
                Note("The voice helper doesn't answer");
            }
            else if (state == pressState) return;
            pressState = state;
            ShowStatus();
        }

        void StartTalking(bool withKey)
        {
            if (held) return;
            if (!helper.there || !helper.ears)
            {
                Note(helper.there ? string.IsNullOrEmpty(helper.deaf) ? "The voice helper can't listen on this PC" : helper.deaf : "Start voice.ps1 to talk. See the guide");
                ShowStatus();
                return;
            }
            if (page != Page.Ask) ShowTab(Page.Ask);
            held = true;
            byKey = withKey;
            press = Guid.NewGuid().ToString("N").Substring(0, 12);
            pressState = voiceNote = null;
            sayId = null; // Or it hears itself
            nextHeard = 0;
            WriteVoice();
            ShowStatus();
        }

        // The key is up: the microphone closes, and the text comes a moment later
        void StopTalking()
        {
            if (!held) return;
            held = false;
            releasedAt = Time.unscaledTime;
            WriteVoice();
            ShowStatus();
        }

        // Only answers of the AI that came while the player was here
        void ReadAloud(string id, string text, string language)
        {
            if (!mod.settings.readAloud || !answersKnown || !helper.there || !helper.voice || held) return;
            sayId = id;
            sayText = Speech.Spoken(text, language);
            sayLanguage = language;
            WriteVoice();
        }

        // The window closes: what was being said is dropped
        void DropTalk()
        {
            StopTalking();
            press = null;
            voiceNote = null;
        }

        void Quiet()
        {
            if (sayId == null) return;
            sayId = null;
            helper.reading = false;
            WriteVoice();
            ShowTalkButton();
        }

        void WriteVoice()
        {
            nextBeat = Time.unscaledTime + VoiceBeat;
            BridgeFiles.Write(Path.Combine(runner.folder, "voice.json"), new Dictionary<string, object>
            {
                ["listen"] = held ? press : null, ["say"] = sayId == null ? null : new { id = sayId, text = sayText, language = sayLanguage }
            }, mod);
        }

        void Note(string text) { voiceNote = text; noteUntil = Time.unscaledTime + 5; }

        // In place of the status line, while there is something to say about it
        string VoiceStatus() => press != null ? Speech.Status(pressState, held) : voiceNote != null && Time.unscaledTime < noteUntil ? voiceNote : null;
    }
}
