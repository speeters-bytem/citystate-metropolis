# Exported data

[Back to the README](../README.md)

`python bridge.py path` shows the folder with these files.

| File | Written by | When |
|---|---|---|
| `state.json` | the mod | When a city is loaded, each game day, and after each batch |
| `lots.json` | the mod | When a city is loaded, each game month, and after each batch |
| `commands.json` | the client | When it sends a batch. The mod deletes it when it picks it up |
| `results.json` | the mod | During and after each batch |
| `traffic-<city>.json` | the mod | Each game month. See [traffic history](#traffic-history) |
| `history-<city>.json` | the mod | Each game month. See [city history](#city-history) |
| `diary-<city>.json` | the mod | Each game month. See [diary](#diary) |
| `choices-<city>.json` | the mod | When the player chooses a plan or a goal. See [choices](#choices) |
| `question.json`, `guide.json`, `plan-figures.json`, `guide-listening.json` | the mod and the client | For the guide window. See [how it works](HOW-IT-WORKS.md#the-guide-window) |
| `voice.json`, `voice-heard.json`, `voice-ready.json` | the mod and `voice.ps1` | Only with voice on. See [voice files](HOW-IT-WORKS.md#voice-files) |

Points are `[x, y, z]` in metres, where y is the height, unless this page says `[x, z]`.

## state.json

### General

| Field | Meaning |
|---|---|
| `protocol` | Version of the file format, now 1 |
| `bridgeVersion` | Version of the mod. Missing before 0.11 |
| `city` | Identifies this loaded city. New each time a city is loaded |
| `exportedAtUtc` | Real time of the export |
| `gameVersion` | Version of the game |
| `month`, `day` | Game time: months since the start, and the day of the month |
| `acceptsCommands`, `chargesBudget` | Two of the mod's options. `chargesBudget` is always `true` with fair play |
| `fairPlay` | `on`, `refuses` (the commands it refuses now), and `lastSettlement` with `settledMonth`: the last amount the city got or paid because a tax or service funding changed during a month. See [fair play](HOW-IT-WORKS.md#fair-play) |
| `speed` | 0 when the game is paused, otherwise 1 to 3 |
| `alarm` | Why the mod paused the game, or `null`. It stays until `set_speed` starts the game again |
| `lastSave` | The last save made with `save_city` since the city was loaded: `name`, `month` and `day`. `null` when there is none |
| `shoppersKeptInside` | How many people the mod kept at their shop when this city was loaded. See [loading a city](SETUP.md#loading-a-city) |
| `trafficTick` | The moment of the last count of the cars. 60 ticks are one second of driving |
| `trafficHistory` | Name of the [traffic history](#traffic-history) file |
| `history` | Name of the [city history](#city-history) file |
| `diary` | Name of the [diary](#diary) file |
| `tips` | The tips of the guide window. See [tips](#tips) |
| `cursor` | The point on the ground under the mouse |
| `terrains` | The map tiles, each with `min` (corner) and `size` |

### stats

| Field | Meaning |
|---|---|
| `population` | Residents |
| `activeWorkforce`, `unemployedWorkforce` | People who can work, and those without a job |
| `businessJobs`, `businessWorkers` | Jobs at businesses, and people working there |
| `unemployment` | Percent |
| `trafficHoursLost` | The game's number for time lost in traffic |
| `demand`, `demandForecast` | The three gauges: `residential`, `commercial`, `industrial`. The commercial one adds shops and offices together |

### scores

The game's city scores, from 0 to 100, higher is better: `QoL` (quality of life), `LandValue`, `Traffic`, `Commute`, `Health`, `Education`, `Employment`, `Productivity`, `Security`, `Pollution` (higher is cleaner), `Wealth`.

### budget

`balance`, `monthlyCashFlow`, `totalTaxRevenue`, `totalExpenses`, `roadsUpkeep`, `debtTotal`, `fund` (the sovereign fund), `landTax` (per cell of 6 m per month) and `landTaxIncome`, `wageIndex` (service costs are multiplied by it), `gdp` and `inflationRate` (percent).

### estates

One entry per building type that has demand or population.

| Field | Meaning |
|---|---|
| `type` | See [building types](#building-types) |
| `demand`, `maxDemand` | Demand now, and its cap |
| `population` | People of this type |
| `taxRate` | Percent. Change it with [`set_tax`](COMMANDS.md#set_tax) |
| `taxIncome`, `expenses` | Money in and out |
| `taxPoint` | What one point of tax on this group brings in per month |

### Building types

| Code | Meaning |
|---|---|
| `LC`, `MC`, `UC` | Homes for low, middle and high incomes |
| `BR`, `AR` | Basic and advanced shops |
| `BO`, `AO` | Basic and advanced offices |
| `BI`, `AI` | Basic and advanced industry |
| `EDU`, `HOS`, `POL` | Schools, hospitals, police |
| `POW`, `WAT`, `WAS` | Power, water, waste |
| `TRA` | Transit, such as the bus depot |

The game can have more types than these.

### utilities

The load on `power`, `water` and `waste`. 1 is full capacity; above 1 is a shortage.

### utilityForecast and warnings

`utilityForecast` has an entry for `power`, `water` and `waste`:

| Field | Meaning |
|---|---|
| `used`, `capacity`, `load` | Use, capacity, and the one divided by the other |
| `loadWhenFull` | The load once the zoned lots have their smallest building and all jobs are filled |
| `growthPerMonth` | Average growth of the use over the last six months. `null` in the first months after loading |
| `monthsLeft` | How long the capacity lasts at that growth. `null` when the use does not grow |
| `warning` | A sentence when it is over its limit, or soon will be; otherwise `null` |

`warnings` starts with a sentence when homes, jobs, schools and construction stand still, which happens while the game window is minimized. The figures of such months say nothing about the city. Then come those sentences, followed by one for each of up to six roads that are jammed or close to it. The road warnings start after a minute of driving, so there are none just after a city is loaded. When power or water is over its capacity, the game stops all new building.

### tips

The overview of the guide window, the worst first. The list is empty just after loading a city.

| Field | Meaning |
|---|---|
| `id` | `money`, `utilities`, `traffic`, `work`, `services`, `empty`, `distance` or `star` |
| `name`, `number`, `advice` | The texts in the window |
| `history` | The figure of the [city history](#city-history) that its chart shows, or `null` |
| `level` | 0 good, 1 neutral, 2 look at it, 3 act now |
| `at` | `[x, z]` of the worst place, or `null` when it is about the whole city |

Some limits behind the tips are the maker's own choice, not rules of the game. `Tips.cs` says which.

### milestones

`earned` is the number of stars, and `blockedByCheats` tells whether cheats keep the city from earning more. `goals` lists every goal: `milestone` (which star), `goal` and `text` (its name), `value` now, `target`, `unit`, `met`, and `atMost`, which is `true` when the value must stay at or below the target.

### people

What everyone with a trip does at `trafficTick`, one for each household that travels. `null` until the game has run for a second.

| Field | Meaning |
|---|---|
| `driving`, `walking`, `cycling` | On their way. Walking includes the walk to a bus stop |
| `waitingForBus`, `onBus`, `parking` | At a stop, in a bus, or looking for a place to park |
| `atHome`, `atWork`, `elsewhere` | Where the others are. Elsewhere is shops, schools and parks |
| `otherVehicles`, `buses` | Deliveries and services, and buses and trains, on the road |
| `leavingHome`, `leavingWork` | When those at home and at work leave: 13 numbers, for this coming month, the next one, and so on. The last one counts everything later |

### transit

| Field | Meaning |
|---|---|
| `depots`, `busPlaces` | Bus depots, and the bus places in all of them |
| `busesReady` | Buses in open depots |
| `busesNeeded`, `busesRunning`, `busesMissing` | Buses the lines ask for, those that drive, and the difference |
| `whyMissing` | A sentence with the reason, or `null` |

`lines` has an entry per bus line:

| Field | Meaning |
|---|---|
| `line` | Its number, for `remove_bus_line` |
| `users` | Passengers |
| `buses`, `wanted` | Buses on the line, and how many the game thinks it needs |
| `stops`, `length` | Number of stops, and length in metres |
| `speed`, `cost`, `costPerUser` | The game's average speed, total cost and cost per passenger |
| `tickets`, `freeTickets` | Income from tickets per month, and whether they are free |

### propTypes

The props that [`add_props`](COMMANDS.md#add_props) can place.

| Field | Meaning |
|---|---|
| `index`, `name` | Either one works as `prop` |
| `size` | Width, height and depth in metres |
| `parkKind` | What it counts as in a park: `Seat`, `Light`, `Greenery`, `Monument` or `Water` |
| `weight` | How much it counts as nature, and how much upkeep it needs. Bigger props have a higher weight |

Some names: `ConcreteBench`, `PicnicTable`, `Playground`, `GazeboA`, `BambooSquare`, `Filler_PlantsA`.

`parksUpkeep`, next to `propTypes`, is what all props cost per month.

### greenery

| Field | Meaning |
|---|---|
| `styles` | Styles for [`add_park`](COMMANDS.md#add_park) |
| `pavings`, `plazaShapes` | Choices for [`add_plaza`](COMMANDS.md#add_plaza), by their place in the list. The first is number 0. Shapes 0 and 1 are for an outline of your own |
| `trees` | Names for [`add_trees`](COMMANDS.md#add_trees) |
| `ponds` | Places `[x, z]` of the ponds that were made |
| `parks` | One entry per park |

Each park has:

| Field | Meaning |
|---|---|
| `index`, `center` | Its number, which can change, and its middle `[x, z]` |
| `bordered` | `true` for a park with a border, `false` for loose objects that the game counts as a park |
| `score`, `potential` | The game's score for it, and what it could reach |
| `have`, `wanted` | What it has and what its size asks for, per kind: seats, lights, greenery, monuments and water |
| `visits`, `visitsWanted` | Visitors, and how many it needs |
| `entrances`, `entrancesWanted`, `deadEnds` | Its entrances and paths |
| `variety`, `treeShare`, `objects`, `upkeep` | Variety of objects, share of trees, number of objects, and cost per month |

### zoning

| Field | Meaning |
|---|---|
| `missing` | `null` when zoning works. Otherwise the parts of the game the mod can no longer find |
| `presets` | The game's default lot size (`width`, `depth` in cells) per `use` and `density` |
| `services` | The same per `service` and `density` |

### Road styles

`roadStyles` lists every style that `add_road` can build.

| Field | Meaning |
|---|---|
| `width`, `style` | The values for `add_road` |
| `lanes` | `Default` (two-way), `Grass` (two-way with a grass median), `OneWay` or `Walkway` |
| `busStreet` | `true` for a street that only buses may use |
| `sidewalk` | `Wide`, `Grass`, `Tree`, `Parking`, `ExtraLane`, `CyclesLane`, `BusLane` or `Highspeed` |
| `offsets`, `uses` | Per lane slot 0 to 9: metres from the centre line, and who uses it. An offset of -100 means the slot is empty |
| `costPerMetre`, `upkeepPerMetre` | Price to build, and price per month |

Some common styles, the same in Early Access v1.2 and v2.0:

| Width | Style | Kind | Cost per metre |
|---|---|---|---|
| 6 | 0 | One-way street | 3.20 |
| 12 | 3 | Two-way street with wide sidewalks | 4.40 |
| 18 | 5 | Two-way street with trees | 8.60 |
| 18 | 6 | Two-way street with wide sidewalks | 5.60 |
| 18 | 3 | Two-way main road, no lots along it | 5.10 |
| 18 | 17 | Two-way street with bus lanes | 5.60 |
| 24 | 5 | Two-way avenue with trees | 9.80 |
| 24 | 3 | Two-way main road, no lots along it | 6.30 |

### junctions

| Field | Meaning |
|---|---|
| `index` | Can change when roads change |
| `center` | Position |
| `roads` | Indexes of its roads |
| `bridge`, `tunnel` | Whether it is on a bridge or in a tunnel |
| `roundabout` | `diameter` in metres and `lanes`, or `null` for an ordinary junction |
| `signals` | See below. `null` where there is nothing to set |

### Junction signals

| Field | Meaning |
|---|---|
| `center` | `[x, z]` |
| `lights` | It has traffic lights now |
| `lightsPossible` | It can have traffic lights |
| `edited` | Signals or lanes were changed from the game's own choice |
| `branches` | One entry per road |

Each branch has `road` (index), `from` (a point `[x, z]` in the direction of that road, ready for `set_signals` and `set_lanes`), `control` (`Free`, `Yield`, `Stop` or `Light`) and `lanes`.

`lanes` is `null` in `state.json`. The results of `inspect_junction`, `set_signals` and `set_lanes` fill it in: `lane` (number), `arrives` (it drives towards the junction), `bus` (it is a bus lane) and `to`, a list of `[road, lane]` where it leads.

### roads

| Field | Meaning |
|---|---|
| `index` | Can change when roads change |
| `start`, `end`, `mid` | Ends and middle. Use `mid` to point at a road |
| `startHandle`, `endHandle` | Bezier handles |
| `startJunction`, `endJunction` | Indexes of the junctions at its ends |
| `width`, `style`, `length` | See [road styles](#road-styles); length in metres |
| `bridge`, `tunnel` | Whether it is one |
| `flowMin`, `flowMean` | Traffic flow of its slowest lane and on average: 1 is free, near 0 is jammed. `null` while no traffic runs |
| `speedLimit`, `drivingSpeed` | Metres per second. The driving speed is lower in bends |
| `towardStart`, `towardEnd` | [Traffic per direction](#traffic-per-direction), towards each end of the road |
| `carsParked` | Cars parked along the street |
| `slowedByParking` | `true` when parked cars halve the speed on this street |

### Traffic per direction

A script must expect `null`: `towardStart` and `towardEnd` are `null` for a direction without car lanes, and for every road until the game has run for a second. One game month is 60 seconds of driving, so "per minute" is also per month. Averages cover about the last minute. The capacity, and so the load, is an estimate that has not been compared with real traffic yet. The averages start at 0 when a city is loaded, and mean something after a minute of driving.

| Field | Meaning |
|---|---|
| `lanes` | Car lanes in this direction |
| `crossing` | What is at that end: `Light`, `Stop`, `Yield`, `Free` (right of way), `Highway`, `Bend` (no crossing) or `DeadEnd` |
| `carsNow`, `queueNow` | Cars, and metres of queue, at `trafficTick` itself |
| `cars`, `room`, `carLength` | Cars on it, how many fit, and their average length in metres |
| `arrivingPerMinute`, `passingPerMinute` | Cars that came onto the road, and that passed its end |
| `entered`, `passed` | The same as counters since the city was loaded |
| `capacityPerMinute` | How many cars the end lets through. `null` at stop and yield signs |
| `load` | Arriving divided by capacity. From 0.85 a jam is near. `null` at stop and yield signs |
| `queue`, `blocked` | Metres of standing cars, and the share of the time that they fill the whole road |
| `locked` | `true` when it is full at least half of the time while less than a quarter of `capacityPerMinute` gets through. Look further along the road for the start of the jam. New in version 0.12; always `false` at stop and yield signs |
| `secondsUntilBlocked` | How long an empty road takes to fill, when more cars arrive than get through. Otherwise `null` |
| `samples` | How many times the mod looked. It judges a road from 60 |

A jammed road lets few new cars in, so its `load` drops: look at `queue`, `blocked` and `locked` then. The mod looks once a second, so it misses some cars on roads shorter than about 15 m.

## Traffic history

`traffic-<city>.json` keeps up to 60 months per road. `month` is the last one written and `fields` names the columns: `flow`, `load`, `queue`, `blocked`, `cars` and `passingPerMinute`. `roads` has an entry per road, named after its two ends, with `months` and, for each month, a row of `values`. `python bridge.py history` reads it for you.

## City history

`history-<city>.json` keeps the main figures of the city for up to 1,200 months, and goes on after a restart. `fields` names the columns, `months` the rows, and `values` has one row per month, with `null` for what was not known.

When you load an older save, the file goes on from that month. What came later stays in a copy whose name ends in `-until-<month>`.

| Fields | Meaning |
|---|---|
| `population`, `workforce`, `jobs`, `unemployment` | Residents and work |
| `balance`, `monthly`, `taxes`, `expenses`, `debt`, `landTax` | Money. `monthly` is the profit per month |
| `demandHomes`, `demandBusiness`, `demandIndustry` | Demand |
| `score...` | The city scores, such as `scoreTraffic` |
| `power`, `water`, `waste` | Share in use: 1 is full |
| `metresToWork` | Average distance to work of drivers, in a straight line |
| `jammedRoads`, `busyRoads` | Roads that are jammed, and roads close to it |
| `buildings`, `emptyBuildings` | Homes and businesses, and how many of them are abandoned |
| `fullestService` | How full the fullest school, hospital or police station is: 1 is full |
| `stars` | Stars earned |
| `people...`, `tax...` | People and tax rate per [building type](#building-types), such as `peopleLC` and `taxLC` |

## Diary

`diary-<city>.json` keeps what happened in the city, for up to 240 months. `entries` has one row per kind of event and month:

| Field | Meaning |
|---|---|
| `month` | The game month |
| `what` | What happened, such as `roads built` or `tax on basic shops` |
| `count` | How many times in that month |
| `from`, `to` | The old and new value of a tax or funding, or `null` |
| `ai` | `true` when it went through the bridge |

## Choices

`choices-<city>.json` keeps the last 40 plans that the player chose in the guide window, under `choices`: what was expected, and `result` after 12 months. `miss` is how far the traffic estimate was off, as a share of what the road can take, or `null` when that can't be said. `undo` holds the old layout of plots that the plan changed. `goal` is the goal of the year and `goalResult` how it ended.

## lots.json

`protocol`, `city`, `month` and `day` as in `state.json`, and `lots` with one entry per lot:

| Field | Meaning |
|---|---|
| `index` | Can change |
| `center` | Position. Use it for `remove_lot` |
| `estate` | See [building types](#building-types) |
| `service` | The service, or `None` |
| `state` | Such as `Constructing`, `Built`, `Upgrading` or `AbandonedLowDemand`. The word after `Abandoned` is the reason |
| `landValueNeeded` | The land value this building needs, from its type and floors. `null` for services |
| `landValueTooLow` | `true` when the land value is so far below that the building will be abandoned if it stays that way |
| `residents`, `jobs`, `workers` | People who live there (for a service: its users), places to work, people who work there |
| `capacity` | Places in a service building with its present staff. `null` for other lots |
| `parking`, `carSpaces`, `carShare` | How well its parking meets the need, from 0 to 100; its own spaces; the share of its people who come by car, from 0 to 1 |
| `context` | The socio-economic context of a school, from the incomes of the homes that use it. `null` for other lots |
| `monthlyCost`, `funding` | What a service building costs per month, and its funding in percent. `null` for other lots |
| `schoolMode` | How a private school is paid: `taxed`, `exempt` or `vouchers`. `null` for other lots |
| `tiles`, `landTax` | Cells of the lot, and the land tax it pays per month |
| `landTaxPoints` | How the lot feels the land tax: as this many extra points of its own tax rate. Below zero at a low land tax |
| `floors`, `cells` | Height, and `[width, depth]` in cells of 6 m |
| `road` | Index of the road it is reached by |
| `landValue`, `airQuality`, `quietness`, `security`, `qualityOfLife`, `commute`, `shopsNearby`, `productivity`, `health`, `education`, `nature`, `environment` | The game's values for this lot. Higher is better |

## results.json

| Field | Meaning |
|---|---|
| `batch` | The batch id from `commands.json` |
| `status` | See below |
| `message` | Why a batch did not finish, or `null` |
| `city` | The loaded city |
| `total`, `refused` | Commands in the batch, and how many were refused |
| `charged` | What the city paid in all |
| `warnings` | As in `state.json`, once the batch is finished |
| `results` | One entry per command that ran |

| Status | Meaning |
|---|---|
| `running` | Still busy. Long batches write this every 25 commands |
| `done` | All commands ran; some may have been refused |
| `stopped` | Stopped at a refusal, because of `stopOnError` |
| `rejected` | Nothing ran: unreadable file, or planned for another loaded city |
| `aborted` | The city was closed, or an error broke off the batch |

Each result has `index` (place in the batch, from 0), `id` when the command had one, `ok`, and `error` when it was refused. The other fields depend on the command and are listed in [Commands](COMMANDS.md). For example:

```json
{
  "settings": {"width": 6, "depth": 8, "minFloors": 1, "maxFloors": 1},
  "roadPoint": [1088.0, -1569.0],
  "lots": [{"index": 610, "center": [1094.0, -1593.0], "cells": [4, 8], "tooLargeForPopulation": false}],
  "cost": 2710.0,
  "index": 0,
  "id": "bus depot",
  "ok": true
}
```

`tooLargeForPopulation` warns that the city is still too small for a building of that size.
