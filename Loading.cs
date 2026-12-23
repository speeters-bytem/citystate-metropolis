using System;
using UnityEngine;

namespace ClaudeBridge
{
    // A save keeps everyone who is out shopping as "at home". While loading, the game sends a third of them there, a third back, and leaves a third
    // in the shop. In a running city nearly all of them are in the shop, so a load puts thousands of extra cars on the road at once, at random
    // places and also in the middle of crossings: that locks the city. This parks those cars at their shop, the way the game does it for the last third.
    // Commuters, people on foot and those already in a shop stay as the game loaded them.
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

        public static bool OnTheRoad(in TrafficAgent agent) =>
            agent.state == AgentState.Active && agent.householdType == 0 && agent.commute == (byte)Commute.Car && agent.activity != Activity.None && !Activities.IsPlace(agent.activity);
    }
}
