using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

// Trees, benches and other props the player can place. The game counts each as greenery for the homes around it
namespace ClaudeBridge
{
    static class Props
    {
        const double Price = 60;                // As the game's prop tool
        const float MonthlyUpkeepPerWeight = 20; // Before the wage index

        // prop: a name or index from propTypes in state.json. at: one point, or points: several. rotation in degrees
        public static int Add(JObject command, List<Vector3> points, double balance, bool mayBorrow, Dictionary<string, object> data, out string error)
        {
            List<PropDefinition> types = PropsLibrary._.playerProps;
            string name = (string)command["prop"];
            int type = int.TryParse(name, out int number) ? number : types.FindIndex(candidate => candidate.prefab != null && candidate.prefab.name == name);
            if (type < 0 || type >= types.Count || types[type].prefab == null) { error = "No prop '" + name + "'. See propTypes in state.json."; return 0; }
            if (Price * points.Count > ((double?)command["maxCost"] ?? double.MaxValue)) { error = "It costs " + Price * points.Count + ", more than maxCost."; return 0; }
            if (Price * points.Count > balance && !mayBorrow) { error = "It costs " + Price * points.Count + " and the city has " + Math.Round(balance) + "."; return 0; }

            int placed = 0;
            List<object> refused = new List<object>();
            string last = null;
            foreach (Vector3 point in points)
            {
                PropData prop = new PropData { propIndex = (short)type, position = point, rotation = (float?)command["rotation"] ?? 0, contentID = SGModManager.GetPropID(type) };
                if (SGModEdit.TryAddProp(prop, out GameObject _, out last)) placed++;
                else refused.Add(new[] { Math.Round(point.x, 1), Math.Round(point.z, 1) });
            }
            data["placed"] = placed;
            if (refused.Count > 0) data["blocked"] = refused;
            data["monthlyUpkeep"] = Math.Round(placed * types[type].Weight() * MonthlyUpkeepPerWeight * Budget._.WageIndex(), 2);
            error = placed > 0 ? null : last;
            return placed;
        }

        public static double Cost(int placed) => placed * Price;

        public static void Remove(Vector3 at, float radius, Dictionary<string, object> data, out string error)
        {
            List<GameObject> found = new List<GameObject>();
            foreach (PropEntry entry in DataManager._.allProps)
                if (Vector2.Distance(new Vector2(entry.data.position.x, entry.data.position.z), new Vector2(at.x, at.z)) <= radius) found.Add(entry.go);
            error = found.Count == 0 ? "No placed prop within " + radius + " m." : null;
            int removed = 0;
            foreach (GameObject prop in found) if (SGModEdit.TryRemoveProp(prop, out PropData _, out error)) removed++;
            data["removed"] = removed;
        }

        public static object Types() => PropsLibrary._.playerProps.Select((type, i) =>
        {
            Vector3 size = type.prefab != null && type.prefab.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null ? filter.sharedMesh.bounds.size : Vector3.zero;
            return new { index = i, name = type.prefab == null ? null : type.prefab.name, size = new[] { Math.Round(size.x, 1), Math.Round(size.y, 1), Math.Round(size.z, 1) }, weight = Math.Round(type.Weight(), 2), parkKind = type.parkKind.ToString() };
        }).ToArray();
    }
}
