"""Client for the Claude Bridge mod. Standard library only.

  python bridge.py path                 where the bridge files are
  python bridge.py summary              the city in a few lines
  python bridge.py roads                one line per road, most jammed first (flow 1 = free, 0 = jammed)
  python bridge.py send plan.json       send commands, wait, print what was refused
  python bridge.py probe X0 Z0 X1 Z1 STEP    terrain heights
  python bridge.py water [X0 Z0 X1 Z1 STEP]  map of the water, roads and buildings; the whole map without numbers
  python bridge.py milestones           the goals for the city's stars, with the game's own values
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


def send(commands, stop_on_error=False, timeout=600):
    """Sends commands and returns the finished results.json."""
    state = read("state.json")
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
    """Power, water and waste that run out, or soon will (from version 0.10 of the mod)."""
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


def roads():
    for r in sorted(read("state.json")["roads"], key=lambda r: 1 if r.get("flowMean") is None else r["flowMean"]):
        print(f"{r['index']:5} width {r['width']:2} style {r['style']:2} length {r['length']:7} flow min {r.get('flowMin')} mean {r.get('flowMean')}  {r['start']} -> {r['end']}  mid {r['mid']}")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="action", required=True)
    for name in ("path", "summary", "roads", "milestones"):
        sub.add_parser(name)
    sender = sub.add_parser("send")
    sender.add_argument("plan")
    sender.add_argument("--timeout", type=float, default=600)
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
        results = send(plan["commands"], plan.get("stopOnError", False), args.timeout)
        done = len(results["results"]) - results["refused"]
        print(f"{results['status']}: {done} of {results['total']} done, {results['refused']} refused, {results['charged']:.0f} charged. {results['message'] or ''}")
        for r in results["results"]:
            if not r["ok"]:
                print(f"  #{r['index']} {r.get('id', '')}: {r['error']}")
            elif "was" in r and ("rate" in r or "quotedRate" in r):
                print(f"  #{r['index']} {r.get('id', '')}: {'would change ' if 'quotedRate' in r else ''}{tax_line(r)}")
            elif "quote" in r:
                print(f"  #{r['index']} {r.get('id', '')}: would cost {r['quote']:.0f}" + (f" for {len(r['planned'])} lots {[p['cells'] + [p['floors']] for p in r['planned']]}" if 'planned' in r else '') + (f", {r['monthly']:.0f} a month" if 'monthly' in r else '') + (f", as a bridge ({r['overWater']:.0f} m over water)" if r.get('bridge') else ''))
            elif r.get("lots"):
                print(f"  #{r['index']} {r.get('id', '')}: {len(r['lots'])} lots, cost {r['cost']:.0f}")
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
