"""Client for the Claude Bridge mod. Standard library only.

  python bridge.py path                 where the bridge files are
  python bridge.py summary              the city in a few lines
  python bridge.py roads                one line per road, most jammed first (flow 1 = free, 0 = jammed)
  python bridge.py send plan.json       send commands, wait, print what was refused
  python bridge.py probe X0 Z0 X1 Z1 STEP    terrain heights
  python bridge.py water [X0 Z0 X1 Z1 STEP]  map of the water, roads and buildings; the whole map without numbers
  python bridge.py milestones           the goals for the city's stars, with the game's own values
  python bridge.py price plan.json      what a plan would cost and take down, without doing any of it
  python bridge.py traffic              roads by load: cars arriving against what the road can take, and the queues
  python bridge.py history              roads that jammed, the first one on top: that is where it started
  python bridge.py history X Z          month by month, the road nearest to that point
  python bridge.py trend [FIELD ...]    the main figures of the city, month by month
  python bridge.py save [NAME]          a new save of the city; never writes over another
  python bridge.py tax GROUP RATE [GROUP RATE ...]    what these rates would do, without setting them

plan.json is a list of commands, or {"stopOnError": true, "commands": [...]}. See README.md.
"""
import argparse
import json
import os
import sys
import time
import uuid
from collections import Counter
from pathlib import Path

import homes_guard

HERE = Path(__file__).resolve().parent


def bridge_folder():
    if os.environ.get("CLAUDE_BRIDGE_DIR"):
        return Path(os.environ["CLAUDE_BRIDGE_DIR"])
    mod_id = json.loads((HERE / "mod.json").read_text(encoding="utf-8"))["id"]
    return Path.home() / "AppData/LocalLow/Andy Sztark/Citystate Metropolis/ModSettings" / mod_id / "bridge"


def read(name, attempts=20):
    """Reads a bridge file; the mod may be replacing it at this very moment."""
    path = bridge_folder() / name
    for attempt in range(attempts):
        try:
            return json.loads(path.read_text(encoding="utf-8"))
        except (FileNotFoundError, PermissionError):
            if attempt == attempts - 1:
                sys.exit(f"Cannot read {path}. Is a city running with the Claude Bridge mod on?")
            time.sleep(0.1)


# Commands that can tell their price without doing anything
QUOTED = {"add_road", "remove_road", "change_road", "remove_lot", "zone", "zone_row", "expand_service", "add_bus_line", "set_tax", "set_land_tax", "set_tickets", "set_school", "set_roundabout", "edit_lot",
          "add_park", "remove_park", "add_plaza", "remove_plaza", "add_pond", "add_trees", "remove_trees"}
HARMLESS = {"inspect_lot", "inspect_junction", "inspect_tip", "probe", "export", "say", "look_at"}
BIG_CHANGE = 5      # So many roads and buildings taken down at once call for a save first


def version(state):
    return tuple(int(part) for part in state.get("bridgeVersion", "0.10").split("."))


def quoted(state):
    return QUOTED | ({"set_funding"} if version(state) >= (0, 19) else set())


def needs(state, wanted):
    if version(state) < wanted:
        sys.exit(f"This needs version {'.'.join(map(str, wanted))} of the mod.")


def is_big(commands):
    real = [c for c in commands if not c.get("quote")]
    return (sum(c.get("type") in ("remove_lot", "remove_road") for c in real) >= BIG_CHANGE
            or any(c.get("type") in ("remove_park", "remove_trees") for c in real)
            or any(c.get("type") in ("change_road", "set_roundabout") and c.get("demolish") for c in real))


def save(name=None):
    """Makes a new save and returns its result; stops the program when that fails."""
    needs(read("state.json"), (0, 11))
    results = send([{"type": "save_city", **({"name": name} if name else {})}], save_first=False)
    result = (results["results"] or [{}])[0]
    if not result.get("ok"):
        sys.exit("The city was not saved: " + str(results["message"] or result.get("error")))
    return result


