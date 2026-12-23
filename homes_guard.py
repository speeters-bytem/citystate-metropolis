"""Refuses new homes when the city isn't ready for them. bridge.py runs it before every batch that zones homes.

Checks, for cities of 5,000 residents and more:
  1. the traffic score is at least 90;
  2. enough jobs within 1,200 m: at least 40 per 100 residents, new homes included. Filled jobs count, open jobs
     only as far as businesses still have demand;
  3. at least two separate ways from the street to the jobs, over roads that exist already;
  4. a small group: at most 1,700 people (about ten lots of six floors) per batch;
  5. at least four game months since the last group.

  python homes_guard.py X Z LOTS [FLOORS]     try a spot without building
"""
import json
import math
import sys
from collections import deque
from pathlib import Path

MIN_TRAFFIC, MIN_POPULATION = 90, 5000
JOB_RADIUS, JOBS_PER_RESIDENT = 1200, 0.40
MAX_PEOPLE, MONTHS_BETWEEN = 1700, 4
PEOPLE_PER_CELL_FLOOR = 0.64    # low incomes, the fullest homes
LOG = Path(__file__).resolve().parent / "homes-log.json"
HOMES = ("LC", "MC", "UC")


def home_orders(commands):
    return [c for c in commands if c.get("type") in ("zone", "zone_row") and c.get("use") == "R" and not c.get("quote")]


def people(order):
    lots = order.get("max", 10) if order["type"] == "zone_row" else 1
    return round(lots * order.get("width", 6) * order.get("depth", 8) * order.get("maxFloors", 6) * PEOPLE_PER_CELL_FLOOR)


def road_distance(road, x, z):
    (ax, _, az), (bx, _, bz) = road["start"], road["end"]
    dx, dz = bx - ax, bz - az
    t = max(0, min(1, ((x - ax) * dx + (z - az) * dz) / max(dx * dx + dz * dz, 1e-6)))
    return math.hypot(ax + t * dx - x, az + t * dz - z)


def separate_ways(state, lots, x, z):
    """How many routes without a shared road lead from the street at x, z to streets with jobs (counts to 2)."""
    roads = {r["index"]: r for r in state["roads"]}
    home = min(roads.values(), key=lambda r: road_distance(r, x, z))
    jobs = {}
    for lot in lots:
        if lot["estate"] not in HOMES and lot["service"] == "None":
            jobs[lot["road"]] = jobs.get(lot["road"], 0) + lot["workers"]
    goals = {roads[i][end] for i, n in jobs.items() if n >= 200 and i in roads and i != home["index"] for end in ("startJunction", "endJunction")}
    links = {}
    for r in roads.values():
        if r["index"] == home["index"]:
            continue
        links.setdefault(r["startJunction"], []).append((r["endJunction"], r["index"]))
        links.setdefault(r["endJunction"], []).append((r["startJunction"], r["index"]))
    used = {}                       # road: the junction it is entered from
    ends = {home["startJunction"], home["endJunction"]}
    starts, found = {e: 1 for e in ends}, 0      # each end of the street gives one way out
    while found < 2:
        queue, came = deque(e for e in ends if starts[e]), {e: None for e in ends if starts[e]}
        goal = None
        while queue and goal is None:
            here = queue.popleft()
            if here in goals:
                goal = here
                break
            for there, road in links.get(here, []):
                if there in came or used.get(road) == here:
                    continue
                came[there] = (here, road)
                queue.append(there)
        if goal is None:
            break
        while came[goal]:
            here, road = came[goal]
            if used.get(road) == goal:
                del used[road]
            else:
                used[road] = here
            goal = here
        starts[goal] = 0
        found += 1
    return found


def problems(commands, state, lots, last_month=None):
    """Why these homes may not be built now; empty when they may."""
    orders = home_orders(commands)
    if not orders or sum(l["residents"] for l in lots) < MIN_POPULATION:
        return []
    out, new = [], sum(people(o) for o in orders)
    traffic = state["scores"]["Traffic"]
    if traffic < MIN_TRAFFIC:
        out.append(f"traffic is {traffic:.0f}, it has to be at least {MIN_TRAFFIC}")
    if new > MAX_PEOPLE:
        out.append(f"{new} new people in one batch, at most {MAX_PEOPLE}")
    if last_month is not None and 0 <= state["month"] - last_month < MONTHS_BETWEEN:
        out.append(f"the last homes are from month {last_month}, wait until month {last_month + MONTHS_BETWEEN}")
    wanted = sum(max(0, e["demand"]) for e in state["estates"] if e["type"] not in HOMES)
    for order in orders:
        x, z = order["at"]
        near = [l for l in lots if math.hypot(l["center"][0] - x, l["center"][2] - z) <= JOB_RADIUS]
        filled = sum(l["workers"] for l in near if l["estate"] not in HOMES)
        empty = sum(max(0, l["jobs"] - l["workers"]) for l in near if l["estate"] not in HOMES)
        residents = sum(l["residents"] for l in near if l["estate"] in HOMES) + new
        ratio = (filled + min(empty, wanted)) / max(1, residents)
        if ratio < JOBS_PER_RESIDENT:
            out.append(f"at {x:.0f}, {z:.0f} there are {ratio * 100:.0f} jobs per 100 residents within {JOB_RADIUS} m, at least {JOBS_PER_RESIDENT * 100:.0f} needed")
        ways = separate_ways(state, lots, x, z)
        if ways < 2:
            out.append(f"at {x:.0f}, {z:.0f} there {'is only one way' if ways else 'is no way'} to the jobs, two needed")
    return out


def last_month(city):
    return json.loads(LOG.read_text(encoding="utf-8")).get(city) if LOG.exists() else None


def remember(city, month):
    log = json.loads(LOG.read_text(encoding="utf-8")) if LOG.exists() else {}
    log[city] = month
    LOG.write_text(json.dumps(log), encoding="utf-8")


if __name__ == "__main__":
    import bridge
    x, z, n = (float(v) for v in sys.argv[1:4])
    state = bridge.read("state.json")
    found = problems([{"type": "zone_row", "use": "R", "at": [x, z], "max": int(n), "maxFloors": int(sys.argv[4]) if len(sys.argv) > 4 else 6}],
                     state, bridge.read("lots.json")["lots"], last_month(state["city"]))
    print("\n".join(found) or "Homes may be built here now.")
