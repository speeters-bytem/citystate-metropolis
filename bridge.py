"""Client for the Claude Bridge mod. Standard library only.

  python bridge.py path                 where the bridge files are
  python bridge.py summary              the city in a few lines
  python bridge.py roads                one line per road, most jammed first (flow 1 = free, 0 = jammed)
  python bridge.py send plan.json       send commands, wait, print what was refused
  python bridge.py probe X0 Z0 X1 Z1 STEP    terrain heights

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


def roads():
    for r in sorted(read("state.json")["roads"], key=lambda r: 1 if r.get("flowMean") is None else r["flowMean"]):
        print(f"{r['index']:5} width {r['width']:2} style {r['style']:2} length {r['length']:7} flow min {r.get('flowMin')} mean {r.get('flowMean')}  {r['start']} -> {r['end']}  mid {r['mid']}")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="action", required=True)
    for name in ("path", "summary", "roads"):
        sub.add_parser(name)
    sender = sub.add_parser("send")
    sender.add_argument("plan")
    sender.add_argument("--timeout", type=float, default=600)
    snapper = sub.add_parser("snapshot")
    snapper.add_argument("label")
    prober = sub.add_parser("probe")
    prober.add_argument("numbers", type=float, nargs=5, metavar="N")
    args = parser.parse_args()

    if args.action == "path":
        print(bridge_folder())
    elif args.action == "summary":
        summary()
    elif args.action == "snapshot":
        snapshot(args.label)
    elif args.action == "roads":
        roads()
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
            elif "quote" in r:
                print(f"  #{r['index']} {r.get('id', '')}: would cost {r['quote']:.0f}" + (f" for {len(r['planned'])} lots {[p['cells'] + [p['floors']] for p in r['planned']]}" if 'planned' in r else '') + (f", {r['monthly']:.0f} a month" if 'monthly' in r else '') + f"")
            elif "rate" in r:
                print(f"  #{r['index']} {r.get('id', '')}: tax {r['was']:g}% to {r['rate']:g}%")
            elif r.get("lots"):
                print(f"  #{r['index']} {r.get('id', '')}: {len(r['lots'])} lots, cost {r['cost']:.0f}")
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