def send(commands, stop_on_error=False, timeout=600, save_first=True, guard_homes=True):
    """Sends commands and returns the finished results.json. Before a big demolition it saves the city, once per game month."""
    state = read("state.json")
    # An older mod ignores these and would demolish at once
    if any(c.get("type") in ("remove_lot", "remove_road") and (c.get("quote") or "maxCost" in c) for c in commands):
        needs(state, (0, 11))
    # Before 0.19 the mod carries out what it can't quote
    wrong = sorted({str(c.get("type")) for c in commands if c.get("quote")} - quoted(state) - HARMLESS)
    if wrong:
        sys.exit(f"Nothing was sent. This version of the mod can't quote {', '.join(wrong)} and could do it for real.")
    homes = homes_guard.home_orders(commands)
    if homes and guard_homes:
        found = homes_guard.problems(commands, state, read("lots.json")["lots"], homes_guard.last_month(state["city"]))
        if found:
            sys.exit("Nothing was sent. No new homes now:\n  " + "\n  ".join(found))
    if save_first and version(state) >= (0, 11) and is_big(commands) and (state.get("lastSave") or {}).get("month") != state["month"]:
        print(f"Saved first as {save('Before change month ' + str(state['month']))['name']}")
    folder = bridge_folder()
    target = folder / "commands.json"
    if target.exists():
        sys.exit(f"{target} is still waiting to be picked up. Is the city running? Delete it to start over.")
    batch = uuid.uuid4().hex[:12]
    temporary = folder / "commands.json.tmp"
    temporary.write_text(json.dumps({"batch": batch, "city": state["city"], "stopOnError": stop_on_error, "commands": commands}), encoding="utf-8")
    os.replace(temporary, target)

    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        time.sleep(0.3)
        try:
            results = json.loads((folder / "results.json").read_text(encoding="utf-8"))
        except (FileNotFoundError, PermissionError):
            continue
        if results["batch"] == batch and results["status"] != "running":
            if any(r.get("lots") and commands[r["index"]] in homes for r in results["results"]):
                homes_guard.remember(state["city"], state["month"])
            return results
    if target.exists():
        target.unlink()
        sys.exit("The game did not pick up the commands, so they were withdrawn. Is the city running, with 'Accept commands' on?")
    sys.exit("The game picked up the commands but did not finish in time. See results.json.")


def summary():
    state, lots = read("state.json"), read("lots.json")
    s, b = state["stats"], state["budget"]
    print(f"month {state['month']} day {state['day']}, exported {state['exportedAtUtc']}")
    print(f"population {s['population']}, jobs {s['businessJobs']}, unemployment {s['unemployment']:.3f}, traffic hours lost {s['trafficHoursLost']}")
    print("demand " + ", ".join(f"{k} {v:.2f}" for k, v in s["demand"].items()))
    for e in state.get("estates", []):
        print(f"  {e['type']}: demand {e['demand']:.0f} of {e['maxDemand']:.0f}, population {e['population']}, tax {e['taxRate']}%")
    if "utilities" in state:
        print("utility load (above 1 = short) " + ", ".join(f"{k} {v}" for k, v in state["utilities"].items()))
    print(f"balance {b['balance']:.0f}, monthly cash flow {b['monthlyCashFlow']:.0f}, debt {b['debtTotal']:.0f}")
    if state.get("scores"):
        print("scores " + ", ".join(f"{name} {value}" for name, value in state["scores"].items()))
    for line in warnings(state) + milestones(state):
        print(line)
    print(f"{len(state['roads'])} roads, {len(state['junctions'])} junctions, {len(lots['lots'])} lots")
    for key in ("estate", "state"):
        print(f"lots by {key}: {dict(Counter(lot[key] for lot in lots['lots']))}")
    t = state["terrains"]
    print("map " + ", ".join(f"{a} {min(x['min'][i] for x in t):.0f} to {max(x['min'][i] + x['size'][i] for x in t):.0f}" for a, i in (("x", 0), ("z", 2))))
    for line in (state.get("transit") or {}).get("lines", []):
        print(f"bus line {line}")
    print(f"cursor {state['cursor']}")


