using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ClaudeBridge
{
    // Voice in the guide window, the part without the game. The speech itself is in voice.ps1, which the player starts: the mod never starts a program, and only exchanges files with it
    public static class Speech
    {
        const int Longest = 600; // Characters that are read aloud
        const double Fresh = 6; // Seconds. The helper writes voice-ready.json every 2 seconds

        public struct Helper { public bool there, ears, voice, reading; public string note, deaf; }

        // null when Windows can't say it now: keep what was known
        public static Helper? Read(string folder)
        {
            string path = Path.Combine(folder, "voice-ready.json");
            try
            {
                if (!File.Exists(path) || Math.Abs((DateTime.UtcNow - File.GetLastWriteTimeUtc(path)).TotalSeconds) > Fresh) return new Helper();
                JObject data = JObject.Parse(File.ReadAllText(path));
                return new Helper { there = true, ears = (bool?)data["ears"] ?? false, voice = (bool?)data["voice"] ?? false, reading = (bool?)data["reading"] ?? false, note = (string)data["note"], deaf = (string)data["deaf"] };
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is JsonException) { return null; }
        }

        // What the helper says about this press; the state is null as long as it says nothing about it
        public static (string state, string text, string error) Heard(string folder, string press)
        {
            try
            {
                string path = Path.Combine(folder, "voice-heard.json");
                if (!File.Exists(path)) return (null, "", "");
                JObject data = JObject.Parse(File.ReadAllText(path));
                return (string)data["id"] == press ? ((string)data["state"], ((string)data["text"] ?? "").Trim(), ((string)data["error"] ?? "").Trim()) : (null, "", "");
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is JsonException) { return (null, "", ""); }
        }

        // After what the player already typed
        public static string Join(string typed, string heard, int most)
        {
            string all = (typed.TrimEnd() + " " + heard).Trim();
            return all.Length > most ? all.Substring(0, most) : all;
        }

        // What is said in place of coordinates, and of the rest of a long answer. In other languages the numbers are read, and a long answer just ends
        static readonly Dictionary<string, (string spot, string rest)> Words = new Dictionary<string, (string, string)>
        {
            ["en"] = ("the marked spot", "The rest is in the window."),
            ["nl"] = ("de gemarkeerde plek", "De rest staat in het venster."),
            ["fr"] = ("l'endroit marqué", "La suite est dans la fenêtre."),
            ["de"] = ("die markierte Stelle", "Der Rest steht im Fenster."),
            ["es"] = ("el lugar marcado", "El resto está en la ventana.")
        };

        // An answer as one would say it: coordinates are for the eye, and marked on the ground. The language is a code such as nl or nl-BE; without one it is taken for English
        public static string Spoken(string text, string language = null)
        {
            Words.TryGetValue(string.IsNullOrEmpty(language) ? "en" : language.ToLowerInvariant().Split('-', '_')[0], out (string spot, string rest) words);
            if (words.spot != null) text = Regex.Replace(text, @"\(?\bx\s*[=:]?\s*[-−]?\d+(?:\.\d+)?\s*(?:,|and|en|et|und|y)?\s*z\s*[=:]?\s*[-−]?\d+(?:\.\d+)?\)?", words.spot, RegexOptions.IgnoreCase);
            text = Regex.Replace(Regex.Replace(text, @"[*_#`|]+", " "), @"\s+", " ").Trim();
            if (text.Length <= Longest) return text;
            Match end = new Regex(@"[.!?](?=\s)").Match(text, Longest); // To the end of that sentence
            return end.Success ? text.Substring(0, end.Index + 1) + (words.rest == null ? "" : " " + words.rest) : text;
        }

        public static string Status(string state, bool held) =>
            !held || state == "working" ? "Working out what you said" : state == "listening" ? "Listening. Let go when you are done" : "Starting the microphone";
    }
}
