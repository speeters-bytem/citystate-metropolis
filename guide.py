"""Guidance mode: the AI advises, the player builds. Changes nothing in the city, except a plan whose button the player pressed.

  python guide.py wait                 wait for a question from the game, then print it with the state of the city
  python guide.py answer "text" [--at X Z "label"]... [--step "the advice in one line"] [--language CODE]
                                       answer in the game, mark spots there, and remember the city for a later check
  python guide.py progress "text"      show in the game what you are doing now, while the player waits for the answer
  python guide.py plans FILE --try      what the game makes of your plans: price, traffic, the council. Only for you
  python guide.py plans FILE "text"     show them to the player as cards. FILE: [{"name", "summary", "commands", "council"}]
  python guide.py along X Z             the street there between its crossings: its buildings, and places for trees
  python guide.py copy X Z              an edit_lot step that gives the plot at X Z the layout of "Like there"
  python guide.py build                 build the plan the player just gave permission for, up to its price
  python guide.py undo                  give the plots their old layout again, after the player pressed "Put it back"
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
FIGURES = "plan-figures.json"
ROADS = {"add_road", "change_road", "remove_road", "set_roundabout", "set_signals", "set_lanes"}
CAPPED = {"add_road", "change_road", "remove_road", "set_roundabout", "zone", "zone_row", "add_park", "remove_lot", "edit_lot", "add_plaza", "add_pond", "add_trees", "add_props", "expand_service", "add_bus_line"}
CELLS = {"B": ("Building", 2), "1": ("Building", 1), "0": ("Building", 0), "A": ("ParkingAccess", 2), "P": ("ParkingSlot", 2), "W": ("WalkingAccess", 2), "O": ("Prop", 2), "T": ("Tree", 2), "F": ("Free", 2)}
LISTENING = "guide-listening.json"               # In the bridge folder, written again every 2 seconds by wait, and with everything that is sent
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


def alive():
    """The window looks at the age of this file: without it the player can't know whether anybody hears them."""
    try: (bridge.bridge_folder() / LISTENING).write_text(json.dumps({"listening": True}), encoding="utf-8")
    except OSError: pass


def wait():
    """Returns once the player asked something in the game that has no answer yet."""
    seen, beat = None, 0
    while True:
        if time.monotonic() > beat:
            alive()
            beat = time.monotonic() + 2
        question = peek("question.json")
        if question and question["id"] != peek("guide.json").get("replyTo"):
            state = peek("state.json")
            if question["id"] != seen and state.get("city") == question["city"]:
                seen = question["id"]   # Tell it at once: the numbers can take a while
                ASKED.write_text(json.dumps(question), encoding="utf-8")
                progress("I have your question. Waiting for the newest numbers of your city")
            # The mod writes the city again for every question
            if state.get("city") == question["city"] and state["exportedAtUtc"] >= question["askedAtUtc"]:
                time.sleep(1)       # lots.json follows right after state.json
                break
        time.sleep(0.5)
    ASKED.write_text(json.dumps(question), encoding="utf-8")
    progress("Reading the numbers of your city")
    print(f"The player asks ({question['kind']}): {question['text']}")
    if question.get("first"): print("The talk was empty before this: the player no longer sees any earlier answer")
    if question["at"]: print(f"Here means {spot(question['at'])}")
    if question.get("there"): print(f"Like there means {spot(question['there'])}")
    for place, plot in (question.get("plots") or {}).items():
        if plot: print(f"The plot {place}: {plot['what']} at {spot(plot['at'])}, floors {plot['floors']} of at most {plot['maxFloors']}, first row at the road\n    " + "\n    ".join(plot["layout"]))
    if question["kind"] in EXPECTS: print(EXPECTS[question["kind"]])
    if question["kind"] == "chosen": return
    if question["kind"] == "done" and STEP.exists():
        check_step()
        print()
    if question.get("light") and question.get("summary"):
        print("LIGHT MODE: the player's AI has a small allowance. Answer from the lines below alone: read no other files and run no other commands than progress and answer. "
              "If a figure is missing, say so.\n\n" + question["summary"])
    else: look(question["at"])


EXPECTS = {
    "plan": "Give two or three different plans as cards: write them to a file, see what the game makes of them with `plans FILE --try`, improve them, then `plans FILE \"one line\"`. Build nothing.",
    "build": "The player pressed 'Let Claude build it'. That is permission for this one plan, up to its price: run `build`, and tell with `answer` what was built and what was refused.",
    "undo": "The player pressed 'Put it back': run `undo`, and tell with `answer` how it went.",
    "chosen": "The player builds this plan. Only answer when you have something useful to add; then start wait again.",
    "year": "Explain the year in at most 80 words from the diary and the figures. Say it when the cause isn't certain.",
}


def asked():
    return json.loads(ASKED.read_text(encoding="utf-8")) if ASKED.exists() else {}


