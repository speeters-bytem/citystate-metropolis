using System;
using UnityEngine;

namespace ClaudeBridge
{
    // A save keeps everyone who is out shopping as "at home". While loading, the game sends a third of them there, a third back, and leaves a third
    // in the shop. In a running city nearly all of them are in the shop, so a load puts thousands of extra cars on the road at once, at random
    // places and also in the middle of crossings: that locks the city. This parks those cars at their shop, the way the game does it for the last third.
    // People on foot and those already in a shop stay as the game loaded them. Parked commuters only get another moment to leave.
    static class Loading
    {
        public static int parked; // Of this loaded city

        // Right after loading, before the first car moves
        public static void KeepShoppersInside()
        {
            parked = 0;
            TrafficManager traffic = TrafficManager._;
            traffic.dataHandle.Complete(); // The game's own threads read the cars
            int count = Math.Min(TrafficManager.allAgents.Length, traffic.allAgents_nextAvailableIndex);
            for (int i = 0; i < count; i++)
            {
                TrafficAgent agent = TrafficManager.allAgents[i];
                if (!OnTheRoad(agent) || !LotManager._.TryGetAgentHousehold(agent, out LotHousehold household)) continue;
                LotUnit shop = LotManager._.GetLot(agent.activityTarget);
                if (shop == null || RoadManager._.GetRoad(shop.data.accessAllRoadsIndex) == null) continue;
                if (agent.streetParkingRoad >= 0) agent.FreeParkingSlot(ref agent, shop); // Claimed for the end of the trip

                household.workPathIndex = agent.workPathIndex; // The way to the shop and back; the household itself keeps the way to work
                household.homePathIndex = agent.homePathIndex;
                household.goingToWork = false;
                household.pathIndex = 0;
                household.percentTraveled = 0;
                TrafficAgent inside = new TrafficAgent(household, false, agent.activity, agent.activityTarget);
                inside.waitUntilTick = TrafficManager.gameTick + Activities._.StayTicks(agent.activity, true); // Somewhere in their stay: they leave spread out
                inside.tripChosen = true;
                TrafficManager.allAgents[i] = inside;
                parked++;
            }
        }

        // A parked commuter stays 6 to 12 months. While loading, the game lets everyone leave somewhere in the next 12 months instead: a quarter
        // fewer trips than in a running city for half a year, and then a wave of extra ones around month 12. This gives each of them what is left
        // of a stay in a running city: long stays are met more often there, and any moment of a stay is as likely as another
        public static int SpreadDepartures()
        {
            TrafficManager._.dataHandle.Complete();
            int spread = 0, count = Math.Min(TrafficManager.allAgents.Length, TrafficManager._.allAgents_nextAvailableIndex);
            float longest = TrafficManager.framesParked, shortest = longest / 2;
            for (int i = 0; i < count; i++)
            {
                TrafficAgent agent = TrafficManager.allAgents[i];
                bool parked = agent.state == AgentState.Local || agent.state == AgentState.Parked;
                bool visiting = agent.activity != Activity.None && !agent.goingToWork; // Has the stay of a shop or a place
                if (!parked || visiting || agent.waitUntilTick <= TrafficManager.gameTick || agent.waitUntilTick > TrafficManager.gameTick + longest) continue;
                float stay = Mathf.Sqrt(Mathf.Lerp(shortest * shortest, longest * longest, UnityEngine.Random.value));
                agent.waitUntilTick = TrafficManager.gameTick + 1 + (int)(stay * UnityEngine.Random.value);
                TrafficManager.allAgents[i] = agent;
                spread++;
            }
            return spread;
        }

        public static bool OnTheRoad(in TrafficAgent agent) =>
            agent.state == AgentState.Active && agent.householdType == 0 && agent.commute == (byte)Commute.Car && agent.activity != Activity.None && !Activities.IsPlace(agent.activity);
    }
}
