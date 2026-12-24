"""Guidance mode: the AI advises, the player builds. Never builds or changes anything in the city.

  python guide.py wait                 wait for a question from the game, then print it with the state of the city
  python guide.py answer "text" [--at X Z "label"]... [--step "the advice in one line"]
                                       answer in the game, mark spots there, and remember the city for a later check
  python guide.py progress "text"      show in the game what you are doing now, while the player waits for the answer
  python guide.py look                 how the city is doing, what is weak, and what is near the mouse
  python guide.py start "the advice"   remember the city as it is now, before the player starts on a step
  python guide.py check                what changed since then: roads, lots, taxes, scores
  python guide.py show X Z "text"      move the camera there with a caption (needs "Accept commands")

wait and answer need the version of the mod with the guide window. look, start and check only read. See GUIDE.md.
"""
import argparse
import json
import math
import os
import sys
import time
import uuid
from collections import Counter
from pathlib import Path

import bridge
import check

STEP = Path(__file__).resolve().parent / "guide-step.json"
ASKED = STEP.with_name("guide-asked.json")     # The question that is being answered now
HOMES = {"LC": "low income homes", "MC": "middle income homes", "UC": "high income homes"}
WORK = {"BR": "basic shops", "AR": "advanced shops", "BO": "basic offices", "AO": "advanced offices", "BI": "basic industry", "AI": "advanced industry"}
NAMES = {**HOMES, **WORK}


def spot(point):
    return f"x {round(point[0])}, z {round(point[-1])}"


def kind(lot):
    return lot["service"] if lot["service"] != "None" else NAMES.get(lot["estate"], lot["estate"])


def picture(state, lots):
    """The part of the city that a step can change, small enough to keep and compare."""
    return {
        "month": state["month"], "day": state["day"], "population": state["stats"]["population"],
        "balance": round(state["budget"]["balance"]), "monthly": round(state["budget"]["monthlyCashFlow"]),
        "unemployment": round(state["stats"]["unemployment"], 1), "scores": state["scores"],
        "taxes": {e["type"]: e["taxRate"] for e in state["estates"] if e["type"] in NAMES},
        "roads": {f"{spot(r['start'])} to {spot(r['end'])}": f"{r['width']} m style {r['style']}" for r in state["roads"]},
        "lots": {spot(lot["center"]): f"{kind(lot)} {lot['cells'][0]}x{lot['cells'][1]}" for lot in lots},
        "busLines": {str(line["line"]): line["stops"] for line in (state.get("transit") or {}).get("lines", [])},
    }


def look(at=None):
    state, lots = bridge.read("state.json"), bridge.read("lots.json")["lots"]
    now = picture(state, lots)
    if not now["population"] and any(lot["residents"] for lot in lots):
        print("The city was only just loaded: residents, jobs and scores are not counted yet. Look again in a few game days.")
    print(f"Month {now['month']}, day {now['day']}: {now['population']} residents, unemployment {now['unemployment']}%, "
          f"balance {now['balance']}, {now['monthly']:+} a month, written {state['exportedAtUtc']}")
    print("Scores, weakest first: " + ", ".join(f"{name} {value:.0f}" for name, value in sorted(state["scores"].items(), key=lambda s: s[1])))
    print("Demand: " + ", ".join(f"{NAMES[e['type']]} {e['demand']:.0f}" for e in sorted(state["estates"], key=lambda e: -e["demand"]) if e["type"] in NAMES))
    print("Taxes: " + ", ".join(f"{name} {rate:g}%" for name, rate in now["taxes"].items()))
    load = state.get("utilityForecast") or {}
    print("Utilities: " + ", ".join(f"{name} {u['load']:.0%} full" + (f", {u['monthsLeft']:.0f} months left" if u.get("monthsLeft") else "") for name, u in load.items()))
    if state.get("tips"):
        print("\nThe overview that the player sees in the game")
        for tip in state["tips"]: print(f"  {('good', '-', 'LOOK', 'ACT')[tip['level']]:4} {tip['name']}: {tip['number']}. {tip['advice']}")
    print("\nWarnings and problems")
    for line in bridge.warnings(state) + check.left(lots) + check.problems(lots)[:12]: print("  " + line)
    print("\nNot reached yet for the next star")
    # A star stays earned when one of its goals drops again
    goals = [g for g in state["milestones"]["goals"] if not g["met"] and g["milestone"] > state["milestones"]["earned"]]
    first = min((g["milestone"] for g in goals), default=None)
    for g in goals:
        if g["milestone"] == first: print(f"  {g['text']}: now {g['value']}{g['unit']}")
    near(state, lots, at or state.get("cursor"))


def near(state, lots, at, radius=150):
    if not at: return
    at = [at[0], at[-1]]
    here = [lot for lot in lots if math.dist(at, lot["center"][::2]) <= radius]
    print(f"\nWithin {radius} m of {spot(at)}: " + (", ".join(f"{n} {name}" for name, n in Counter(map(kind, here)).most_common()) or "no lots"))
    road = min(state["roads"], key=lambda r: math.dist(at, r["mid"][::2]), default=None)
    if road: print(f"  Nearest road: {road['width']} m style {road['style']} at {spot(road['mid'])}, flow {road['flowMean']}")


def start(advice):
    now = picture(bridge.read("state.json"), bridge.read("lots.json")["lots"])
    STEP.write_text(json.dumps({"advice": advice, "before": now}), encoding="utf-8")
    print(f"Remembered month {now['month']}, day {now['day']}, for: {advice}")