def plans(path, text=None):
    """Without a text only the figures come back, and the player sees nothing."""
    if cleared(): return
    wanted = json.loads(Path(path).read_text(encoding="utf-8"))
    wanted = wanted if isinstance(wanted, list) else wanted["plans"]
    for i, plan in enumerate(wanted): plan.setdefault("id", uuid.uuid4().hex[:8])
    Path(path).write_text(json.dumps(wanted, indent=1), encoding="utf-8")      # The same ids the next time
    question, last = asked(), peek("guide.json")
    if text is None:
        sent = put({"replyTo": last.get("replyTo"), "draft": True, "marks": last.get("marks", []), "plans": wanted})
    else: sent = put({"replyTo": question.get("id"), "text": text, "marks": [], "plans": wanted})
    deadline = time.monotonic() + 60
    while (found := peek(FIGURES)).get("message") != sent:
        if time.monotonic() > deadline: sys.exit("The game didn't work the plans out. Is a city running, with mod 0.20 or later?")
        time.sleep(0.3)
    if found.get("error"): sys.exit("The mod could not work the plans out: " + found["error"])
    for plan in found["plans"]:
        print(f"{plan['name']} ({plan['id']}): {plan['figures']}")
        guess = plan["traffic"] or {}
        if guess.get("at"): print(f"  traffic: the road at {spot(guess['at'])} goes from {guess['before']:.0%} to {guess['low']:.0%}-{guess['high']:.0%} full; the fullest road that gets more cars {guess['fullest']:.0%}")
        for voice in plan["council"]: print(f"  {voice['who']}, {voice['view']}: {voice['text']}")
        for line in plan["notes"]: print("  note: " + line)
        for line in plan["problems"]: print("  PROBLEM: " + line)
    print("Shown to the player" if text is not None else "Only you saw this")


def tell(text):
    """Progress, but never a reason to stop building."""
    try: progress(text)
    except SystemExit: pass


def build():
    """Carries out the plan of the open question in stages: roads first settle, then plots. Stops at the first refusal."""
    question = asked()
    plan = question.get("plan")
    if question.get("kind") != "build" or not plan: sys.exit("The player gave no permission to build a plan. Nothing was sent.")
    if question["city"] != bridge.read("state.json")["city"]: sys.exit("Another city was loaded since. Nothing was sent.")
    done = ASKED.with_name("guide-built.json")
    if done.exists() and question["id"] in json.loads(done.read_text(encoding="utf-8")): sys.exit("This plan was built already. Nothing was sent.")
    if cleared(): return
    done.write_text(json.dumps([question["id"]]), encoding="utf-8")     # A permission counts once, also when something goes wrong
    carry_out(plan["commands"], plan["price"])


def stages(commands, most=20):
    """Plots are often refused right after a road is laid, so roads and the rest never share a batch."""
    group = []
    for command in commands:
        if group and ((command["type"] in ROADS) != (group[0]["type"] in ROADS) or len(group) == most):
            yield group
            group = []
        group.append(command)
    if group: yield group


def carry_out(commands, most):
    spent, built, total = 0, 0, len(commands)
    for group in stages(commands):
        orders, planned = [], spent
        for command in group:
            order = {k: v for k, v in command.items() if k not in ("price", "priceKnown", "quote")}
            price = max(0, command.get("price") or 0)
            if order["type"] in CAPPED: order["maxCost"] = round(min(price * 1.1 + 10, max(0, most - planned)) if most is not None else price * 1.1 + 10)
            planned += price
            orders.append(order)
        tell(f"Building step {built + 1} to {built + len(group)} of {total}")
        result = bridge.send(orders, stop_on_error=True, guard_homes=False)
        good = [r for r in result["results"] if r["ok"]]
        spent += result.get("charged", 0)
        built += len(good)
        refused = next((r for r in result["results"] if not r["ok"]), None)
        if refused or result["status"] != "done":
            at = refused["index"] if refused else len(good)
            print(f"Stopped after {built} of {total} steps, {spent:.0f} spent. Refused: {group[min(at, len(group) - 1)]['type']}: {(refused or {}).get('error') or result.get('message')}")
            for command in commands[built:]: print("  not done: " + json.dumps({k: v for k, v in command.items() if k not in ("price", "priceKnown")}))
            print("Don't go on by yourself: tell the player what is left, or give a new plan for it.")
            return False
        if most is not None and spent > most + 1:
            print(f"Stopped after {built} of {total} steps: {spent:.0f} was spent, more than the {most:.0f} of the card.")
            return False
        if built < total: time.sleep(4)     # The game settles the new roads
    print(f"All {total} steps done, {spent:.0f} spent")
    return True


