"""How many cars a road can take, calculated from the game's own driving and traffic light rules.

  python capacity.py        cars per minute and room for waiting cars, per kind of road in the city

Per lane, at the end of a road with lights:
    cars per green = 0.70 * (green seconds - 1)              (queue leaving, simulated with the game's following rule)
    cycle          = sum over the phases of (green + 5)      (3 s yellow and 2 s all red per change)
    capacity       = lanes * cars per green * 60 / cycle     (cars per minute of game time, one direction)
Both sides busy means the longest green, 25 s, for both. A quiet side street keeps its shortest green, 5 s.
    room           = lanes * length / 6 m                    (a waiting car takes about 4.5 m + 1.5 m)
    seconds until the queue blocks the crossing behind it = 60 * room / (cars arriving per minute - capacity)
    load           = cars arriving per minute / capacity     (warn from 0.85; above 1 the queue only grows)

From the code: 5 s and 25 s green, 5 s per change, spacing 1.5 m + speed * 0.6 to 1.4 s, launch about 5 m/s2.
Assumed: car length 4.5 m, speed 14 m/s, nobody blocking a lane while waiting to turn left. With other lengths and
speeds the cars per green change by about 10%. Left turns lower the capacity. Not compared with counted cars yet.
"""
GREEN_MAX, GREEN_MIN, CHANGE, CAR_SPACE, WARN = 25, 5, 5, 6.0, 0.85


def cars_per_green(green):
    return max(0.0, 0.70 * (green - 1))


def capacity(lanes, green=GREEN_MAX, other_greens=(GREEN_MAX,)):
    """Cars per minute, one direction. Without lights a lane takes about 40."""
    cycle = green + CHANGE + sum(g + CHANGE for g in other_greens)
    return lanes * cars_per_green(green) * 60 / cycle


def room(lanes, length):
    return lanes * length / CAR_SPACE


def seconds_until_blocked(lanes, length, arriving, green=GREEN_MAX, other_greens=(GREEN_MAX,)):
    extra = arriving - capacity(lanes, green, other_greens)
    return None if extra <= 0 else 60 * room(lanes, length) / extra


def lanes_per_direction(style):
    car = [o > -99 and u == "Car" for o, u in zip(style["offsets"], style["uses"])]
    return max(sum(car[1:5]), sum(car[5:9]))


if __name__ == "__main__":
    import bridge
    state = bridge.read("state.json")
    styles = {(s["width"], s["style"]): s for s in state["roadStyles"]}
    kinds = {}
    for r in state["roads"]:
        kinds.setdefault((r["width"], r["style"]), []).append(r["length"])
    for kind, lengths in sorted(kinds.items()):
        n, length = lanes_per_direction(styles[kind]), sum(lengths) / len(lengths)
        print(f"{kind[0]} m style {kind[1]}: {n} lanes each way, {capacity(n):.0f} cars a minute at a busy crossing, "
              f"{capacity(n, GREEN_MAX, (GREEN_MIN,)):.0f} past a quiet side street, room for {room(n, length):.0f} on {length:.0f} m ({len(lengths)} roads)")
