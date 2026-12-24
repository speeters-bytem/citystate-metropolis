# How it works

[Back to the README](../README.md)

## One batch, step by step

1. The mod writes `state.json` and `lots.json`.
2. The client reads them and writes `commands.json`.
3. The mod looks for that file twice a second. It reads it, deletes it, and runs the commands one by one, with a few frames in between.
4. The mod writes `results.json`, shows a message in the game, and exports the city again.

The mod waits while the game saves or loads.

## Writing your own client

Any language that can read and write JSON files will do. `send` in [bridge.py](../bridge.py) is a complete example.

`commands.json`:

```json
{
  "batch": "167dad0db6fe",
  "city": "93cc8a3aa1214fdaa76a3b9f81d843d2",
  "stopOnError": false,
  "commands": [{"type": "export"}]
}
```

- `batch` is any id of your own. The results are yours when `results.json` has the same id and its `status` is not `running`.
- `city` must be the value from the current `state.json`.
- Write to a temporary file in the same folder and rename it to `commands.json`, so the mod never sees half a file.
- Send one batch at a time. Wait for the results before you write the next.
- The mod replaces its files while you may be reading them. Try again when a file is missing or locked for a moment.

## The guide window

When the player asks something, the mod exports the city and writes `question.json` in the exchange folder: `id`, `city`, `kind` (`next`, `here`, `done`, `question`, or `tip` for a tip from the overview), `text`, `at` (the point under the mouse, the place of the tip, or `null`), `month`, `day` and `askedAtUtc`.

The answer goes in `guide.json`, written to a temporary file first and then renamed:

```json
{
  "id": "5b1f0c2ad9e4",
  "city": "93cc8a3aa1214fdaa76a3b9f81d843d2",
  "replyTo": "the id of the question",
  "text": "Plant trees between the offices and the road.",
  "marks": [{"at": [1040, -850], "label": "Trees here"}]
}
```

With `progressFor` instead of `replyTo`, the text is shown as what the assistant is doing now, and the question stays open.

`id` must be new for every answer. The mod shows at most 2,000 characters and 8 marks. `guide.py answer` does all this for you.

## Source files

| File | Contents |
|---|---|
| `Bridge.cs` | The mod itself: options, reading commands, roads, taxes, terrain, exporting |
| `Zoning.cs` | `zone`, `zone_row` and `add_park`, through the game's zoning tool |
| `Jobs.cs` | `change_road` and `save_city`, which take more than one frame |
| `Traffic.cs` | Cars, load and queues per road, what people are doing, the traffic history and its warnings |
| `Transit.cs` | Bus lines, through the game's line tool, stops that come back, and `rethink_trips` |
| `Props.cs` | Trees, benches and other props |
| `Junctions.cs` | Lights, signs and lanes |
| `Roundabout.cs` | `set_roundabout`, through the game's roundabout tool |
| `EditLot.cs` | `edit_lot` and `inspect_lot` |
| `Greenery.cs` | Plazas, ponds, trees, and removing parks |
| `Swap.cs` | `swap_jobs` |
| `Guide.cs` | The guide window |
| `Tips.cs`, `Details.cs`, `TipFacts.cs` | The tips on the overview, their details, and the numbers behind them |
| `Chart.cs` | The small charts beside the tips |
| `Standstill.cs` | The warning when the city stands still |
| `History.cs` | The main figures of the city, every month |
| `Loading.cs` | Keeps shoppers at their shop while a city loads |
| `Services.cs` | Expanding and funding service buildings, and their monthly cost |
| `Forecast.cs` | The effect of a tax change, the outlook for power, water and waste, the goals for stars, and water depths |
| `Money.cs` | Game speed, the sovereign fund, the loan, and the pause before the money runs out |
| `ScreenText.cs` | The line with the date, coordinates and direction at the top of the screen, and the captions at the bottom |
| `bridge.py` | The client |
| `keep_workshop_id.py` | Runs during an install: keeps the Workshop number of the installed mod |
| `street.py` | Finds lots that would leave if their street lost its trees |
| `check.py` | Finds overloaded services and weak neighbourhoods in the exported files |
| `capacity.py` | Calculates how many cars a road can take. `Traffic.cs` uses the same numbers: change both together |
| `homes_guard.py` | The check that `bridge.py` runs before it sends new homes |
| `roadwatch.py` | Keeps a log of the traffic flow and warns about roads that slow down |
| `guide.py` | Guidance mode: waits for questions from the game and answers them |
| `mod.json` | The mod's name, version and id. The id also names the exchange folder, so do not change it |
| `ClaudeBridge.csproj` | Build and install |

## What can break after a game update

Building and changing roads, removing lots, and placing and removing props use `SGModEdit`, the game's modding API. The rest goes further into the game:

- **Zoning** drives the game's own zoning tool. That tool follows the mouse, so the mod holds the cursor position and keeps the player's tools closed while a lot is placed. The game's own checks and prices apply.
- **Bus lines** call private methods of the game's line tool. When one is missing, the command is refused with a message.
- **Changing a road** and **saving** call private methods of the game's road tool and save window. When one is missing, the command is refused with a message.
- **Expanding a service** calls a private method of the game's building window. When it is missing, the command is refused with a message.
- **Loading a city** changes the cars of shoppers in the game's own traffic data. When that fails, the city loads as the game does it.
- **Roundabouts, plazas, ponds and editing a lot** use private parts of the game's own tools. When one is missing, the command is refused with a message.
- **Signals and lanes** set the same data as the game's own editors.
- **Exports** read many of the game's own fields. If one is renamed, the mod must be built again, and perhaps changed.

## Changing the mod

`dotnet build -c Release` compiles without installing. To add a command, add a case to `Execute` in `Bridge.cs`, and set `error` to a clear reason when it is refused. Put anything the client needs to know in `data`. Then describe it in [Commands](COMMANDS.md).

Code loads once per game start, so restart the game to try a change.

## Known limits

- There is no undo. Save the city first.
- Widening a road takes down the buildings that stand in the way.
- Only bus lines, no other transit.
- The timing of traffic lights is the game's.
- The mod only works while a city is loaded, and with one city at a time.