def snapshot(label):
    """Adds the city's main numbers to progress/numbers.csv, for the progress log."""
    import csv
    from datetime import datetime
    state = read("state.json")
    s, b = state["stats"], state["budget"]
    flows = [x["flowMean"] for x in state["roads"] if x.get("flowMean") is not None]
    row = {"time": datetime.now().strftime("%Y-%m-%d %H:%M:%S"), "label": label, "city": state["city"][:8], "month": state["month"], "day": state["day"],
           "population": s["population"], "jobs": s["businessJobs"], "unemployment": round(s["unemployment"], 1), "balance": round(b["balance"]),
           "cashFlow": round(b["monthlyCashFlow"]), "debt": round(b["debtTotal"]), "roads": len(state["roads"]), "lots": len(read("lots.json")["lots"]),
           "flow": round(sum(flows) / len(flows), 2) if flows else "", **{k: v for k, v in (state.get("scores") or {}).items()}}
    path = Path(__file__).parent / "progress" / "numbers.csv"
    path.parent.mkdir(exist_ok=True)
    new = not path.exists()
    with path.open("a", encoding="utf-8", newline="") as file:
        writer = csv.DictWriter(file, row)
        if new:
            writer.writeheader()
        writer.writerow(row)
    print(row)


def warnings(state):
    """Power, water and waste that run out or soon will, and from version 0.11 of the mod roads that are close to a jam."""
    return ["WARNING: " + text for text in state.get("warnings") or []]


def milestones(state=None, everything=False):
    """The goals of the next star, or of all of them. The values are the ones the game checks at the start of a month."""
    data = (state or read("state.json")).get("milestones")
    if not data:
        return ["No milestones: they need version 0.10 of the mod."]
    lines = [f"{data['earned']} of 5 stars earned" + (", and no more to earn because cheats were used" if data["blockedByCheats"] else "")]
    for goal in data["goals"]:
        if everything or goal["milestone"] == data["earned"] + 1:
            value = "unknown" if goal["value"] is None else f"{goal['value']:g}"
            lines.append(f"  star {goal['milestone']}: {'done' if goal['met'] else 'OPEN'}  {goal['text']}: now {value}, needs {'at most' if goal['atMost'] else 'at least'} {goal['target']:g}{goal['unit'] if goal['unit'] == '%' else ''}")
    return lines


def tax_line(result):
    """A tax change in words: what it does to the monthly balance, now and once productivity has followed, and to incomes and jobs."""
    text = f"tax {result['was']:g}% to {result.get('quotedRate', result.get('rate')):g}%"
    if "monthly" in result:
        text += f": {result['monthly']:+.0f} a month at once, {result['monthlyLater']:+.0f} later"
    if "middleAndHigh" in result:
        text += f"; homes that can be middle or high income {result['middleAndHigh'][0]:g}% to {result['middleAndHigh'][1]:g}% (slowly)"
    if result.get("jobsWanted"):
        text += f"; {result['jobsWanted']:+.0f} jobs wanted"
    return text


def water_map(numbers):
    """Text map with north at the top: ~ water, + road, o building, . dry land."""
    state, lots = read("state.json"), read("lots.json")["lots"]
    if numbers:
        x0, z0, x1, z1, step = numbers
    else:
        t = state["terrains"]
        x0, z0 = (min(x["min"][i] for x in t) for i in (0, 2))
        x1, z1 = (max(x["min"][i] + x["size"][i] for x in t) for i in (0, 2))
        step = max(x1 - x0, z1 - z0) / 96
    results = send([{"type": "probe", "min": [x0, z0], "max": [x1, z1], "step": step, "water": True}])
    result = (results["results"] or [{}])[0]
    if not result.get("ok"):
        sys.exit(str(results["message"] or result.get("error")))
    if "depths" not in result:
        sys.exit("This needs version 0.10 of the mod.")
    grid = [["~" if depth >= result["waterFrom"] else "." for depth in row] for row in result["depths"]]

    def mark(x, z, sign):
        column, row = round((x - x0) / step), round((z - z0) / step)
        if 0 <= row < len(grid) and 0 <= column < len(grid[row]):
            grid[row][column] = sign

    for lot in lots:
        mark(lot["center"][0], lot["center"][2], "o")
    for road in state["roads"]:
        points = [road[key] for key in ("start", "startHandle", "endHandle", "end")]
        steps = max(2, int(road["length"] / step * 2))
        for i in range(steps + 1):
            t = i / steps
            weights = ((1 - t) ** 3, 3 * (1 - t) ** 2 * t, 3 * (1 - t) * t * t, t ** 3)
            mark(sum(w * p[0] for w, p in zip(weights, points)), sum(w * p[2] for w, p in zip(weights, points)), "+")
    print(f"x {x0:.0f} to {x1:.0f} (east to the right), {step:.0f} m per character. ~ water, + road, o building, . dry")
    for i in range(len(grid) - 1, -1, -1):
        print(f"z {z0 + i * step:6.0f} " + "".join(grid[i]))


