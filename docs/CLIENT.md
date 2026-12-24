# The client, bridge.py

[Back to the README](../README.md)

Run it from the folder that holds `bridge.py` and `mod.json`, with a city loaded in the game.

| Command | What it does |
|---|---|
| `python bridge.py path` | Shows the folder where the files are exchanged |
| `python bridge.py summary` | The city in a few lines: population, demand, taxes, utilities, budget, scores, warnings, the next star, lots, bus lines |
| `python bridge.py roads` | One line per road, most jammed first |
| `python bridge.py send plan.json` | Sends a plan, waits until it is finished, and prints totals and refusals |
| `python bridge.py send plan.json --timeout 1200` | The same, waiting up to 1200 seconds. The default is 600 |
| `python bridge.py send plan.json --no-save` | The same, without the save before a big demolition |
| `python bridge.py price plan.json` | What a plan would cost and take down, without doing any of it |
| `python bridge.py save [NAME]` | Makes a new save of the city. It never writes over another |
| `python bridge.py traffic` | The 25 busiest road directions, locked ones first: load, cars that arrive and pass, queue, and what is at the end of the road |
| `python bridge.py history` | Every road that jammed, the first one on top |
| `python bridge.py history X Z` | The figures month by month of the road nearest to that point |
| `python bridge.py trend` | The main figures of the city month by month, in at most about 24 rows. Add names to choose your own, such as `trend scoreTraffic metresToWork`. See [city history](DATA.md#city-history) |
| `python bridge.py probe X0 Z0 X1 Z1 STEP` | Terrain heights on a grid, one row per z |
| `python bridge.py water` | A map of the whole city in text: water, roads, buildings and dry land |
| `python bridge.py water X0 Z0 X1 Z1 STEP` | The same for one area, with STEP metres per character |
| `python bridge.py tax LC 12 BO 17` | What these tax rates would do, without setting them. Give a group and a rate, as often as you like |
| `python bridge.py milestones` | Every goal for the city's stars, and whether it is met |
| `python bridge.py snapshot "label"` | Adds the main numbers of the city as a row to `progress/numbers.csv`, next to the script |

`python bridge.py --help` lists them too.

## Plan files

A plan is a list of [commands](COMMANDS.md):

```json
[
  {"id": "main street", "type": "add_road", "start": [600, -1200], "end": [800, -1200], "width": 12, "style": 3}
]
```

Or an object, when the batch must stop at the first refusal:

```json
{
  "stopOnError": true,
  "commands": [
    {"id": "main street", "type": "add_road", "start": [600, -1200], "end": [800, -1200], "width": 12, "style": 3},
    {"id": "side street", "type": "add_road", "start": [700, -1200], "end": [700, -1050], "width": 12, "style": 3}
  ]
}
```

Without `stopOnError`, a refused command is reported and the next one still runs.

## Prices and saves

`price` turns every command that has a price into a quote and sends those. It reports the price of each, the total, and how many residents and workers lose their place. Commands without a price are listed at the end.

`send` makes a new save first when a plan has five or more `remove_road` and `remove_lot` commands together, a `change_road` or `set_roundabout` with `demolish`, or a `remove_park` or `remove_trees`. It does this at most once per game month, and stops when the save fails. `--no-save` skips it. A save takes tens of megabytes; delete old ones in the game.

`send` refuses a `quote` for a command that has no price, because a mod older than 0.19 would carry it out. See [money](COMMANDS.md#rules-for-every-command).

`price`, `save`, `traffic` and `history` need version 0.11 of the mod.

## The check before new homes

Before `send` sends a plan that zones homes, it runs `homes_guard.py`. In a city of 5,000 residents or more it sends **nothing** from that plan when one of these is not met:

- The traffic score is at least 75. Before version 0.20 this was 90.
- There are at least 40 jobs per 100 residents within 1,200 m, counting the new homes.
- At least two separate ways lead from the street to the jobs, over roads that exist already.
- The plan holds at most 1,700 new people, about ten lots of six floors.
- The last group of homes is at least four game months old.

It prints the reasons. Quotes are not checked. The limits are choices from one city: you can change them at the top of `homes_guard.py`. It remembers the month of the last homes in `homes-log.json`, next to the script.

`python homes_guard.py X Z LOTS [FLOORS]` tries a spot without building.

## What `send` prints

The first line has the status, how many commands were done and refused, and the amount charged. After it comes a line per refused command with the reason, and a line per price, tax change and zoned lot, a line about bus stops that were kept, brought back or lost, and the warnings about power, water, waste and traffic.

It does not print everything. The price of a bus line quote and the results of `inspect_junction`, `rethink_trips`, `expand_service`, `set_funding` and the park commands are only in `results.json`, in the folder that `path` shows.

The exit code is 0 when every command was done. It is 1 when something was refused, or when the batch did not finish.

## Guidance mode with guide.py

`guide.py` is for an assistant that advises while the player builds. [GUIDE.md](../GUIDE.md) has the way of working. `build` and `undo` change the city, and only after the player pressed the button for it in the game. `show` moves the camera, and `copy` and `undo` look at plots with `inspect_lot`. The other commands send nothing to build.

| Command | What it does |
|---|---|
| `python guide.py wait` | Waits until the player asks something in the game, then prints the question and the state of the city |
| `python guide.py answer "text"` | Answers in the game. Add `--at X Z "label"` to mark a spot, up to 8 times, and `--step "the advice in one line"` to remember the city for a later check. `--language nl` tells which voice must read it aloud |
| `python guide.py progress "text"` | Shows in the game what you are doing, while the player waits. `wait` sends the first line itself |
| `python guide.py plans FILE --try` | Lets the mod work out the plans in `FILE`: price, traffic, and what the council says. The player sees nothing |
| `python guide.py plans FILE "text"` | Shows those plans to the player as cards |
| `python guide.py along X Z` | What stands along that street, and free places for trees |
| `python guide.py copy X Z` | Prints an `edit_lot` step that gives the plot there the layout of the player's example |
| `python guide.py build` | Builds the plan the player just gave permission for, up to its price. It stops at the first refusal |
| `python guide.py undo` | Gives changed plots their old layout again, after the player pressed "Put it back" |
| `python guide.py look` | How the city is doing, what is weak, and what is near the mouse |
| `python guide.py start "the advice"` | Remembers the city as it is now |
| `python guide.py check` | What changed since then |
| `python guide.py show X Z "text"` | Moves the camera there with a caption. Needs "Accept commands" |

`build` and `undo` skip [the check before new homes](#the-check-before-new-homes), because the player has seen and chosen that plan.

It keeps `guide-step.json`, `guide-asked.json` and `guide-built.json` next to the script.

## Finding problems with check.py

`check.py` reads the exported files and lists what the city averages hide. It changes nothing in the city. It remembers when it first saw each bus line in `bus-lines.json`, next to the script.

| Command | What it does |
|---|---|
| `python check.py` | Lists police, hospitals and schools used above 90%, other services above 105%, services with fewer than 70% of their jobs filled, neighbourhoods with low scores, abandoned buildings with the reason, and buildings whose land value is too low |
| `python check.py --all` | Lists every school, hospital, police station and neighbourhood |

Both also list the buildings shortest of parking, streets slowed by parked cars, and the cost per rider of each bus line. A line that still costs more than 2 per rider per month after six months is marked `REVISE`. They also show the warnings, the goals of the next star, schools with a socio-economic context below 40, missing buses with the reason, and what people are doing now. The two limits for bus lines are choices of one player; you can change them in the script.

Both end with what a building with 10 jobs costs per month for each kind of service, and the users and places per kind. Capacity comes from the game; the costs are estimates, from rules read in Early Access v1.2. A neighbourhood is a square of about 200 m.

## Checking traffic

| Command | What it does |
|---|---|
| `python capacity.py` | For each kind of road in the city: how many cars per minute it can take, and how many can wait on it |
| `python roadwatch.py` | Adds the traffic flow of now to its log, and lists the roads that keep getting slower and those that are jammed |
| `python roadwatch.py --test` | How often the warnings from that log were right |

`capacity.py` calculates with rules read from the game; its results have not been compared with counted cars yet. `roadwatch.py` needs several readings, some time apart, before it can warn. It keeps them in `road-flow.jsonl`, next to the script.

## Before a street loses its trees

`python street.py X Z` takes a point on a road and lists the lots along it whose land value could fall too low when the street loses its trees, for example when you swap it for a wider one. It changes nothing. You can give several points in one call. It assumes a loss of 15 points, an estimate from one city.

## Another folder

Set the environment variable `CLAUDE_BRIDGE_DIR` to make the client use another exchange folder. The mod itself always uses its own.
