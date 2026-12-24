using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

namespace ClaudeBridge
{
    // The Year tab: what moved most in the last whole year, why, and one goal. It waits here and never comes up by itself
    public partial class Guide
    {
        const int YearMonths = 12, FewestMonths = 3;
        RectTransform yearRows;
        UnityEngine.UI.ScrollRect yearScroll;
        TextMeshProUGUI yearTitle;
        UnityEngine.UI.Button earlier, later;
        int yearsBack, goalOffered, yearMonth = -1;

        void MakeYearPage(RectTransform page)
        {
            SGModUIResources kit = SGModUIResources._;
            earlier = Told(kit.CreateButton(page, "Earlier", 0, 0, 160, 56, () => { yearsBack++; ShowYear(); }, 24), "The year before");
            yearTitle = kit.CreateLabel(page, "", 176, 0, Inner - 352, 56, 28, TextAlignmentOptions.Center);
            later = Told(kit.CreateButton(page, "Later", Inner - 160, 0, 160, 56, () => { yearsBack = Mathf.Max(0, yearsBack - 1); ShowYear(); }, 24), "The year after");
            yearScroll = kit.CreateScrollList(page, 0, 68, Inner, PageHeight - 68, out yearRows, 8);
        }

        // The whole game year that lies so many years back. null when the mod knows too little of it
        static YearFacts FactsOf(int back)
        {
            int to = World._.totalMonths / YearMonths * YearMonths - 1 - back * YearMonths, from = to - YearMonths;
            if (!(CityHistory.At(from) is (int first, Dictionary<string, double?> was)) || !(CityHistory.At(to) is (int last, Dictionary<string, double?> now)) || last != to || last - first < FewestMonths) return null;
            YearFacts facts = new YearFacts { from = first + 1, to = last };
            foreach (KeyValuePair<string, double?> one in was)
                if (one.Value != null && now.TryGetValue(one.Key, out double? after) && after != null) facts.figures[one.Key] = (one.Value.Value, after.Value);
            facts.diary = Diary.Between(first + 1, last).Select(one => (one.what, one.count, one.from, one.to, one.ai)).ToList();
            return facts;
        }

        static Dictionary<string, double> Latest() => CityHistory.At(World._.totalMonths - 1) is (int _, Dictionary<string, double?> row) ? row.Where(one => one.Value != null).ToDictionary(one => one.Key, one => one.Value.Value) : new Dictionary<string, double>();

        void ShowYear()
        {
            if (open != this || yearRows == null) return;
            freeKeys = true;
            yearMonth = World._.totalMonths;
            foreach (Transform row in yearRows) { row.gameObject.SetActive(false); Destroy(row.gameObject); }
            YearFacts facts = City.Try("the yearly report", () => FactsOf(yearsBack));
            earlier.interactable = City.Try("the year before", () => FactsOf(yearsBack + 1)) != null;
            later.interactable = yearsBack > 0;
            ColorManager colors = ColorManager._;
            yearTitle.text = facts == null ? "No whole year yet" : "Month " + facts.from + " to " + facts.to;
            if (facts == null) YearRow("The mod keeps the figures of every month. The report comes at the end of the first year that it knows at least " + FewestMonths + " months of", "", colors.darkWhiteSG);
            else
            {
                List<YearLine> lines = Year.Report(facts);
                foreach (YearLine line in lines) YearRow(line.name + ": " + line.was + " to " + line.now, line.why, line.good ? colors.lightGreenSG : colors.lightRedSG);
                if (lines.Count == 0) YearRow("A quiet year", "No figure moved much", colors.darkWhiteSG);
                else
                {
                    RectTransform ask = SGModUIResources.AddRow(yearRows, 60);
                    string told = string.Join("; ", lines.Select(line => line.name + " " + line.was + " to " + line.now + " (" + line.why + ")"));
                    Told(SGModUIResources._.CreateButton(ask, "Ask why", 8, 0, 240, 52, () => { Ask("year", "What happened in month " + facts.from + " to " + facts.to + ", and why? " + told); ShowTab(Page.Ask); }, 24), "Ask the AI to explain this year");
                }
            }
            if (yearsBack == 0) ShowGoal();
            yearScroll.StopMovement();
            yearRows.anchoredPosition = Vector2.zero;
        }

        void ShowGoal()
        {
            ColorManager colors = ColorManager._;
            SGModUIResources kit = SGModUIResources._;
            Goal goal = Choices.goal;
            if (goal != null && Choices.goalResult == null)
            {
                YearRow("Your goal: " + GoalNow(goal), "The report says at the end of month " + (goal.month + Choices.Wait) + " whether you made it", colors.lightGoldSG);
                RectTransform row = SGModUIResources.AddRow(yearRows, 60);
                Told(kit.CreateButton(row, "Drop this goal", 8, 0, 240, 52, () => { Choices.Take(null, mod); tipsDay = -1; ShowYear(); }, 24), "Go on without a goal, or choose another one");
                return;
            }
            if (Choices.goalResult != null) YearRow("Your last goal", Choices.goalResult, Choices.goalResult.StartsWith("Reached") ? colors.lightGreenSG : colors.lightRedSG);
            List<Goal> goals = City.Try("goals", () => Year.Goals(Latest(), World._.totalMonths), new List<Goal>());
            if (goals.Count == 0) return;
            Goal offered = goals[goalOffered % goals.Count];
            YearRow("A goal for next year: " + Year.Told(offered), "Now " + Year.N(offered.field, offered.start), colors.lightGoldSG);
            RectTransform buttons = SGModUIResources.AddRow(yearRows, 60);
            Told(kit.CreateButton(buttons, "Take it", 8, 0, 200, 52, () => { Choices.Take(offered, mod); goalOffered = 0; tipsDay = -1; ShowYear(); }, 24), "The Overview then shows how far you are");
            Told(kit.CreateButton(buttons, "Another one", 224, 0, 200, 52, () => { goalOffered++; ShowYear(); }, 24), "Offer another goal");
            Told(kit.CreateButton(buttons, "Plans for it", 440, 0, 200, 52, () => { ShowTab(Page.Plans); AskPlans("My goal for next year: " + Year.Told(offered)); }, 24), "Ask the AI for plans that bring you there");
        }

        static string GoalNow(Goal goal) => CityHistory.Now(goal.field) is double now ? Year.Progress(goal, now) : Year.Told(goal);

        void YearRow(string title, string text, Color light)
        {
            SGModUIResources kit = SGModUIResources._;
            RectTransform row = SGModUIResources.AddRow(yearRows, 64);
            kit.CreateImage(row, null, 8, 8, 16, 28).color = light;
            float width = Inner - 60 - 40, y = 0;
            foreach ((string shownText, float size, Color color) in new[] { (title, 28f, Color.white), (text, 22f, ColorManager._.darkWhiteSG) })
            {
                if (shownText == "") continue;
                TextMeshProUGUI label = kit.CreateLabel(row, "", 40, y, width, 32, size, TextAlignmentOptions.TopLeft, true);
                label.richText = false;
                label.text = shownText;
                label.color = color;
                float height = label.GetPreferredValues(shownText, width, 0).y + 6;
                SGModUIResources.Place(label, 40, y, width, height);
                y += height;
            }
            Finish(row, y + 6);
        }

        // One line under the tips: fair play and the goal
        string BottomLine() => string.Join(".  ", new[] { mod.settings.fairPlay ? "Fair play is on" : null, Choices.goal != null && Choices.goalResult == null ? "Goal: " + GoalNow(Choices.goal) : null }.Where(one => one != null));
    }
}