def directions(state):
    """Each direction of each road that the mod has figures for (from version 0.11)."""
    for road in state["roads"]:
        for side, end in (("towardStart", "start"), ("towardEnd", "end")):
            if road.get(side):
                yield road, road[end], road[side]


def traffic(count=25):
    state = read("state.json")
    needs(state, (0, 11))
    rows = sorted(directions(state), key=lambda row: (-bool(row[2].get("locked")), -(row[2]["blocked"] >= 0.25), -max(row[2]["load"] or 0, row[2]["queue"] / max(row[0]["length"], 1))))
    print("Cars a minute, one way. Load: arriving against what the end of the road lets through; from 0.85 a jam is near. Blocked: how often the queue fills the road. LOCKED: full while hardly a car gets through, so the jam probably starts further on")
    for road, end, t in rows[:count]:
        load = "   ?" if t["load"] is None else f"{t['load']:4.2f}"
        limit = "  ?" if t["capacityPerMinute"] is None else f"{t['capacityPerMinute']:3.0f}"
        print(f"road {road['index']:4} at {[round(v) for v in road['mid'][::2]]} to {[round(v) for v in end[::2]]}: load {load} ({t['arrivingPerMinute']:3.0f} arrive, {t['passingPerMinute']:3.0f} pass, {limit} can), {t['lanes']} lanes, {t['crossing']}, "
              f"{t['cars']:.0f} cars, queue {t['queue']:.0f} of {road['length']:.0f} m, blocked {t['blocked']:.0%}, flow {'?' if road['flowMin'] is None else road['flowMin']}{', LOCKED' if t.get('locked') else ''}")


def history(point=None, jam=0.3):
    """Month by month from the file the mod keeps. Without a point: every road that jammed, in the order in which they did."""
    state = read("state.json")
    needs(state, (0, 11))
    if not state.get("trafficHistory") or not (bridge_folder() / state["trafficHistory"]).exists():
        sys.exit("There is no traffic history yet: the first month is written when it ends.")
    data = read(state["trafficHistory"])
    fields, roads = data["fields"], data["roads"]

    def ends(name):
        return [tuple(float(v) for v in end.split(",")) for end in name.split(" to ")]

    if point:
        def distance(name):
            (ax, az), (bx, bz) = ends(name)
            dx, dz = bx - ax, bz - az
            along = max(0, min(1, ((point[0] - ax) * dx + (point[1] - az) * dz) / max(dx * dx + dz * dz, 1e-6)))
            return ((ax + along * dx - point[0]) ** 2 + (az + along * dz - point[1]) ** 2) ** 0.5
        name = min(roads, key=distance)
        print(f"Road {name}, {distance(name):.0f} m from there")
        print("month " + " ".join(f"{field:>16}" for field in fields))
        for month, values in zip(roads[name]["months"], roads[name]["values"]):
            print(f"{month:5} " + " ".join(f"{value:16g}" for value in values))
        return
    flow, load, queue, blocked = (fields.index(name) for name in ("flow", "load", "queue", "blocked"))
    jams = []
    for name, road in roads.items():
        bad = [values[flow] < jam or values[blocked] >= 0.25 for values in road["values"]]
        if any(bad):
            first = bad.index(True)
            jams.append((road["months"][first], -road["values"][first][blocked], name, road["values"][first], bad[-1] and road["months"][-1] == data["month"]))
    if not jams:
        print(f"No road jammed up to month {data['month']}.")
    for month, _, name, values, still in sorted(jams):
        print(f"month {month}: {name}, flow {values[flow]:g}, load {values[load]:g}, queue {values[queue]:.0f} m, blocked {values[blocked]:.0%}" + (", still jammed" if still else ""))


