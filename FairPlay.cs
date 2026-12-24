using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace ClaudeBridge
{
    // Fair play: the AI can't do what the game has no button for, and the city is paid the average tax rate of the month.
    // The game pays a whole month at the rate of its last count, so a rate raised just before payday would bring in a month of high tax, without any harm
    static class FairPlay
    {
        // One tax: what it was every day of this month, and what the last two counts used
        public class Tax
        {
            double sum;
            int days;
            float counted, before;

            public Tax(float rate) { counted = before = rate; }
            public void Day(float rate) { sum += rate; days++; }
            public void Count(float rate) { before = counted; counted = rate; }

            // What the city should get on top of what was paid. point: what one point of this tax brings in a month, worked out apart from the game's count
            public double Due(double paid, double point)
            {
                double average = days == 0 ? counted : sum / days;
                bool steady = before == counted; // Then the whole last count used one rate, and says itself what a point brings
                if (steady && Math.Abs(average - counted) < 1e-6) return 0;
                if (steady && counted > 0) point = paid / counted;
                return point * average - paid;
            }

            public void NewMonth() { sum = 0; days = 0; }
        }

        const double Least = 1;             // A smaller difference is rounding
        static Tax[] taxes;                 // One for each group, and the land tax last
        public static double settled;       // The last settlement, and the month it was for
        public static int? settledMonth;

        public static readonly HashSet<string> refused = new HashSet<string> { "swap_jobs", "rethink_trips" };

        static float[] Rates() => World._.estateManager.estates.Select(estate => estate.taxRate).Append(Budget._.landTax).ToArray();

        // After loading, the average covers the days from here on
        public static void Reset()
        {
            taxes = Rates().Select(rate => new Tax(rate)).ToArray();
            settled = 0;
            settledMonth = null;
        }

        public static void Day() => Each((tax, rate) => tax.Day(rate));
        public static void Counted() => Each((tax, rate) => tax.Count(rate));

        static void Each(Action<Tax, float> act)
        {
            if (taxes == null) return;
            float[] rates = Rates();
            for (int i = 0; i < taxes.Length && i < rates.Length; i++) act(taxes[i], rates[i]);
        }

        // Straight after the game paid. With the option off the days are still kept, so that turning it on works at once
        public static void Settle(bool on, int month)
        {
            if (taxes == null) return;
            double due = 0;
            if (on && World._.population > 0)
            {
                double[] bases = null;
                double tiles = -1;
                Estate[] estates = World._.estateManager.estates;
                for (int i = 0; i < taxes.Length; i++)
                {
                    bool land = i == estates.Length;
                    double paid = land ? Budget._.landTaxIncome : estates[i].taxIncome;
                    if (taxes[i].Due(paid, 0) == 0) continue; // Nearly always
                    if (bases == null) bases = Taxes.Bases();
                    if (tiles < 0) tiles = City.Lots().Where(lot => lot.data.residents + lot.data.workers > 0).Sum(lot => (double)lot.realtime.lotTiles);
                    due += taxes[i].Due(paid, land ? tiles : bases[i] / 100);
                }
            }
            foreach (Tax tax in taxes) tax.NewMonth();
            if (Math.Abs(due) < Least || double.IsNaN(due) || double.IsInfinity(due)) return;
            Budget._.Charge(-due);
            settled = Math.Round(due);
            settledMonth = month;
            SGModAPI.Notify("Fair play: a tax changed last month, so the city is paid its average rate. " + (due < 0 ? "-" : "+") + Math.Round(Math.Abs(due)).ToString("#,0", CultureInfo.InvariantCulture), 6);
        }
    }
}
