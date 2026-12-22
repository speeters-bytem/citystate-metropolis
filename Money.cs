using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ClaudeBridge
{
    // Game speed, the sovereign fund and the loan, all through the game's own buttons, and a guard that pauses the game before the money runs out
    static class Money
    {
        static int warnedMonth = -1;
        public static string alarm;

        public static void SetSpeed(JObject command, Dictionary<string, object> data, out string error)
        {
            int speed = (int?)command["speed"] ?? -1;
            if (speed < 0 || speed > 3) { error = "speed must be 0 (pause), 1, 2 or 3."; return; }
            if (!DataUI._.cityApproved) { error = "The city isn't started yet."; return; }
            data["was"] = MainInterface._.gameSpeed;
            MainInterface._.SetGameSpeed(speed);
            if (speed > 0) alarm = null;
            error = null;
        }

        // amount above 0 deposits, below 0 withdraws. The game moves the amount set on its own button, so that is set for the moment and put back
        public static void MoveFund(JObject command, Dictionary<string, object> data, out string error)
        {
            Budget budget = Budget._;
            int amount = (int?)command["amount"] ?? 0, invest = budget.investAmount, withdraw = budget.withdrawAmount;
            if (amount == 0) { error = "Give amount: above 0 deposits, below 0 withdraws."; return; }
            if (amount > budget.balance) { error = "The balance is " + Math.Round(budget.balance) + "."; return; }
            if (-(double)amount > budget.reservesTotal) { error = "The fund holds " + Math.Round(budget.reservesTotal) + "."; return; }
            double before = budget.reservesTotal;
            try
            {
                if (amount > 0) { budget.investAmount = amount; budget.BuyReserves(); }
                else { budget.withdrawAmount = -amount; budget.SellReserves(); }
            }
            finally { budget.investAmount = invest; budget.withdrawAmount = withdraw; }
            Finish(data);
            error = budget.reservesTotal == before ? "The game refused it." : null;
        }

        public static void Repay(JObject command, Dictionary<string, object> data, out string error)
        {
            Budget budget = Budget._;
            int amount = (int?)command["amount"] ?? 0, was = budget.repayAmount;
            if (amount <= 0) { error = "Give amount: how much of the loan to repay."; return; }
            if (budget.debtTotal <= 0) { error = "There is no loan."; return; }
            if (Math.Min(amount, budget.debtTotal) > budget.balance) { error = "The balance is " + Math.Round(budget.balance) + "."; return; }
            bool done;
            try { budget.repayAmount = amount; done = budget.RepayLoan(); }
            finally { budget.repayAmount = was; }
            Finish(data);
            error = done ? null : "The game refused it.";
        }

        static void Finish(Dictionary<string, object> data)
        {
            MainInterface._.UpdateBalance();
            data["balance"] = Math.Round(Budget._.balance); data["fund"] = Math.Round(Budget._.reservesTotal); data["loan"] = Math.Round(Budget._.debtTotal);
        }

        // Once a month: pauses when the city loses money and the cash lasts less than the given number of months
        public static void Guard(int month, float monthsLeft)
        {
            Budget budget = Budget._;
            if (budget == null || month == warnedMonth || Time.timeScale == 0 || budget.monthlyCashFlow >= 0) return;
            double left = budget.balance / -budget.monthlyCashFlow;
            if (left >= monthsLeft) return;
            warnedMonth = month;
            alarm = "Paused: the city loses " + Math.Round(-budget.monthlyCashFlow) + " a month and the cash lasts " + Math.Max(0, Math.Round(left, 1)) + " months.";
            MainInterface._.SetGameSpeed(0);
        }
    }
}
