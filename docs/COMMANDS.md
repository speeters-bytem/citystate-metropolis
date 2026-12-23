# Commands

[Back to the README](../README.md)

Commands go in a [plan file](CLIENT.md#plan-files). They run in order, each one finished before the next begins. What each one returns is in `results.json`; see [Exported data](DATA.md#resultsjson).

The coordinates in the examples come from one city. Use your own.

## Rules for every command

**Fields.** `type` is required. `id` is optional: any text, repeated in the result.

**Points.** A point is `[x, z]` in metres on the ground, or `[x, y, z]` with the height. North is towards higher z. East is towards higher x. Every city has other coordinates: the line at the top of the screen shows those under the mouse, and `state.json` has the edges of the map under `terrains`.

**Address things by position.** Roads, junctions and lots can get another index when something is built or removed.

**Money.** The game sets every price.

| Field | Works on | Effect |
|---|---|---|
| `allowLoan` | `add_road`, `change_road`, `remove_road`, `remove_lot`, `zone`, `zone_row`, `add_bus_line`, `add_props`, `expand_service` | `true` allows a price above the balance; the game then borrows. Without it the command is refused |
| `quote` | `add_road`, `change_road`, `remove_road`, `remove_lot`, `zone`, `zone_row`, `add_bus_line`, `expand_service` | `true` reports the price and changes nothing. **Before version 0.11 the mod ignores this for `remove_road` and `remove_lot`, and demolishes**; `bridge.py` checks the version for you. For `set_tax` it reports the effect and changes nothing |
| `maxCost` | `change_road`, `remove_road`, `remove_lot`, `zone`, `zone_row`, `expand_service` | Refuses a higher price |

The price of a road is estimated from its length for the loan check, and charged exactly after it is built.

A `quote` for a road or an expansion is refused when it costs more than the balance, unless the command has `allowLoan`.

## Overview

| Roads | Lots, parks and services | Traffic and buses | Other |
|---|---|---|---|
| [`add_road`](#add_road) | [`zone`](#zone) | [`set_signals`](#set_signals) | [`set_tax`](#set_tax) |
| [`remove_road`](#remove_road), [`change_road`](#change_road) | [`zone_row`](#zone_row) | [`inspect_junction`](#inspect_junction) | [`probe`](#probe) |
| [`move_junction`](#move_junction) | [`remove_lot`](#remove_lot) | [`set_lanes`](#set_lanes) | [`export`](#export) |
| [`set_road_curve`](#set_road_curve) | [`add_props`](#add_props) | [`add_bus_line`](#add_bus_line) | [`set_speed`](#set_speed) |
| | [`remove_props`](#remove_props) | [`remove_bus_line`](#remove_bus_line) | [`move_fund`](#move_fund) |
| | [`expand_service`](#expand_service), [`set_funding`](#set_funding) | [`rethink_trips`](#rethink_trips) | [`repay_loan`](#repay_loan) |
| | | | [`look_at`](#look_at), [`say`](#say) |
| | | | [`save_city`](#save_city) |

## Roads

### add_road

| Field | Required | Meaning |
|---|---|---|
| `start`, `end` | yes | The two ends |
| `width` | no | 6, 12 (default), 18 or 24 metres |
| `style` | no | A style of that width, default 0. See [road styles](DATA.md#road-styles) |
| `startHandle`, `endHandle` | no | Bezier handles for a curve. Give both, or neither for a straight road |
| `quote`, `allowLoan` | no | See [money](#rules-for-every-command) |

```json
[
  {"type": "add_road", "start": [1310, -1200], "end": [1330, -1200], "width": 12, "style": 3},
  {"type": "add_road", "start": [0, 200], "startHandle": [60, 200], "endHandle": [100, 240], "end": [100, 300], "width": 12, "style": 3}
]
```

An end given as `[x, z]` takes the height of the junction or road it lands on, so it connects there. Landing in the middle of a road splits that road.

Returns `mid`, `length`, `bridge`, `tunnel` and `cost`. With `quote` it returns only `length`, `quote`, `bridge` and `overWater`, the metres over water. A road that is high above the ground or crosses water becomes a bridge, which costs three times as much; the quote includes that, but has not been compared with a built bridge yet. It does not check whether the road can be built there. It can be a bit high, because junctions take up part of the length: a road of 180 m was quoted at 1,008 and cost 907.

When a road with bus stops was removed earlier and this one lies in the same place, within 8 m, the mod puts the stops back. The result then has `busStopsRestored`, `busLines` and `busStopCost`, which is part of `cost`: 200 per stop, or the price of a new line when the game had deleted it. `busStopsWaiting` tells why stops could not come back.

### remove_road

`at` is a point on the road, such as its `mid` in `state.json`. It must be within 1 m of the road. Lots along the road lose their access. Returns `cost`, the game's price for demolition, and `busStops` when buses stop on it. With `quote` it returns `quote` instead of `cost`. A price below zero means that the city gets money back.

The mod remembers the bus lines that stop on the road until the city is closed, so that [`add_road`](#add_road) can bring the stops back. `"keepStops": false` turns that off.

```json
[{"type": "remove_road", "at": [724.24, -1200]}]
```

### change_road

Gives a road another width or type while it stays where it is, as the game's own tool does. Junctions, access and bus stops stay.

| Field | Required | Meaning |
|---|---|---|
| `at` | yes | A point on the road, such as its `mid` |
| `width` | no | 6, 12, 18 or 24 metres. Default: the width it has |
| `style` | no | A style of that width, default 0. See [road styles](DATA.md#road-styles) |
| `demolish` | no | `true` takes down what stands in the way of a wider road. Without it the command is refused when buildings are in the way, or would lose their access |
| `quote`, `maxCost`, `allowLoan` | no | See [money](#rules-for-every-command) |

```json
[{"type": "change_road", "at": [724.24, -1200], "width": 24, "style": 1, "quote": true}]
```

| Result | Meaning |
|---|---|
| `demolishes`, `residents`, `workers` | Buildings that have to go, and the people in them |
| `demolitionCost` | The part of the price for taking them down |
| `losesAccess` | `true` when buildings along the road would lose their access |
| `busStops`, `busStopsKept` | Bus stops on the road before, and after the change |
| `busLinesLost` | Bus lines that the game deleted |
| `quote`, or `cost` and `length` | The price, demolition included |

- A type of the same width takes down no buildings. A wider one usually does.
- It is refused when another road or junction is in the way, or when buses stop on the road and the new type has no pavement.
- According to the game's code, drivers keep their route when the new type has the same car lanes or more, such as 18 m style 1 to 24 m style 1. In two tests, about as many people were driving after the change as before.
- It has worked in the game: seven road pieces were widened to three lanes each way, all bus stops stayed and no buildings were lost. With `demolish`, three pieces were widened for 5,201, which took down three apartment blocks with 480 residents; the bus stops and traffic lights stayed.

### move_junction

Moves the junction within 3 m of `at` to `to`. The roads follow.

```json
[{"type": "move_junction", "at": [820, -1200], "to": [830, -1200]}]
```

### set_road_curve

Gives the road at `at` new Bezier handles. Both handles are required.

```json
[{"type": "set_road_curve", "at": [724.24, -1200], "startHandle": [700, -1190], "endHandle": [760, -1190]}]
```

## Lots

### zone

Zones one lot, along the free road side nearest to `at` and within 30 m of it. Put the point beside the road, on the side where the lot must come.

| Field | Required | Meaning |
|---|---|---|
| `at` | yes | A point beside the road |
| `use` | yes | `R` homes, `C` shops, `O` offices, `I` industry, `S` service |
| `service` | for `S` | See the list below |
| `density` | no | `Low`, `Medium` (default) or `High` |
| `width`, `depth` | no | Size in cells of 6 m. Default: the game's preset for this use and density |
| `minFloors`, `maxFloors` | no | Limits to the height. `minFloors` does nothing for a service |
| `parking` | no | The game's parking slider, in percent, in steps of 10. 50 is the game's norm |
| `garage` | no | `true` puts the parking under the building. That costs 30% more for a service, and nothing extra for the rest |
| `classes` | no | A list of `low`, `middle` and `upper`. Businesses only have `middle` and `upper`. Does nothing for a service |
| `quote`, `maxCost`, `allowLoan` | no | See [money](#rules-for-every-command) |

Services in Early Access v1.2: `Elementary`, `HighSchool`, `University`, `Hospital`, `Police`, `Gas` (power), `Pump` (water), `Landfill`, `Recycling` and `Depot` (buses). `zoning.services` in `state.json` has the list for your version.

```json
[
  {"type": "zone", "at": [1040, -850], "use": "C", "density": "Low"},
  {"type": "zone", "at": [1290, -770], "use": "R", "density": "Medium", "maxFloors": 4, "classes": ["low", "middle"]},
  {"type": "zone", "at": [1010, -890], "use": "S", "service": "Elementary", "density": "Low", "width": 4, "depth": 4, "maxCost": 1500}
]
```

Returns `settings`, `roadPoint`, `lots` and `cost`. With `quote` it returns `quote` and `planned` instead of `lots`. For a service it also returns `jobs`, and `monthly`: what the building costs every month when all its jobs are filled.

- Homes and businesses are built when there is demand. Services are built at once.
- The game picks the building, and may pick another one the next time. Set `maxCost` when the price matters.
- `garage` works: a shop with 76 workers and no spaces of its own scored 100 on parking. Do not count on `parking`: in the one test, `"parking": 80` was accepted, but the shop got 8 spaces for 94 workers and scored 0.
- The game may make a lot smaller to fit. The result has its real size.
- Highways, footpaths and roads with the `Highspeed` sidewalk cannot be zoned along.
- Zoning right after building the road can be refused. Send roads and lots as separate batches.

### zone_row

As `zone`, for several lots side by side around `at`. `max` limits the number; the default is 8. Not for services. The row fills one stretch of road between two junctions.

```json
[{"type": "zone_row", "at": [1350, -1050], "use": "I", "density": "Low", "max": 5}]
```

### remove_lot

Removes the lot with its center within 5 m of `at`. Use `center` from `lots.json`. Returns `residents`, `workers` and `cost`, the game's price for demolition, or `quote` when you only ask for it. A price below zero means that the city gets money back. Removing a service has refunded its full price so far.

```json
[{"type": "remove_lot", "at": [718, -1062]}]
```

## Parks

A park is a group of props: trees, benches, planters, a playground. The game counts each one as nature for the homes within about 250 m.

### add_props

| Field | Required | Meaning |
|---|---|---|
| `prop` | yes | A name or index from [`propTypes`](DATA.md#proptypes) in `state.json` |
| `points` or `at` | yes | A list of points, or one point |
| `rotation` | no | Degrees, the same for every prop in the command |
| `allowLoan` | no | See [money](#rules-for-every-command) |

```json
[
  {"type": "add_props", "prop": "ConcreteBench", "points": [[1040, -700], [1046, -700]], "rotation": 90},
  {"type": "add_props", "prop": "Playground", "at": [1043, -692]}
]
```

A prop costs 60, plus upkeep every month. Returns `placed`, `blocked` (the points where the game refused it), `monthlyUpkeep` and `cost`. You pay only for the props that were placed. The command is refused when none could be placed.

### remove_props

Removes **every** placed prop within `radius` metres of `at`, also those the player placed by hand. `radius` is 2 by default and at most 100. Returns `removed`. The bridge gives no refund.

```json
[{"type": "remove_props", "at": [1043, -692], "radius": 2}]
```

## Services

Both commands need a service building with its center within 5 m of `at`. Use `center` from `lots.json`, which also has the `capacity`, `monthlyCost` and `funding` of each service building.

### expand_service

Adds floors to a service building, as the Expand button in the game does. That gives more places without the fixed monthly cost of a second building.

| Field | Required | Meaning |
|---|---|---|
| `at` | yes | The center of the building |
| `quote`, `maxCost`, `allowLoan` | no | See [money](#rules-for-every-command) |

```json
[{"type": "expand_service", "at": [1396.14, -447.27], "quote": true}]
```

| Result | Meaning |
|---|---|
| `floors`, `capacity` | Before and after, as `[now, then]` |
| `price` | What the expansion costs |
| `extraMonthly` | An estimate of the extra cost per month |
| `staffed` | The part of the jobs that is filled now. A building short of staff gains little from more floors |

The game charges the price itself, so the option "Charge the city budget" does not change it. After building, the result also has `built` and `cost`. An expansion is refused when the building is at its largest or still under construction.

### set_funding

Sets the funding slider of one service building. Cost and quality both follow it. `percent` is 0 to 100, or the range of the slider in your version of the game. Power, water and waste have no funding of their own. Not tested in the game yet.

```json
[{"type": "set_funding", "at": [1396.14, -447.27], "percent": 90}]
```

Returns `was`, and `monthly`: what the building costs per month now.

## Junctions

These commands need a real junction. A road end, a bend or a highway junction is refused. The game saves the settings with the city.

The point in `from` and `to` shows the direction of a road, seen from the junction. `state.json` has a ready point for each road under `junctions[].signals.branches[].from`.

### set_signals

Give one of these:

| Field | Meaning |
|---|---|
| `lights` | `true` puts traffic lights on the junction. The game controls the timing |
| `signs` | A list of `{"from": point, "sign": ...}`, with sign `none`, `yield`, `stop` or `auto` |
| `reset` | `true` goes back to the game's own choice |

```json
[
  {"type": "set_signals", "at": [1580, -630], "lights": true},
  {"type": "set_signals", "at": [1330, -953], "signs": [
    {"from": [1330, -923], "sign": "none"},
    {"from": [1330, -983], "sign": "none"},
    {"from": [1360, -953], "sign": "yield"}
  ]}
]
```

Returns the [`junction`](DATA.md#junction-signals) as it is afterwards.

### inspect_junction

Reports the control and lanes of each road at the junction, and where each lane leads. It changes nothing. Use it before `set_lanes`.

```json
[{"type": "inspect_junction", "at": [1580, -630]}]
```

### set_lanes

Sets which lane leads where.

| Field | Meaning |
|---|---|
| `links` | A list of `{"from": point, "lane": n, "to": point, "toLane": n, "on": true or false}`. `on` is `true` by default; `false` takes the link away |
| `reset` | `true` removes all lane changes at this junction |

Lane numbers run from 0 to 9 and come from `inspect_junction`.

```json
[{"type": "set_lanes", "at": [1580, -630], "links": [
  {"from": [1580, -600], "lane": 2, "to": [1580, -660], "toLane": 2, "on": false}
]}]
```

Returns the `junction`. A change that leaves a lane without a way out is undone and refused. Bus lines through the junction look for a new route; `busLinesLost` lists those that found none, which the game deletes. The game also drops the lane links of a junction when a road is added to it or removed.

## Buses

### add_bus_line

| Field | Required | Meaning |
|---|---|---|
| `stops` | yes | At least 2 points beside the road, in driving order, each on the side where the bus halts |
| `quote`, `allowLoan` | no | See [money](#rules-for-every-command) |

```json
[{"type": "add_bus_line", "stops": [[900, -1190], [1200, -1190], [1200, -1210], [900, -1210]], "quote": true}]
```

The line closes into a loop. Each stop must be within 24 m of a road with a pavement. Buses need a depot: `zone` one with `service` `Depot`.

Returns `line` (its number), `price`, `length`, `stops` and `roads`. A quote returns the same without `line`.

### remove_bus_line

`line` is the number from `transit.lines` in `state.json`.

```json
[{"type": "remove_bus_line", "line": 5777}]
```

### rethink_trips

People choose between car and bus when they start a job, and then rarely think about it again. This command asks people who are at home now to choose again, using the game's own method. Use it after adding a bus line.

| Field | Meaning |
|---|---|
| `max` | How many people to ask in this command, 1 to 1000. Default 200, because each one costs the game some work |
| `from` | Where to start in the list of people: the `next` of the previous result. Default 0 |

```json
[{"type": "rethink_trips", "max": 200, "from": 1400}]
```

| Result | Meaning |
|---|---|
| `asked`, `tookBus` | People who chose again, and how many of them now take the bus |
| `alreadyOnBus` | They took the bus already |
| `noStopNearHome`, `noStopNearWork` | They can't take the bus, because there is no stop within reach |
| `busyNow` | They could, but are not at home now. Try again later |
| `next`, `people` | Where the command stopped, and the length of the list. Repeat with `from` until `next` equals `people` |
| `stops` | Bus stops in the city |

The counts cover the part of the list this command went through. `send` does not print them; read `results.json`.

## Other

### set_tax

Sets the tax rate of one group.

| Field | Meaning |
|---|---|
| `estate` | A group from `estates` in `state.json`, such as `MC`. See [building types](DATA.md#building-types) |
| `rate` | Percent, 0 to 45 in Early Access v1.2 |
| `quote` | `true` only reports the effect. **Before version 0.10 the mod ignores this and sets the rate** |

```json
[{"type": "set_tax", "estate": "MC", "rate": 16}]
```

Returns `was` and `rate`, or `quotedRate` with `quote`, and a forecast made with the game's own formulas:

| Result | Meaning |
|---|---|
| `monthly` | Change in tax income per month, at once |
| `monthlyLater` | The same once productivity has followed, with the same residents and jobs |
| `balanceAfter` | The monthly cash flow right after the change |
| `wealth` | Change in wealth of the average resident, in points |
| `middleAndHigh` | Percent of residents whose home can be middle or high income, `[before, after]`. The city follows slowly |
| `jobsWanted` | Change in the jobs that a business group wants. Only for shops, offices and industry |

The forecast looks at one change at a time and leaves out people who move in or out. A result without these fields means that the forecast failed; the tax itself still works. The forecast was compared with one real change: low-income tax from 18% to 16% in a city of 32,900 residents. It said 4,472 a month less, with 5,365 left; the months after showed 3,644 to 4,601. Size and direction fit, but other costs changed at the same time.

### set_speed

`speed` is 0 to pause, or 1, 2 or 3 for the game's three speeds. Commands are still picked up while the game is paused, so the same command starts it again. Starting the game clears `alarm` in `state.json`. Returns `was`, the speed before.

```json
[{"type": "set_speed", "speed": 0}]
```

### move_fund

Moves money between the balance and the sovereign fund, the city's savings account. `amount` is a whole number: above 0 deposits, below 0 withdraws. The command is refused when the balance or the fund holds less than that.

```json
[{"type": "move_fund", "amount": -5000}]
```

Returns `balance`, `fund` and `loan` as they are afterwards.

### repay_loan

Repays `amount` of the loan, a whole number above 0. It is refused when there is no loan, or when the balance is too low. Returns the same as `move_fund`.

```json
[{"type": "repay_loan", "amount": 1000}]
```

### save_city

Makes a new save, next to the others. It never writes over one. `name` is optional: letters, digits and spaces, at most 40 characters. The next command in the batch waits until the save is ready.

```json
[{"type": "save_city", "name": "Before the new bridge"}]
```

Returns `name`, `folder`, `seconds` and `warnings`, the number of warnings from the game, with `warningDetails` when there are any. It is refused when the game cannot save at that moment or when the save fails. A save takes tens of megabytes: one of a large city took about 75.

### look_at

Moves the camera to `at`. `distance` is how far away it stays, 60 to 2000, default 300. Put it before the commands that build there to watch them. With `text`, and optionally `seconds`, it also shows a caption, as [`say`](#say) does.

```json
[{"type": "look_at", "at": [1040, -850], "distance": 400, "text": "A new street with homes, because demand for them is high"}]
```

Returns `moved`. It is `false` when the option "Move the camera to the work" is off; the camera then stays where it is, and the command is not refused. A caption still shows.

### say

Shows a caption at the bottom of the screen, for whoever is watching. `text` has at most 200 characters. `seconds` is how long it stays, at most 60; without it, the caption stays long enough to read. A new caption replaces the last one.

```json
[{"type": "say", "text": "Widening this road, because it is jammed", "seconds": 10}]
```

Returns `shown`. It is `false` when the option "Show what is being built and why" is off.

### probe

Terrain heights on a grid from `min` to `max`, both `[x, z]`, with `step` metres in between (default 50). At most 10,000 samples.

```json
[{"type": "probe", "min": [0, 200], "max": [400, 500], "step": 100}]
```

Returns `min`, `step` and `heights`: rows of increasing z, each with increasing x. With `"water": true` it also returns `depths`, the metres of water at the same points, and `waterFrom`: from that depth on, the game refuses lots and makes a road a bridge. `python bridge.py water` draws this as a map.

### export

Does nothing itself. Every batch ends with a fresh export, so this is the way to ask for one now.

```json
[{"type": "export"}]
```
