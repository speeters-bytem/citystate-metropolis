using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ClaudeBridge
{
    // Two people swap jobs when that brings them closer to work together. The game only gives someone another job where there is room, and in a full
    // city the free jobs don't fit most people. A swap needs no room: both workplaces are in the same productivity bracket, and both people come with as many
    // workers and from the same income group, so every workplace keeps its number of workers. Only drivers who are at home now, and they keep the moment they leave
    static class Swap
    {
        const int Candidates = 60;  // Looked at per person, as many as the game looks at workplaces
        public class Plan { public Vector2Int[] toWork, toHome; public byte commute, transitUse; }
        class Person { public int agent; public LotHousehold household; public LotUnit home, work; public float metres; public bool done; }
        static readonly System.Random random = new System.Random();

        // The offline tests plan and place people without a road network
        public static Func<LotHousehold, Plan> plan = household =>
            TrafficNetwork._.IsPathfindSuccessful(out Vector2Int[] toWork, out Vector2Int[] toHome, out byte commute, out byte transitUse, household)
                ? new Plan { toWork = toWork, toHome = toHome, commute = commute, transitUse = transitUse } : null;
        public static Action<int, LotHousehold, Plan> place = Place;

        public static void Run(JObject command, Dictionary<string, object> data, out string error)
        {
            error = null;
            int limit = Math.Min(Math.Max((int?)command["max"] ?? 100, 1), 500);
            float least = Math.Max((float?)command["metres"] ?? 200, 50), farther = Math.Max((float?)command["farther"] ?? 100, 0);
            TrafficManager traffic = TrafficManager._;
            traffic.dataHandle.Complete();
            double drivers = 0, all = 0, before = 0, after = 0;
            var groups = new Dictionary<(int, int, int), List<Person>>();
            List<Person> people = new List<Person>();
            for (int i = 0; i < traffic.allAgents_nextAvailableIndex; i++)
            {
                TrafficAgent agent = TrafficManager.allAgents[i];
                if (agent.householdType != 0 || agent.commute != 0 || agent.state == AgentState.Empty || !LotManager._.TryGetAgentHousehold(agent, out LotHousehold household)) continue;
                LotUnit home = LotManager._.GetLot(household.homeLotIndex), work = LotManager._.GetLot(household.workLotIndex);
                if (home == null || work == null) continue;
                float metres = Utils.Distance2D(home.data.center, work.data.center);
                drivers++;
                all += metres;
                if (agent.state != AgentState.Parked || !agent.goingToWork || agent.activity != Activity.None || household.workHouseholdIndex < 0) continue;
                if (work.data.state != LotState.Built || (work.rci != RCI.C && work.rci != RCI.I && work.rci != RCI.O)) continue;
                Person person = new Person { agent = i, household = household, home = home, work = work, metres = metres };
                var key = (Economy.ProductivityBracket(work), household.GetWorkingMembers(household.members), (int)home.estate);
                if (!groups.TryGetValue(key, out List<Person> group)) groups[key] = group = new List<Person>();
                group.Add(person);
                people.Add(person);
            }
            int swaps = 0, noRoute = 0;
            foreach (Person one in people.OrderByDescending(person => person.metres)) // The longest trips first
            {
                if (swaps >= limit) break;
                if (one.done) continue;
                List<Person> group = groups[(Economy.ProductivityBracket(one.work), one.household.GetWorkingMembers(one.household.members), (int)one.home.estate)];
                Person best = null;
                float gain = least;
                for (int look = 0; look < Candidates; look++)
                {
                    Person other = group[random.Next(group.Count)];
                    if (other.done || other.work == one.work || other.home == one.home) continue;
                    float mine = Utils.Distance2D(one.home.data.center, other.work.data.center), theirs = Utils.Distance2D(other.home.data.center, one.work.data.center);
                    if (mine >= one.metres || theirs > other.metres + farther || one.metres + other.metres - mine - theirs < gain) continue;
                    gain = one.metres + other.metres - mine - theirs;
                    best = other;
                }
                if (best == null) continue;
                one.done = best.done = true;
                LotHousehold first = one.household, second = best.household;
                first.workLotIndex = best.household.workLotIndex;
                second.workLotIndex = one.household.workLotIndex;
                Plan firstPlan = plan(first), secondPlan = firstPlan == null ? null : plan(second); // Both routes first: nothing has changed when one fails
                if (secondPlan == null) { noRoute++; continue; }
                first = one.household;
                second = best.household;
                LotManager._.MoveHouseholdToJob(ref first, best.work);
                LotManager._.MoveHouseholdToJob(ref second, one.work);
                place(one.agent, first, firstPlan);
                place(best.agent, second, secondPlan);
                swaps++;
                before += one.metres + best.metres;
                after += one.metres + best.metres - gain;
            }
            data["swaps"] = swaps; data["atHomeNow"] = people.Count; data["noRoute"] = noRoute; data["drivers"] = drivers;
            data["metresToWorkBefore"] = drivers == 0 ? 0 : Math.Round(all / drivers); data["metresToWorkAfter"] = drivers == 0 ? 0 : Math.Round((all - before + after) / drivers);
        }

        // As the game does it after giving someone a better job (RefreshCommutePath), but without a new wait
        static void Place(int index, LotHousehold household, Plan route)
        {
            TrafficManager traffic = TrafficManager._;
            TrafficAgent agent = TrafficManager.allAgents[index];
            int leaves = agent.waitUntilTick;
            agent.FreeParkingSlot(ref agent, LotManager.lots[household.homeLotIndex]);
            agent.state = AgentState.Empty;
            agent.isVisible = false;
            TrafficManager.allAgents[index] = agent;
            traffic.RemovePath(agent.homePathIndex);
            traffic.RemovePath(agent.workPathIndex);
            traffic.RemoveAgent(index);
            TrafficNetwork._.CreateTrafficAgent(household, route.toWork, route.toHome, (Commute)route.commute, route.transitUse, false);
            int now = LotManager.lots[household.homeLotIndex].data.households[household.homeHouseholdIndex].allAgentsIndex;
            agent = TrafficManager.allAgents[now];
            agent.waitUntilTick = leaves;
            TrafficManager.allAgents[now] = agent;
        }
    }
}