def strokes(wanted, now=None):
    """The brush strokes that turn a plot into this layout, only where it differs from now. Parking grows from the road, each cell beside the last."""
    cells = {(x, z): c for z, row in enumerate(wanted) for x, c in enumerate(row) if c != "."}
    same = {(x, z) for z, row in enumerate(now or []) for x, c in enumerate(row) if cells.get((x, z)) == c}
    out = []
    def stroke(letter, places):
        places = [p for p in places if p not in same]
        if places: out.append({"cells": [list(p) for p in places], "type": CELLS[letter][0], "level": CELLS[letter][1]})
    # First everything free that becomes something else, so that no old parking is in the way
    changing = [p for p in cells if p not in same]
    if changing: out.append({"cells": [list(p) for p in changing], "type": "Free", "level": 2})
    for letter in "B10": stroke(letter, [p for p, c in cells.items() if c == letter])
    drive, open_, seen = [], sorted(p for p, c in cells.items() if c == "A" and p[1] == 0), set()
    while open_:
        x, z = here = open_.pop(0)
        if here in seen: continue
        seen.add(here)
        drive.append(here)
        open_ += [n for n in ((x + 1, z), (x - 1, z), (x, z + 1), (x, z - 1)) if cells.get(n) == "A" and n not in seen]
    stroke("A", drive + [p for p, c in cells.items() if c == "A" and p not in seen])
    for letter in "PWOT": stroke(letter, [p for p, c in cells.items() if c == letter])
    return out


def repaint(at, wanted, garage, now=None):
    """An edit_lot step that gives a plot this layout. now: inspect_lot of today, when known. Cells outside the plot stay out."""
    if now: wanted = ["".join("." if n == "." else "F" if w == "." else w for w, n in zip(row, mine)) for row, mine in zip(wanted, now["layout"])]
    order = {"type": "edit_lot", "at": at, "allowLoss": True}
    # With parking under the building the game places the entrance itself, and no other cell can be parking
    if garage:
        mine = now["layout"] if now and now.get("garage") else [""] * len(wanted)
        wanted = ["".join(c if c not in "AP" else "A" if row[x:x + 1] == "A" else "W" for x, c in enumerate(line)) for line, row in zip(wanted, mine)]
        wanted = ["".join("A" if row[x:x + 1] == "A" else c for x, c in enumerate(line)) for line, row in zip(wanted, mine)]
    # A change of it makes the game draw the parking again, so every cell is painted then
    if not now or now.get("garage") != garage: order["garage"], now = garage, None
    order["paint"] = strokes(wanted, now and now["layout"])
    return order


