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

## What `send` prints

The first line has the status, how many commands were done and refused, and the amount charged. After it comes a line per refused command with the reason, and a line per price, tax change and zoned lot, and the warnings about power, water and waste.

It does not print everything. The price of a bus line quote and the results of `inspect_junction`, `rethink_trips`, `expand_service`, `set_funding` and the park commands are only in `results.json`, in the folder that `path` shows.

The exit code is 0 when every command was done. It is 1 when something was refused, or when the batch did not finish.

## Finding problems with check.py

`check.py` reads the exported files and lists what the city averages hide. It changes nothing in the city. It remembers when it first saw each bus line in `bus-lines.json`, next to the script.

| Command | What it does |
|---|---|
| `python check.py` | Lists services used above 120%, services with fewer than 70% of their jobs filled, neighbourhoods with low scores, abandoned buildings with the reason, and buildings whose land value is too low |
| `python check.py --all` | Lists every school, hospital, police station and neighbourhood |

Both also list the buildings shortest of parking, streets slowed by parked cars, and the cost per rider of each bus line. A line that still costs more than 2 per rider per month after six months is marked `REVISE`. They also show the warnings, the goals of the next star, and schools with a socio-economic context below 40. The two limits for bus lines are choices of one player; you can change them in the script.

Both end with what a building with 10 jobs costs per month for each kind of service, and the users and places per kind. Capacity comes from the game; the costs are estimates, from rules read in Early Access v1.2. A neighbourhood is a square of about 200 m.

## Before a street loses its trees

`python street.py X Z` takes a point on a road and lists the lots along it whose land value could fall too low when the street loses its trees, for example when you swap it for a wider one. It changes nothing. You can give several points in one call. It assumes a loss of 15 points, an estimate from one city.

## Another folder

Set the environment variable `CLAUDE_BRIDGE_DIR` to make the client use another exchange folder. The mod itself always uses its own.
