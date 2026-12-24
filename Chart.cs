using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace ClaudeBridge
{
    // The small charts of the overview: how a figure of the history went over the last months, without axes. The numbers are in the tooltip
    static class Chart
    {
        public const int Width = 136, Height = 52, Months = 24;
        const int Edge = 4, Thick = 2;      // Pixels free around the line, and half of its thickness

        // From the bottom left, row by row, as a texture wants them. x is the month, so a gap in the months stays a gap in time
        public static Color32[] Draw(List<(int month, double value)> points, Color32 line, Color32 below)
        {
            Color32[] pixels = new Color32[Width * Height];
            double low = points.Min(point => point.value), high = points.Max(point => point.value), middle = (low + high) / 2;
            // Without this a figure that hardly moves looks as wild as one that doubles
            double span = Math.Max(high - low, Math.Max(Math.Abs(low), Math.Abs(high)) * 0.05);
            if (span == 0) span = 1;
            int first = points[0].month, last = points[points.Count - 1].month, before = -1;
            for (int x = Edge; x < Width - Edge; x++)
            {
                double month = first + (last - first) * (double)(x - Edge) / (Width - 2 * Edge - 1);
                int next = Math.Max(1, points.FindIndex(point => point.month >= month - 1e-9));
                (int month, double value) a = points[next - 1], b = points[next];
                double value = a.value + (b.value - a.value) * (month - a.month) / (b.month - a.month);
                int y = (int)Math.Round(Height / 2.0 + (value - middle) / span * (Height - 2 * Edge - 1));
                y = Math.Max(Edge, Math.Min(Height - 1 - Edge, y));
                int from = Math.Min(y, before < 0 ? y : before) - Thick, to = Math.Max(y, before < 0 ? y : before) + Thick - 1;
                for (int row = 0; row <= to; row++) pixels[row * Width + x] = row >= from ? line : below;
                before = y;
            }
            return pixels;
        }

        public static string Told(string field, List<(int month, double value)> points)
        {
            bool share = field == "power" || field == "water" || field == "waste" || field == "fullestService";
            string N(double value) => share ? Math.Round(value * 100) + "%" : value.ToString(Math.Abs(value) < 100 ? "0.#" : "#,0", CultureInfo.InvariantCulture) + (field == "metresToWork" ? " m" : field == "unemployment" ? "%" : "");
            int months = points[points.Count - 1].month - points[0].month;
            return Name(field) + ": from " + N(points[0].value) + " to " + N(points[points.Count - 1].value) + " in " + months + (months == 1 ? " month" : " months")
                + ". Lowest " + N(points.Min(point => point.value)) + ", highest " + N(points.Max(point => point.value));
        }

        static string Name(string field)
        {
            switch (field)
            {
                case "balance": return "Money in the bank";
                case "scoreTraffic": return "Traffic score";
                case "unemployment": return "Unemployed";
                case "fullestService": return "Fullest service";
                case "emptyBuildings": return "Empty buildings";
                case "metresToWork": return "Way to work";
                case "population": return "Residents";
                default: return char.ToUpperInvariant(field[0]) + field.Substring(1) + " used";
            }
        }
    }
}