def changed(name, before, after):
    for key in after.keys() - before.keys(): yield f"new {name} at {key}: {after[key]}"
    for key in before.keys() - after.keys(): yield f"{name} gone at {key}: {before[key]}"
    for key in before.keys() & after.keys():
        if before[key] != after[key]: yield f"{name} changed at {key}: {before[key]} to {after[key]}"


def by_itself(before, after):
    """Homes and businesses on the same plot that became another class: the game does that, not the player."""
    moves = Counter()
    for key in before.keys() & after.keys():
        (old, size), (new, new_size) = before[key].rsplit(" ", 1), after[key].rsplit(" ", 1)
        if old != new and size == new_size and old in NAMES.values() and new in NAMES.values():
            moves[f"{old} became {new}"] += 1
            before[key] = after[key]
    return [f"{count} x {move}" for move, count in moves.most_common()]


def compare(before, after):
    lines = []
    for name, key in (("road", "roads"), ("lot", "lots"), ("tax", "taxes"), ("bus line", "busLines")):
        lines += sorted(changed(name, before[key], after[key]))
    return lines


def check_step():
    if not STEP.exists(): sys.exit('No step to check. Start one with: python guide.py start "the advice"')
    step = json.loads(STEP.read_text(encoding="utf-8"))
    before, after = step["before"], picture(bridge.read("state.json"), bridge.read("lots.json")["lots"])
    print(f"Advice: {step['advice']}\nFrom month {before['month']}, day {before['day']} to month {after['month']}, day {after['day']}")
    if (after["month"], after["day"]) < (before["month"], before["day"]): print("The city is now earlier than at the start: an older save was loaded, so this comparison says little.")
    moved = by_itself(before["lots"], after["lots"])
    lines = compare(before, after)
    print("\n".join("  " + line for line in lines[:40]) or "  Nothing was built or changed yet")
    if len(lines) > 40: print(f"  and {len(lines) - 40} more changes")
    if moved: print("By itself: " + ", ".join(moved))
    for name in ("population", "balance", "monthly", "unemployment"): print(f"{name}: {before[name]} to {after[name]}")
    print("Scores: " + (", ".join(f"{name} {before['scores'][name]:.0f} to {value:.0f}" for name, value in after["scores"].items() if abs(value - before["scores"].get(name, value)) >= 1) or "all within a point"))


def peek(name):
    """A bridge file that may not exist yet, or is being written."""
    try: return json.loads((bridge.bridge_folder() / name).read_text(encoding="utf-8"))
    except (OSError, ValueError): return {}


def wait():
    """Returns once the player asked something in the game that has no answer yet."""
    while True:
        question = peek("question.json")
        if question and question["id"] != peek("guide.json").get("replyTo"):
            state = peek("state.json")
            # The mod writes the city again for every question
            if state.get("city") == question["city"] and state["exportedAtUtc"] >= question["askedAtUtc"]:
                time.sleep(1)       # lots.json follows right after state.json
                break
        time.sleep(0.5)
    ASKED.write_text(json.dumps(question), encoding="utf-8")
    progress("I have your question. Reading the numbers of your city now")
    print(f"The player asks ({question['kind']}): {question['text']}")
    if question["at"]: print(f"Here means {spot(question['at'])}")
    if question["kind"] == "done" and STEP.exists():
        check_step()
        print()
    look(question["at"])


def put(message):
    """Hands a message to the game, which looks for a new one twice a second."""
    path = bridge.bridge_folder() / "guide.json"
    message = {"id": uuid.uuid4().hex[:12], "city": bridge.read("state.json")["city"], **message}
    temporary = path.with_suffix(".tmp")
    temporary.write_text(json.dumps(message), encoding="utf-8")
    for attempt in range(40):
        try: return os.replace(temporary, path)
        except PermissionError: time.sleep(0.05)   # The game is reading it
    sys.exit("The game did not let go of guide.json. Try again.")


def progress(text):
    """What the AI is doing now. It answers nothing, so the question stays open, and the marks of the last answer stay."""
    question = json.loads(ASKED.read_text(encoding="utf-8")) if ASKED.exists() else {}
    last = peek("guide.json")
    if not question or last.get("replyTo") == question["id"]: return print("No question is open, so nothing was shown")
    same = last.get("city") == question["city"]
    put({"replyTo": last.get("replyTo"), "progressFor": question["id"], "text": text[:120], "marks": last.get("marks", []) if same else []})


def answer(arguments):
    parser = argparse.ArgumentParser(prog="guide.py answer")
    parser.add_argument("text")
    parser.add_argument("--at", nargs=3, action="append", default=[], metavar=("X", "Z", "LABEL"))
    parser.add_argument("--step")
    given = parser.parse_args(arguments)
    question = json.loads(ASKED.read_text(encoding="utf-8")) if ASKED.exists() else {}
    put({"replyTo": question.get("id"), "text": given.text, "marks": [{"at": [float(x), float(z)], "label": label} for x, z, label in given.at]})
    print("Sent to the game")
    if given.step: start(given.step)


def show(x, z, text):
    """The only order that this file sends: a camera move with a caption."""
    result = bridge.send([{"type": "look_at", "at": [float(x), float(z)], "text": text[:200]}], timeout=30, save_first=False)
    first = (result["results"] or [{}])[0]
    print("Shown in the game" if first.get("ok") else f"Not shown: {result['message'] or first.get('error')}")


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    match sys.argv[1:]:
        case ["wait"]: wait()
        case ["answer", *arguments]: answer(arguments)
        case ["progress", text]: progress(text)
        case ["look"]: look()
        case ["start", advice]: start(advice)
        case ["check"]: check_step()
        case ["show", x, z, text]: show(x, z, text)
        case _: sys.exit(__doc__)
