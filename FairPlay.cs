using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace ClaudeBridge
{
    // Fair play: the AI can't do what the game has no button for, and the city is paid the average tax rate of the month and pays the average service funding.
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
            public float Counted => counted;
            public bool Steady => before == counted;
            public double Average => days == 0 ? counted : sum / days;
        }

        // The same for what services cost: the game charges a whole month at the funding of its last count.
        // each: one kind of service, by building: its funding this month and its cost at full funding. paid: what the game charged for all of them. Returns what the city still owes
        public static double Owed(List<(Tax funding, double full)> each, double paid)
        {
            if (each.All(one => one.funding.Steady && Math.Abs(one.funding.Average - one.funding.Counted) < 1e-6)) return 0;
            // A change during the last count: it is not known which buildings it had passed already, so all of them together
            return each.All(one => one.funding.Steady) ? each.Sum(one => one.full * (one.funding.Average - one.funding.Counted)) : each.Sum(one => one.full * one.funding.Average) - paid;
        }

        const double Least = 1;             // A smaller difference is rounding
        static Tax[] taxes;                 // One for each group, and the land tax last
        static Dictionary<LotUnit, Tax> services = new Dictionary<LotUnit, Tax>();
        public static double settled;       // The last settlement, and the month it was for
        public static int? settledMonth;

        public static readonly HashSet<string> refused = new HashSet<string> { "swap_jobs", "rethink_trips" };

        static float[] Rates() => World._.estateManager.estates.Select(estate => estate.taxRate).Append(Budget._.landTax).ToArray();

        // After loading, the average covers the days from here on
        public static void Reset()
        {
            taxes = Rates().Select(rate => new Tax(rate)).ToArray();
            services = Funded().ToDictionary(lot => lot, lot => new Tax(Funding(lot)));
            settled = 0;
            settledMonth = null;
        }

        public static void Day() { Each((tax, rate) => tax.Day(rate)); EachService((tax, rate) => tax.Day(rate)); }
        public static void Counted() { Each((tax, rate) => tax.Count(rate)); EachService((tax, rate) => tax.Count(rate)); }

        // Power, water and waste always cost the same, and a private school is paid by the city only with vouchers
        static IEnumerable<LotUnit> Funded() => City.Lots().Where(lot => lot.rci == RCI.S && !PowerWaterWaste.IsUtility(lot.estate) && (!lot.data.IsPrivateSchool() || lot.data.privateSchoolMode == 2));

        // As a share of full funding: the slider of the building times the one of its kind
        static float Funding(LotUnit lot) => lot.data.budget / 100f * Budget._.GetGlobalFunding(lot.estate) / 100f;

        // As LotData.GetServiceCost, without the funding
        static double Full(LotUnit lot) => !lot.data.booleans[6] ? 0 : (lot.data.workers * EstateUtils.ServiceCostPerWorker(lot.data.service) + EstateUtils.ServiceCostLot(lot.data.service)) * (lot.data.booleans[1] ? 1.1 : 1) * Budget._.WageIndex();

        static void EachService(Action<Tax, float> act)
        {
            if (taxes == null) return;
            HashSet<LotUnit> now = new HashSet<LotUnit>(Funded());
            foreach (LotUnit gone in services.Keys.Where(lot => !now.Contains(lot)).ToList()) services.Remove(gone);
            foreach (LotUnit lot in now)
            {
                if (!services.TryGetValue(lot, out Tax funding)) services[lot] = funding = new Tax(Funding(lot));
                act(funding, Funding(lot));
            }
        }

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
            if (on)
                foreach (var kind in services.Where(pair => pair.Key != null && pair.Key.data != null).GroupBy(pair => pair.Key.estate))
                    due -= Owed(kind.Select(pair => (pair.Value, Full(pair.Key))).ToList(), World._.estateManager.Get(kind.Key).expenses);
            foreach (Tax tax in taxes.Concat(services.Values)) tax.NewMonth();
            if (Math.Abs(due) < Least || double.IsNaN(due) || double.IsInfinity(due)) return;
            Budget._.Charge(-due);
            settled = Math.Round(due);
            settledMonth = month;
            SGModAPI.Notify("Fair play: a tax or service funding changed last month, so its average counts. " + (due < 0 ? "-" : "+") + Math.Round(Math.Abs(due)).ToString("#,0", CultureInfo.InvariantCulture), 6);
        }
    }
}
