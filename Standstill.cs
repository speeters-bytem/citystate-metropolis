using System;
using UnityEngine;

namespace ClaudeBridge
{
    // The game's loop for homes, jobs, schools and construction waits for a drawn frame. With the window minimized none is drawn: that loop stands still,
    // while the days, the money and the cars go on. The figures of such months say nothing about the city
    static class Standstill
    {
        const float DaySeconds = 2;         // Game time, which stands still in a pause
        static float lastPass;

        public static void Passed() => lastPass = Time.time;

        // In days; null as long as the loop runs. A round takes longer in a large city, so the last one sets the measure
        public static int? Days(float since, float usual) => since > Math.Max(60, 5 * usual) ? (int?)(int)(since / DaySeconds) : null;

        public static string[] Warnings() => Days(Time.time - lastPass, World.lastPassGameSeconds) is int days
            ? new[] { "Homes, jobs, schools and construction have stood still for " + days + " days, while time and money go on. The game window is probably minimized: bring it back up, it doesn't need to be in front." }
            : new string[0];
    }
}
