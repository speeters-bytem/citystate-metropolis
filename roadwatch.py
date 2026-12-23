"""Early warning per road: reports roads that keep getting slower while they still flow.

  python roadwatch.py            take a reading, add it to the log, print warnings
  python roadwatch.py --test     how many warnings the log would have given, and how many roads jammed after one

The game gives an average speed per road and direction (flowMin: 1 is free, 0 is stopped), smoothed over about
three game months at top speed. It doesn't give a number of cars against capacity. A road that was just laid
starts at 1 whatever happens on it, so roads younger than NEW_MONTHS are listed apart.
"""
import json
import sys
from pathlib import Path

LOG = Path(__file__).resolve().parent / "road-flow.jsonl"
JAM, WATCH, DROP, NEW_MONTHS, WINDOW = 0.30, 0.70, 0.12, 5, 4      # months


def key(road):
    a, b = sorted(((round(road[e][0]), round(road[e][2])) for e in ("start", "end")))
    return f"{a[0]},{a[1]} to {b[0]},{b[1]}"


def reading(state):
    return {"t": round(state["month"] + state["day"] / 30, 2), "city": state["city"], "traffic": state["scores"]["Traffic"],
            "flow": {key(r): [r["index"], r["flowMin"]] for r in state["roads"] if r["flowMin"] is not None}}


def warnings(log):
    """Roads between JAM and WATCH that lost DROP or more within WINDOW months and are still falling."""
    now = log[-1]
    past = [x for x in log if x["city"] == now["city"] and now["t"] - WINDOW <= x["t"] < now["t"]]
    before = [x for x in log if x["city"] == now["city"] and now["t"] - NEW_MONTHS <= x["t"] < now["t"]]
    out = []
    for name, (index, flow) in now["flow"].items():
        same = [x["flow"][name][1] for x in past if x["flow"].get(name, [None])[0] == index]
        flows = [x["flow"].get(name, [None, 0]) for x in before]
        # a road that was laid again gets another number, or keeps it and jumps up to free
        changed = any(i != index for i, _ in flows) or any(b[1] - a[1] > 0.4 for a, b in zip(flows, flows[1:]))
        if len(same) < 2 or not JAM <= flow < WATCH:
            continue
        if max(same) - flow >= DROP and flow <= same[-1]:
            out.append((flow, max(same), name, changed))
    return sorted(out)


def load():
    return [json.loads(x) for x in LOG.read_text(encoding="utf-8").splitlines()] if LOG.exists() else []


def check(state):
    log = load()
    now = reading(state)
    if not log or log[-1]["t"] != now["t"] or log[-1]["city"] != now["city"]:
        log.append(now)
        with LOG.open("a", encoding="utf-8") as file:
            file.write(json.dumps(now) + "\n")
    jammed = sorted((f, n) for n, (_, f) in now["flow"].items() if f < JAM)
    for flow, was, name, new in warnings(log):
        print(f"Road {name}: slowing down, {was:.2f} to {flow:.2f}" + (" (laid less than five months ago)" if new else ""))
    if jammed:
        print(f"{len(jammed)} roads jammed (below {JAM}): " + "; ".join(f"{n} {f:.2f}" for f, n in jammed[:8]))


def test():
    log = load()
    first, hits = {}, {}
    for i in range(2, len(log)):
        for _, _, name, _ in warnings(log[:i + 1]):
            first.setdefault(name, log[i]["t"])
    for x in log:
        for name, (_, flow) in x["flow"].items():
            if flow < JAM:
                hits.setdefault(name, []).append(x["t"])
    free = {n for n, v in (log[0]["flow"].items() if log else []) if v[1] >= JAM}
    jams = {n: min(t) for n, t in hits.items() if n in free}
    early = [jams[n] - first[n] for n in jams if n in first and first[n] < jams[n]]
    print(f"{len(log)} readings; {len(jams)} roads jammed later, {len(early)} of them with a warning first"
          + (f", on average {sum(early) / len(early):.1f} months ahead" if early else "")
          + f"; {len([n for n in first if n not in hits])} warnings without a jam")


if __name__ == "__main__":
    import bridge
    test() if "--test" in sys.argv else check(bridge.read("state.json"))
