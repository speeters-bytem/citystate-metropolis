# Changelog

## 0.23 (2026-12-24)

This also brings version 0.22, which was not published here on its own.

**Ask by voice, and hear the answers**

- Hold "Hold to talk" in the Ask Claude tab, or the key V, and ask your question. Your words appear in the text field. Check them and press Ask: voice never sends a question by itself, and never builds.
- New answers can be read aloud, by a Windows voice for the language of the answer.
- Both are off by default. Turn them on in the mod's options under "Voice", and start the helper `voice.ps1` yourself. The mod never starts a program.
- The speech is handled on your own PC. English works with Windows itself. For other languages, and for fewer mistakes in English, you can add [Whisper](docs/VOICE.md#whisper): a free program of about 200 MB. An assistant can set it up for you after asking you first.
- The new guide [Voice](docs/VOICE.md) tells how to start, how to choose another language or voice, and how to check and remove it.

**For assistants and scripts**

- `python guide.py answer` has `--language`, so that the right voice reads the answer.
- New files: `voice.json`, `voice-heard.json` and `voice-ready.json`.

**Best practices**

- New findings about taller homes, starting a new neighbourhood, private schools, left turns at busy crossings, bus lines and free tickets.

**What was tried in the game:** voice has worked for one player. In a test with 24 short questions spoken by computer voices, Whisper had every word right in 22.

**Known problem:** the talk button is hidden while both voice options are off.

**Not tried yet:** other languages than English and Dutch, and slower PCs. The parts of 0.20 and 0.21 that were not tried yet are still listed below.

## 0.21 (2026-12-24)

**The window shows whether an AI is listening**

- The guide window says when an assistant is listening, when it is busy and when it last gave a sign, and when nobody is. A question that nobody has read is kept for the next assistant that starts listening. Needs the newest `guide.py`.
- "Copy for another AI" copies the question that is still open when nothing new is typed.

**Better traffic estimates in plans**

- The estimate now counts traffic lights, signs, roundabouts, and the drivers who would take a new bus line. It still leaves out free tickets and lanes at crossings; the card says so.
- A year after a plan is built, the mod compares the estimate with the real traffic, and the card says how far off it was. From three checked plans on, the range on new cards is at least that wide.
- The estimate stays rough. The figures for signs come from 59 signs in one city, most of them without a queue, and the bus passengers were not compared with a real bus line.

**Fair play also covers the funding of services**

- The city pays the average funding of the month. The game charges a whole month at the last setting, so funding that was lowered just before payday made a month cheaper. Changing how a private school is paid is not covered.

**What was tried in the game:** the mod loads with a city without errors, trial plans with lights, a roundabout and a bus line get a price and a traffic estimate, and the sign that an assistant is listening arrives.

**Not tried in the game yet:** how the new texts look on the screen, a settlement of service funding on payday, and an estimate checked after a year. The parts of 0.20 that were not tried yet are still listed below.

**Now confirmed in the game, on 2.0**

- `edit_lot` with only a higher floor limit: ten finished blocks of homes grew from 1,386 to 2,310 residents, and nothing was demolished. Painting a new layout has not been tried yet.

## 0.20 (2026-12-24)

**Fair play, on by default**

- The mod refuses what the game has no button for: `swap_jobs` and `rethink_trips`. It always charges for building.
- The city gets the average tax rate of the month, also for changes with the game's own sliders. The game pays a whole month at the last rate, so a tax that was raised just before payday brought in a full month of it. The mod settles the difference on payday and says so. **A settlement has not been seen in the game yet.**
- You can turn it off in the options. See [fair play](docs/HOW-IT-WORKS.md#fair-play).

**Guide window: four tabs, Overview, Plans, Year and Ask Claude**

- **Plans.** Say what you want, and the assistant gives two or three plans as cards, with the price, the monthly cost and an estimate of the traffic. "Show" draws a plan on the ground. Build it yourself, or press "Let Claude build it": permission for that one plan, for at most the price on the card. After 12 months the card compares the result with what was expected.
- **City council.** A treasurer, a traffic engineer and a residents' advocate are for or against each plan, based on the figures.
- **Designing in your own words.** "Make this street greener", or point at your plot and at an example. "Put it back" gives changed plots their old layout again, at the game's price.
- **Year.** The figures that moved most in the last game year, the likely cause, and one goal. This needs no AI.
- **For free AI chats.** "Copy for another AI" copies your question with a short summary of the city, and "Paste the answer" shows what came back and marks the places it names. Nothing in it is carried out. See [which AI can you use](docs/AI-PLANS.md).
- **Light mode**, an option for an assistant with a small allowance: it answers from the short summary alone.
- "Clear" empties the talk, the marks and the plans you did not choose.
- The details for power, water and waste show only plants you can do something with, and what growing them costs.

**What was tried in the game:** the mod loads, the four tabs open, the planner prices plans and refuses wrong steps, and the assistant answered a question from the Year tab.

**Not tried in the game yet:** the plan cards on the screen, "Let Claude build it", changing a finished plot, "Put it back", and the result of a plan after 12 months.

**Known problem, fixed in 0.21:** when no assistant is listening, the talk only says "Waiting for Claude to pick it up". Check that `python guide.py wait` is running.

**Files and scripts**

- New files: `diary-<city>.json`, `choices-<city>.json` and `plan-figures.json`. `state.json` has `fairPlay` and `diary`. See [exported data](docs/DATA.md).
- `add_road`, `add_bus_line` and `add_props` now support `maxCost`.
- `guide.py` has `plans`, `along`, `copy`, `build` and `undo`.
- The check before new homes asks for a traffic score of 75 instead of 90.

## 0.19 (2026-12-24)

**Fixed: price requests that did the work for real**

- A command that has no price now refuses `"quote": true` and does nothing. Up to version 0.18 the mod carried it out. **Update the mod, also when you only use the scripts.** Not yet tried in a running city.
- `set_funding` now supports `quote`, and reports `monthlyBefore` next to `monthly`. **The price request has not been tried in a running city yet.**

**Guide window**

- "Details" beside each tip shows what is behind it: every part by itself, the places with a "Show" button, and what to do. The new command [`inspect_tip`](docs/COMMANDS.md#inspect_tip) gives the same details.
- Small charts beside the tips show the last 24 months.
- While you wait for an answer, the talk shows what the assistant is doing, with a timer. `python guide.py progress "..."` sends those lines.
- The window is up to a quarter larger, fitted to the screen, and every button has a tooltip.
- The numbers of all tips and details have been checked in a running city. **The look of the window, scrolling and the tooltips are not confirmed yet.**

**Warning when the city stands still**

- While the game window is minimized, homes, jobs, schools and construction stand still, but time, cars and money go on. `warnings` now says so. **Not yet tried with a window that was really minimized.** Another window in front of the game is fine.

**Now confirmed in the game, on 2.0**

- `set_tax`, `set_funding`, `expand_service`, and zoning a shop.

## 0.18 (2026-12-24)

**Known problem: some commands ignore `"quote": true` and do the work for real. Fixed in 0.19**

- This holds for version 0.18 of the mod and all earlier ones, and for these commands: `set_funding`, `move_fund`, `repay_loan`, `add_props`, `remove_props`, `remove_pond`, `remove_bus_line`, `rethink_trips`, `swap_jobs`, `set_signals`, `set_lanes`, `move_junction`, `set_road_curve`, `set_speed` and `save_city`. Some of them move money or cannot be undone. Do not send them with `quote`.
- **Get the newest `bridge.py`.** Since a later update on 2026-12-24 it refuses such a request before it reaches the game. A program that writes `commands.json` itself is not protected.
- The mod itself is fixed in version 0.19.

**Guide window**

- Fixed: you can zoom with the mouse wheel while the mouse is over the window, the caption moves aside for the window, and the marks on the ground go away when you close it. **Not confirmed on screen yet.**
- New tab **Overview**: eight tips with the numbers of your city, the worst on top. The mod works them out itself, so this needs no AI. "Ask" beside a tip sends it to the assistant. `state.json` has the same list under `tips`. The numbers have been checked in a running city, the window itself not yet.
- The talk with the assistant is now under the tab **Ask Claude**.

**History**

- The mod keeps the main figures of the city every month, also after a restart, in `history-<city>.json`. `python bridge.py trend` shows them.

**Loading a city**

- The game lets all parked commuters leave within 12 months after loading, which gives a wave of traffic about a year later. The mod now spreads those departures as in a running city. This belongs to the option "Help prevent the jam after loading a city". It ran in one large city, for 7,643 commuters. **Whether it prevents the wave has not been measured yet.**

**Now confirmed in the game, on 2.0**

- `set_tickets`: free tickets were set on the bus lines of a city, and riders went from 823 to 1,344.
- `set_roundabout` with `remove`: the first roundabout was turned back into a junction with lights, and the city got the full price back. It had not helped the traffic at that place.

## 0.17 (2026-12-24)

**This version needs game version 2.0 or later.** It also brings versions 0.14 to 0.16, which were not published here on their own.

**Guidance mode**

- Press G in the game to ask an AI assistant what to do next, what to do at the place under the mouse, or a question of your own. The answer appears in the same window, with spots marked on the ground, and you build it yourself. It works with "Accept commands" off. An assistant must be running `python guide.py wait`. See [GUIDE.md](GUIDE.md). This has worked in the game. The option "Guide: ask the AI for advice in the game" turns it off.

**Known problems in the guide window**, fixed in 0.18

- It gets in the way of zooming, and of the caption that explains what is being built.
- The marks on the ground stay after you close the window. They go away with the next answer that has no marks.

**For game version 2.0**

- Reading the city, saving and the sovereign fund have worked on 2.0. Earlier versions of the mod cannot export a city there.
- `set_roundabout` turns a junction into a roundabout, or a dead end into a turning circle. One roundabout has been built in the game, in place of traffic lights. **One with buildings in the way is not tested yet.**
- `set_land_tax`, with a forecast. `set_tickets` makes bus lines free. `set_school` sets how a private school is paid. `zone` takes `PrivateElementary` and `PrivateHighSchool`. Bus streets have `busStreet` in `roadStyles`. **Not really carried out in the game yet:** asking for the price or effect works for `set_land_tax` and zoning a private school. `set_school` and building a bus street have not been tried at all.
- `edit_lot` changes the building, parking, height limit, classes or colour of a finished lot while its building stays, and `inspect_lot` shows its layout. **At the time, `edit_lot` had only been tried with `quote`.**
- `add_park`, `add_plaza`, `add_pond` and `add_trees`, and a command to remove each. **None of these has really been carried out yet.** Prices worked for parks, plazas and trees. A pond has only been refused, on a slope.
- Zoning new offices has worked on 2.0. `change_road` worked on 1.2. **On 2.0 only its price has been tried.**
- `state.json`: `greenery`, `landTax` and `landTaxIncome`, `tickets` and `freeTickets` per bus line, `roundabout` per junction, `busStreet` per road style and `parkKind` per prop. `lots.json`: `schoolMode`, `tiles`, `landTax` and `landTaxPoints`.

**Traffic**

- `swap_jobs` lets two drivers swap jobs when both together live closer to work. On game version 1.2, 2,843 swaps took the average distance to work from 1,069 to 972 metres. **Not tested on 2.0 yet.**
- `rethink_trips` takes `all`, which gives everyone who is at home a new route. People now always keep the moment they leave, so the command no longer sends them out in a wave.

**Other**

- The forecast for the low-income tax was right in a second comparison, on 1.2: 6,131 a month less forecast, 6,130 measured.
- The option for loading a city is now called "Help prevent the jam after loading a city".
- Best practices: a chapter about game version 2.0, and lessons on signs, job distance, land tax and the fifth star.

## 0.13 (2026-12-23)

- **The mod now changes what happens when you load a city.** The game puts many people who are out shopping back on the road while it loads, which can jam a large city. The mod keeps their cars parked at the shop. The option "Prevent the jam after loading a city" turns this off. **Tested with one load of one large city:** 3,151 people were driving afterwards, against about 6,000 after an earlier load of the same save, and no roads were locked, against 24. See [loading a city](docs/SETUP.md#loading-a-city).
- `state.json`: `shoppersKeptInside`, how many people this kept at their shop.
- The month and day are shown at the top of the screen, next to the coordinates. The option "Show the month and day" turns this off. This has worked in the game.
- Best practices: narrow pieces in wide roads, traffic waves, university funding, bus depots and loading a city.

## 0.12 (2026-12-23)

- Locked roads: `locked` in `state.json` marks a direction that is full while hardly a car gets through, because there is no room behind its crossing. The jam then probably starts further on. This has worked in the game.
- Locked roads have their own warning, and come first in `python bridge.py traffic`. Warnings about other full roads tell how many cars get through.
- `python bridge.py traffic` also shows how many cars pass.
- The number of lanes is right straight after a road change, also while the game is paused. **Not tested in the game yet.**
- The game's log no longer shows "Script error (BridgeRunner): Start()". That message was harmless.
- The guide says which traffic fields can be `null`.
- Best practices: gridlock, widening roads, depots, small utilities and university funding.

## 0.11 (2026-12-23)

- `save_city` and `python bridge.py save` make a new save, and never write over another. `send` does this by itself before a plan that takes down five or more roads and buildings.
- `change_road` gives a road another width or type and keeps its junctions and bus stops. With `quote` it reports the price and what would be demolished. This has worked in the game.
- `remove_road` and `remove_lot` take `quote` and `maxCost`, and are refused when they cost more than the city has. `python bridge.py price plan.json` asks for the price of a whole plan.
- Bus stops come back when a removed road is built again in the same place. This has worked in the game.
- `state.json`: cars, capacity, load and queue for each direction of each road. `python bridge.py traffic` lists the busiest roads, and `python bridge.py history` shows where a jam started. The counts and queues work in the game. **The capacity, and so the load, is an estimate that is not compared with real traffic yet.**
- A warning before a road jams, on the screen and in `warnings`. The option "Warn before a road jams" turns off the message on the screen. **The message on the screen has not been seen in the game yet.**
- `state.json`: `people` counts who drives, rides, is at home or at work, and when they leave. `transit` tells how many buses are missing and why.
- **`send` now refuses new homes in a city of 5,000 residents or more when traffic, jobs or roads are not ready for them.** See [the check before new homes](docs/CLIENT.md#the-check-before-new-homes).
- New scripts: `capacity.py`, `homes_guard.py` and `roadwatch.py`.
- `check.py` warns earlier: from 90% for police, hospitals and schools, and from 105% for other services.
- `repay_loan` has now worked in the game, and the tax forecast was compared with one real change.
- Best practices: many new lessons on traffic jams, bus lines, schools and new homes.

## 0.10 (2026-12-23)

- `set_tax` reports what the new rate does to the monthly balance, incomes and jobs. With `quote` it only reports. `python bridge.py tax LC 12` asks the same. **Compared with one real tax change: see [set_tax](docs/COMMANDS.md#set_tax).**
- Warnings before power, water or waste runs out: on the screen, in `warnings` in `state.json` and `results.json`, and with details in `utilityForecast`. The option "Warn before power, water or waste runs out" turns off the message on the screen. **No warning has appeared in the game yet, and the growth and the months left are not checked.**
- `probe` can report water depths, and `python bridge.py water` draws a map of the water.
- The `quote` of a road includes the price of a bridge, and reports how much of it lies over water. **That price is not compared with a built bridge yet.**
- `milestones` in `state.json` and `python bridge.py milestones`: the goals for the city's stars, with the game's own values.
- `state.json`: `taxPoint` per group. `lots.json`: `context` per school.
- `remove_props`, `garage` and the automatic pause have now worked in the game.
- Best practices: many new lessons on traffic, tunnels, taxes and incomes.

## 0.9 (2026-12-22)

- `state.json`: `carsParked` and `slowedByParking` per road. `lots.json`: `parking`, `carSpaces` and `carShare` per lot.
- `zone` and `zone_row` take `parking`, the game's parking slider, and `garage` for parking under the building. **`parking` did not work as expected in its one test: see [zone](docs/COMMANDS.md#zone).**
- `check.py` lists the buildings shortest of parking, the streets where parked cars slow the traffic, and the cost per rider of each bus line.
- Installing keeps the Workshop number that the game wrote into the installed mod.
- The mod is on the [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3861179307). The guides explain how to use it without building.
- Best practices: parking, bus lines that cost too much, and large roads for industry.

## Documentation (2026-12-22)

- [AGENTS.md](AGENTS.md): a guide for any AI assistant, from a PC with only the game to building in a city. The README has a text to paste.
- `street.py` lists the lots along a road that would leave if the street lost its trees.
- Best practices: buses and growth, widening streets, right turns, and businesses by class.
- Deposits with `move_fund` have now worked in the game.

## 0.8 (2026-12-22)

- Captions: `say` shows a text at the bottom of the screen, such as what is being built and why. `look_at` takes the same `text`. The new option "Show what is being built and why" turns captions off.
- The message in the game after a batch is clearer ("Claude: 6 done, 2 not possible here"), and no longer appears for quotes and commands that only read.
- `lots.json`: `landValueNeeded` and `landValueTooLow`.
- `check.py` lists abandoned buildings with the reason, and buildings that will leave because their land value is too low.
- The price of `expand_service` now counts in `charged`.
- Best practices: the land value each building type needs, no offices near factories, checking demand before zoning, and enough buses per line.

## 0.7 (2026-12-22)

- A line at the top of the screen shows the coordinates under the mouse and the direction the camera faces.
- `look_at` moves the camera to a place, so you can watch the work.
- Two new options turn these off: "Show coordinates and direction" and "Move the camera to the work".
- `send` crashed when it showed the quote of a road. The published 0.6 already had this fix.
- Best practices: how to widen a jammed street without demolishing anything, and results of expanding a service.

## 0.6 (2026-12-22)

- Services: `expand_service` adds floors to a service building, and `set_funding` sets its funding slider. `set_funding` has worked in the game since.
- `zone` reports the `jobs` and the `monthly` cost of a service, also with `quote`. **Not tested in the game yet.**
- `add_road` takes `quote`.
- `lots.json`: `capacity`, `monthlyCost` and `funding` per service building. `state.json`: `budget.wageIndex`.
- `check.py` uses the capacity from the game, and counts the fixed monthly cost of each building.
- Best practices: a few large service buildings cost less than many small ones, and expanding comes before building new.

## 0.5 (2026-12-22)

- Game speed: `set_speed` pauses the game or sets its speed.
- Money: `move_fund` moves money in and out of the sovereign fund, and `repay_loan` repays the loan.
- The mod pauses the game at the start of a month when the city loses money and the cash lasts less than three months. The option "Pause when the money runs out" turns this off.
- `state.json`: `speed`, `alarm`, `budget.fund` and `budget.roadsUpkeep`.
- `check.py` lists service buildings that are too full or short of staff, and neighbourhoods with low scores.
- Best practices: lessons on bus lines, the monthly cost of services, and parks.

## 0.4 (2026-12-22)

- Buses: `rethink_trips` asks people who are at home to choose between car and bus again, and counts why others don't take the bus.
- Parks: `add_props` and `remove_props` for trees, benches and other props.
- `state.json`: `propTypes` and `parksUpkeep`. `lots.json`: `nature` and `environment` per lot.
- Best practices: lessons on traffic lights, bus lines, landfills and parks.

## 0.3 (2026-12-22)

- Bus lines: `add_bus_line`, `remove_bus_line`, and `transit` in `state.json`.
- Junctions: `set_signals`, `set_lanes`, `inspect_junction`, and `signals` per junction in `state.json`.
- First version published on GitHub.

## 0.2 (2026-12-22)

- `set_tax`.
- `quote` and `maxCost` for `zone` and `zone_row`.

## 0.1 (2026-12-22)

- Export of the city to `state.json` and `lots.json`.
- Roads: `add_road`, `remove_road`, `move_junction`, `set_road_curve`, and `probe` for terrain heights.
- Zoning: `zone`, `zone_row`, `remove_lot`.
- Loan guard: anything that costs more than the balance is refused unless the command allows a loan.