def trend(wanted, rows=24):
    """The city's figures that the mod keeps every month: at most this many rows, spread over all months, and always the last one."""
    state = read("state.json")
    needs(state, (0, 18))
    if not state.get("history") or not (bridge_folder() / state["history"]).exists():
        sys.exit("There is no history yet: the first month is written when it ends.")
    data = read(state["history"])
    fields = wanted or ["population", "unemployment", "balance", "monthly", "scoreTraffic", "metresToWork", "emptyBuildings", "fullestService"]
    unknown = [field for field in fields if field not in data["fields"]]
    if unknown: sys.exit(f"No figure {', '.join(unknown)}. There are: {', '.join(data['fields'])}")
    columns = [data["fields"].index(field) for field in fields]
    lines = list(zip(data["months"], data["values"]))[::-1]
    print("month " + " ".join(f"{field:>14}" for field in fields))
    for month, values in lines[::max(1, -(-len(lines) // rows))][::-1]:
        print(f"{month:5} " + " ".join(f"{'-' if values[i] is None else format(values[i], ',')!s:>14}" for i in columns))


def price(plan):
    """Asks the game for the price of every command that has one. Nothing is built or taken down."""
    can = quoted(read("state.json"))
    commands = [{**c, "quote": True} for c in plan["commands"] if c.get("type") in can]
    other = Counter(c.get("type") for c in plan["commands"] if c.get("type") not in can)
    if not commands:
        sys.exit("Nothing in this plan has a price to ask for.")
    needs(read("state.json"), (0, 11))
    results = send(commands)
    good = [r for r in results["results"] if r["ok"]]
    for r in results["results"]:
        command = commands[r["index"]]
        print(f"  {command['type']} {command.get('id', '')} {command.get('at', command.get('start', command.get('estate', '')))}: " + (told(r) if r["ok"] else r["error"]))
    total = sum(r.get("quote", r.get("price", 0)) for r in good)
    people, workers, stops = (sum(r.get(key, 0) for r in good) for key in ("residents", "workers", "busStops"))
    print(f"Together {total:.0f}, the city has {read('state.json')['budget']['balance']:.0f}. {people} residents and {workers} workers lose their place"
          + (f", {stops} bus stops are on these roads" if stops else "") + ".")
    if other:
        print("Without a price: " + ", ".join(f"{n} x {kind}" for kind, n in other.items()))


def told(r):
    """A price in words. Below zero the city gets money back."""
    if "monthlyBefore" in r:
        return f"would cost {r['monthly']:.0f} a month instead of {r['monthlyBefore']:.0f}, with the funding now at {r['was']}%"
    if "was" in r and ("rate" in r or "quotedRate" in r):
        return "would change " + tax_line(r)
    if "was" in r:
        return "would change it, now " + str(r["was"]).lower() + (f", {r['monthly']:+.0f} a month" if "monthly" in r else "")
    text = f"would cost {r.get('quote', r.get('price', 0)):.0f}"
    if "planned" in r:
        text += f" for {len(r['planned'])} lots {[p['cells'] + [p['floors']] for p in r['planned']]}"
    if "monthly" in r:
        text += f", {r['monthly']:.0f} a month"
    if r.get("bridge"):
        text += f", as a bridge ({r['overWater']:.0f} m over water)"
    if r.get("demolishes"):
        text += f", of which {r['demolitionCost']:.0f} for taking down {r['demolishes']} buildings"
    if r.get("residents") or r.get("workers"):
        text += f", {r['residents']} residents and {r['workers']} workers"
    if r.get("busStops"):
        text += f", {r['busStops']} bus stops on it"
    if r.get("losesAccess"):
        text += ", and buildings along it lose their access"
    return text


def roads():
    for r in sorted(read("state.json")["roads"], key=lambda r: 1 if r.get("flowMean") is None else r["flowMean"]):
        print(f"{r['index']:5} width {r['width']:2} style {r['style']:2} length {r['length']:7} flow min {r.get('flowMin')} mean {r.get('flowMean')}  {r['start']} -> {r['end']}  mid {r['mid']}")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="action", required=True)
    for name in ("path", "summary", "roads", "milestones", "traffic"):
        sub.add_parser(name)
    sender = sub.add_parser("send")
    sender.add_argument("plan")
    sender.add_argument("--timeout", type=float, default=600)
    sender.add_argument("--no-save", action="store_true", help="no save before a big demolition")
    sub.add_parser("price").add_argument("plan")
    sub.add_parser("save").add_argument("name", nargs="*")
    sub.add_parser("history").add_argument("numbers", type=float, nargs="*", metavar="N")
    sub.add_parser("trend").add_argument("fields", nargs="*", metavar="FIELD")
    snapper = sub.add_parser("snapshot")
    snapper.add_argument("label")
    prober = sub.add_parser("probe")
    prober.add_argument("numbers", type=float, nargs=5, metavar="N")
    mapper = sub.add_parser("water")
    mapper.add_argument("numbers", type=float, nargs="*", metavar="N")
    taxer = sub.add_parser("tax")
    taxer.add_argument("rates", nargs="+", metavar="GROUP RATE")
    args = parser.parse_args()

    if args.action == "path":
        print(bridge_folder())
    elif args.action == "summary":
        summary()
    elif args.action == "snapshot":
        snapshot(args.label)
    elif args.action == "roads":
        roads()
    elif args.action == "traffic":
        traffic()
    elif args.action == "history":
        if len(args.numbers) not in (0, 2):
            parser.error("history takes no numbers, or X Z")
        history(args.numbers)
    elif args.action == "trend":
        trend(args.fields)
    elif args.action == "save":
        r = save(" ".join(args.name))
        print(f"Saved as {r['name']} in {r['seconds']} s, {r['warnings']} warnings")
    elif args.action == "price":
        plan = json.loads(Path(args.plan).read_text(encoding="utf-8"))
        price({"commands": plan} if isinstance(plan, list) else plan)
    elif args.action == "milestones":
        print("\n".join(milestones(everything=True)))
    elif args.action == "water":
        if len(args.numbers) not in (0, 5):
            parser.error("water takes no numbers, or X0 Z0 X1 Z1 STEP")
        water_map(args.numbers)
    elif args.action == "tax":
        if len(args.rates) % 2:
            parser.error("give a rate for every group, such as: tax LC 12 BO 17")
        # A mod before 0.10 ignores the quote and would set the rate
        if "milestones" not in read("state.json"):
            sys.exit("This needs version 0.10 of the mod.")
        groups = args.rates[::2]
        results = send([{"type": "set_tax", "id": group, "estate": group, "rate": float(rate), "quote": True} for group, rate in zip(groups, args.rates[1::2])])
        for group, r in zip(groups, results["results"]):
            print(f"{group}: " + (tax_line(r) if r["ok"] else r["error"]))
        good = [r for r in results["results"] if r["ok"] and "monthly" in r]
        if len(good) > 1:
            print(f"Together about {sum(r['monthly'] for r in good):+.0f} a month at once, {sum(r['monthlyLater'] for r in good):+.0f} later")
    elif args.action == "send":
        plan = json.loads(Path(args.plan).read_text(encoding="utf-8"))
        if isinstance(plan, list):
            plan = {"commands": plan}
        results = send(plan["commands"], plan.get("stopOnError", False), args.timeout, not args.no_save)
        done = len(results["results"]) - results["refused"]
        print(f"{results['status']}: {done} of {results['total']} done, {results['refused']} refused, {results['charged']:.0f} charged. {results['message'] or ''}")
        for r in results["results"]:
            if not r["ok"]:
                print(f"  #{r['index']} {r.get('id', '')}: {r['error']}")
            elif "quote" in r or "quotedRate" in r:
                print(f"  #{r['index']} {r.get('id', '')}: {told(r)}")
            elif "was" in r and "rate" in r:
                print(f"  #{r['index']} {r.get('id', '')}: {tax_line(r)}")
            elif r.get("lots"):
                print(f"  #{r['index']} {r.get('id', '')}: {len(r['lots'])} lots, cost {r['cost']:.0f}")
            for key, text in (("busStopsKept", "bus stops kept"), ("busStopsRestored", "bus stops brought back"), ("busLinesLost", "bus lines lost"), ("busStopsWaiting", "bus stops not brought back")):
                if key in r:
                    print(f"  #{r['index']} {r.get('id', '')}: {text}: {r[key]}")
        for line in warnings(results):
            print(line)
        sys.exit(0 if results["status"] == "done" and not results["refused"] else 1)
    elif args.action == "probe":
        x0, z0, x1, z1, step = args.numbers
        results = send([{"type": "probe", "min": [x0, z0], "max": [x1, z1], "step": step}])
        if results["refused"] or not results["results"]:
            sys.exit(str(results["message"] or results["results"][0]["error"]))
        for i, row in enumerate(results["results"][0]["heights"]):
            print(f"z {z0 + i * step:8.0f}: " + " ".join(f"{h:6.1f}" for h in row))


if __name__ == "__main__":
    main()