def fitted(layout, width, depth):
    """The same layout on a plot of another size, seen from the road. What the example lacks at a corner becomes free ground."""
    layout = [row.replace(".", "F") for row in layout]
    return ["".join(layout[z * len(layout) // depth][x * len(layout[0]) // width] for x in range(width)) for z in range(depth)]


def inspected(at):
    """The plot as it is: from the question when the player pointed at it, else from the game, which needs "Accept commands"."""
    for plot in (asked().get("plots") or {}).values():
        if plot and math.dist(plot["at"], at) < 3: return plot
    if not bridge.read("state.json").get("acceptsCommands", True): return None
    result = bridge.send([{"type": "inspect_lot", "at": at}], save_first=False)["results"][0]
    return result if result["ok"] and result.get("layout") else None


def copy(x, z):
    example = (asked().get("plots") or {}).get("there")
    if not example: sys.exit("The player pointed at no example. Ask them to point at it on the Plans tab and press the key again.")
    at = [float(x), float(z)]
    lot = min(bridge.read("lots.json")["lots"], key=lambda l: math.dist(at, l["center"][::2]))
    layout = fitted(example["layout"], *lot["cells"])
    print(f"{kind(lot)} at {spot(lot['center'])}, {lot['cells'][0]}x{lot['cells'][1]} cells, first row at the road:\n  " + "\n  ".join(layout))
    mine = inspected(lot["center"][::2])
    if mine and mine["layout"] == layout: return print("It has this layout already")
    print(json.dumps(repaint(lot["center"][::2], layout, bool(example.get("garage")), mine)))
    print("Put this step in a plan and try it: the figures say what it costs and who has to go.")


def undo():
    question = asked()
    plan = question.get("plan")
    if question.get("kind") != "undo" or not plan: sys.exit("The player didn't press 'Put it back'. Nothing was sent.")
    if question["city"] != bridge.read("state.json")["city"]: sys.exit("Another city was loaded since. Nothing was sent.")
    orders = []
    for plot in plan["plots"]:
        look_first = bridge.send([{"type": "inspect_lot", "at": plot["at"]}], save_first=False)["results"][0]
        if not look_first["ok"]:
            print(f"The plot at {spot(plot['at'])} is gone: {look_first.get('error')}")
            continue
        order = repaint(plot["at"], plot["layout"], bool(plot.get("garage")), look_first)
        # The height can't go below the floors that stand
        for name in ("maxFloors", "classes", "color"):
            if plot.get(name) is not None and plot[name] != look_first.get(name): order[name] = plot[name]
        if not order["paint"]: del order["paint"]
        if order.keys() - {"type", "at", "allowLoss"}: orders.append(order)
    if not orders: return print("Every plot already has its old layout")
    prices = bridge.send([{**o, "quote": True} for o in orders], save_first=False)["results"]
    for order, price in zip(orders, prices): order["price"] = price.get("quote", 0)
    carry_out(orders, None)


def curve(road, t):
    u, (a, b, c, d) = 1 - t, (road["start"], road["startHandle"], road["endHandle"], road["end"])
    return [u**3 * a[i] + 3 * u * u * t * b[i] + 3 * u * t * t * c[i] + t**3 * d[i] for i in (0, 2)]


def along(x, z, apart=12):
    """What stands along one street, between its two crossings, and where trees could go."""
    at, state, lots = [float(x), float(z)], bridge.read("state.json"), bridge.read("lots.json")["lots"]
    if not state["roads"]: sys.exit("This city has no roads")
    road = min(state["roads"], key=lambda r: min(math.dist(at, curve(r, i / 8)) for i in range(9)))
    print(f"Road {road['width']} m style {road['style']}, {road['length']:.0f} m, from {spot(road['start'])} to {spot(road['end'])}")
    here = [lot for lot in lots if lot["road"] == road["index"]]
    for lot in here: print(f"  {kind(lot)} at {spot(lot['center'])}, {lot['cells'][0]}x{lot['cells'][1]} cells, {lot['floors']} floors, {lot['residents']} residents, {lot['workers']} workers, nature {lot['nature']}")
    if not here: print("  no buildings have their entrance on it")
    free, count = [], max(1, int(road["length"] // apart))
    for i in range(count):
        t = (i + 0.5) / count
        (ax, az), (bx, bz) = curve(road, t - 0.01), curve(road, t + 0.01)
        size = math.hypot(bx - ax, bz - az) or 1
        for side in (1, -1):
            off = side * (road["width"] / 2 + 3)
            point = [round(curve(road, t)[0] - (bz - az) / size * off, 1), round(curve(road, t)[1] + (bx - ax) / size * off, 1)]
            # Inside a plot the trees belong to its layout: edit_lot
            if all(math.dist(point, lot["center"][::2]) > min(lot["cells"]) * 3 for lot in lots): free.append(point)
    print(f"Beside the road, outside every plot, {len(free)} places: " + json.dumps(free))
    print("Trees: " + ", ".join((state.get("greenery") or {}).get("trees", [])[:12]))


def put(message):
    """Hands a message to the game, which looks for a new one twice a second."""
    path = bridge.bridge_folder() / "guide.json"
    message = {"id": message.pop("id", None) or uuid.uuid4().hex[:12], "city": bridge.read("state.json")["city"], **message}
    temporary = path.with_suffix(".tmp")
    temporary.write_text(json.dumps(message), encoding="utf-8")
    for attempt in range(40):
        try:
            os.replace(temporary, path)
            alive()
            return message["id"]
        except PermissionError: time.sleep(0.05)   # The game is reading it
    sys.exit("The game did not let go of guide.json. Try again.")


def cleared():
    """The player pressed Clear before the answer came: the game has taken the question away. Older versions of the mod never do."""
    question = json.loads(ASKED.read_text(encoding="utf-8")) if ASKED.exists() else {}
    if not question or peek("guide.json").get("replyTo") == question["id"] or (bridge.bridge_folder() / "question.json").exists(): return False
    ASKED.unlink()
    print("The player cleared the talk, so nobody waits for this answer and nothing was shown. Start wait again.")
    return True


def progress(text):
    """What the AI is doing now. It answers nothing, so the question stays open, and the marks of the last answer stay."""
    if cleared(): return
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
    parser.add_argument("--language", metavar="CODE", help="the language of the text, such as nl: the voice that reads it aloud follows it")
    given = parser.parse_args(arguments)
    if cleared(): return
    question = json.loads(ASKED.read_text(encoding="utf-8")) if ASKED.exists() else {}
    put({"replyTo": question.get("id"), "text": given.text, "language": given.language, "marks": [{"at": [float(x), float(z)], "label": label} for x, z, label in given.at]})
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
        case ["plans", path, "--try"]: plans(path)
        case ["plans", path, text]: plans(path, text)
        case ["build"]: build()
        case ["undo"]: undo()
        case ["copy", x, z]: copy(x, z)
        case ["along", x, z]: along(x, z)
        case ["look"]: look()
        case ["start", advice]: start(advice)
        case ["check"]: check_step()
        case ["show", x, z, text]: show(x, z, text)
        case _: sys.exit(__doc__)
