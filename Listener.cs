using System;
using System.IO;

namespace ClaudeBridge
{
    // Is an AI there? guide.py writes guide-listening.json again every 2 seconds while it waits for a question, and with everything it sends. The age of the file counts.
    // Without this the window can only say that a question was sent, also when nobody will ever read it
    public static class Listener
    {
        public enum Is { Absent, Listening, Working }

        const double Fresh = 15, Busy = 180; // Seconds. Fresh leaves the AI time to listen again after an answer

        // busy: the AI has read a question and not answered it yet. It doesn't wait for a new one then, so its signs come less often
        public static Is Now(double age, bool busy) => age < -5 ? Is.Absent : age < Fresh ? busy ? Is.Working : Is.Listening : busy && age < Busy ? Is.Working : Is.Absent;

        // null when Windows can't say it now: keep what was known
        public static Is? Read(string folder, bool busy)
        {
            string path = Path.Combine(folder, "guide-listening.json");
            try { return File.Exists(path) ? Now((DateTime.UtcNow - File.GetLastWriteTimeUtc(path)).TotalSeconds, busy) : Is.Absent; }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException) { return null; }
        }

        // The line under the talk. asked, heard: seconds since the question, and since the last sign; asked is null without an open question
        public static string Status(Is there, double? asked, double heard, bool started)
        {
            if (asked == null) return there == Is.Listening ? "Claude is listening" : there == Is.Working ? "Claude is busy" : "No AI is listening now";
            string time = Math.Floor(asked.Value) + " s";
            if (!started) return there == Is.Absent ? "No AI is listening, " + time : "Sent, " + time;
            return heard >= Busy ? "Nothing heard for " + Math.Floor(heard / 60) + " min: the AI may have stopped" : "Claude is working, " + time + (heard >= 15 ? ". Last sign " + Math.Floor(heard) + " s ago" : "");
        }

        // In the talk, while there is no answer and no step yet
        public static string Waiting(Is there) => there == Is.Absent
            ? "No AI is listening now, so nobody has read this yet. Your question is kept: start your AI and let it listen, and it answers this one first. Or press Copy for another AI and use any AI chat"
            : there == Is.Working ? "Your question is sent. Claude is still busy with something else and reads it after that" : "Your question is sent. Claude is listening and reads it now";
    }
}
