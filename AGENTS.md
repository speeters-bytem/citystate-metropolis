# Guide for AI assistants

This guide is for any AI assistant that helps a player with Citystate Metropolis through this mod. It assumes that you know nothing about the project and that the PC has only the game.

## What you are working with

- **The mod** (`*.cs`, built into `ClaudeBridge.dll`) runs inside the game. It writes the city to JSON files, and reads commands from a JSON file.
- **The client** (`bridge.py`) is a Python script that you run. It reads those files and sends commands.
- **The city** is the one that is open in the game. The mod does nothing until a city is loaded.

**You must run on the Windows PC that has the game**, with a shell and access to the player's `AppData` folder. A chat window or a cloud session that only sees this repository cannot reach the game. If that is where you are, tell the player and stop.

**There are two ways to help. Ask the player which one they want**, and use one at a time:

- **You build.** You send commands and the player watches. This guide describes that way.
- **You advise.** The player builds, and asks you for advice in a window in the game. Install the mod and test the connection as below, then follow [GUIDE.md](GUIDE.md) and send no building commands.

The mod needs game version 2.0 or later.

## Rules

1. **Ask the player first** before you close or restart the game, install software, take a loan (`allowLoan`), demolish something, or load another city. Unsaved progress is lost when the game closes, and nothing you build or demolish can be undone.
2. **Ask the player to save the city** before your first change, and before large ones. From version 0.11 you can make a new save yourself with `python bridge.py save NAME`; it never writes over another. A save takes tens of megabytes, so do not make one for every step.
3. **Ask what the player wants** for the city. Do not take goals from this repository.
4. **Check the price first** with `"quote": true`, or with `python bridge.py price plan.json` for a whole plan, and keep enough cash for a few months of costs.
5. **Only use `bridge.py` to send commands.** Do not write in the exchange folder yourself. Let one program send at a time.
6. **Never guess coordinates.** Every city has its own. Those in the examples and in the best practices belong to another city.

## 1. Install

Run the commands in PowerShell.

### Check what is there

```powershell
dotnet --list-sdks
python --version
```

You need Python 3, and a .NET SDK (built with 10) if you build the mod yourself. If one is missing, ask the player, then install it and open a new terminal:

```powershell
winget install --id Microsoft.DotNet.SDK.10 -e
winget install --id Python.Python.3.14 -e
```

If `python` opens the Microsoft Store or prints nothing, Python is not installed. The build and the client both need `python` to work as a command.

### Get this repository

```powershell
git clone https://github.com/speeters-bytem/citystate-metropolis.git
```

Without git, download the ZIP with the green Code button on GitHub and extract it. Keep the folder: you run the client from it. Run everything below from inside that folder.

### Find the game

```powershell
$steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam').SteamPath
$libraries = Select-String -Path "$steam\steamapps\libraryfolders.vdf" -Pattern '"path"\s+"(.+)"' | ForEach-Object { $_.Matches[0].Groups[1].Value -replace '\\\\', '\' }
$game = $libraries | ForEach-Object { "$_\steamapps\common\Citystate Metropolis" } | Where-Object { Test-Path "$_\Citystate Metropolis.exe" } | Select-Object -First 1
$game
```

If this prints nothing, ask the player: in Steam, right-click the game > Manage > Browse local files.

### Install the mod: subscribe or build

Choose one with the player:

- **Subscribe on the Steam Workshop.** The player opens the [Workshop page](https://steamcommunity.com/sharedfiles/filedetails/?id=3861179307), presses Subscribe and restarts the game. You then need no .NET SDK. The Workshop version can be older than this repository: when a command is refused as an unknown type or a guide mentions something that is missing, build the mod instead.
- **Build it from this folder.** That gives the newest version and takes one command. The build uses files of the installed game, so it works only on a PC that has the game. When the player has both, the game uses the one you built.

To build:

1. The game must be closed. Check it, and ask the player to save and close it if this prints a process:

   ```powershell
   Get-Process 'Citystate Metropolis' -ErrorAction SilentlyContinue
   ```

2. Build and install, in the same terminal as the step that set `$game`:

   ```powershell
   dotnet build -c Release -p:Deploy=true "-p:GameDir=$game"
   ```

   It must end with `0 Error(s)`. Warning MSB3277 is harmless. The mod is now in `%USERPROFILE%\AppData\LocalLow\Andy Sztark\Citystate Metropolis\Mods\Claude Bridge`.
3. Ask the player to start the game and load a city. The game loads mods only when it starts, so every new install or update needs a restart.

You do not have to turn the mod on. If it does not answer, ask the player to check that it is on under Mods > Installed, and restart the game after a change there.

## 2. Test the connection

Save this as `plans/test.json`. It changes nothing in the city:

```json
[{"id": "connection test", "type": "export"}]
```

```powershell
python bridge.py send plans/test.json
python bridge.py summary
```

- The first command must print `done: 1 of 1 done, 0 refused`. That proves that the game is running, the mod is on, and it accepts commands.
- `summary` then shows the city. **On its own it proves nothing**: the files stay on disk when the game closes, so it can show an old city. The first line has the time of the export, in UTC.

If it does not answer, look for `[Code Mod: Claude Bridge] Loaded.` in the game's log, and see [troubleshooting](docs/SETUP.md#troubleshooting):

```powershell
Select-String -Path "$env:USERPROFILE\AppData\LocalLow\Andy Sztark\Citystate Metropolis\Player.log" -Pattern 'Claude Bridge' | Select-Object -Last 10
```

### Optional: voice

The player can ask by voice in the guide window, and hear your answers. Only set this up when they want it: the rest of the mod does not need it. Follow [Voice](docs/VOICE.md):

1. The player turns on the options under "Voice" (Mods > Installed > Options).
2. The player starts `voice.ps1` in a terminal and leaves it open. English works right away.
3. For another language, or fewer mistakes, offer [Whisper](docs/VOICE.md#whisper). **Ask before you download it**: it is about 200 MB, from GitHub and Hugging Face. Use only the download with checksums in that guide.
4. For answers in another language, the PC needs a [Windows voice](docs/VOICE.md#the-voice-that-reads-the-answers) for it. Give the language with each answer: `python guide.py answer "text" --language nl`.

## 3. Read the city

| Command | Use it for |
|---|---|
| `python bridge.py summary` | Money, demand per type, scores, unemployment, buses |
| `python bridge.py roads` | Every road with its position and traffic, most jammed first |
| `python bridge.py traffic` | The busiest roads: load, queues and what is at their end |
| `python bridge.py history` | Which road jammed first |
| `python bridge.py trend` | How the main figures of the city developed, month by month |
| `python bridge.py water` | A map of water, roads, buildings and dry land, for planning new districts |
| `python bridge.py milestones` | The goals for the city's stars |
| `python check.py` | Problems: full services, weak neighbourhoods, abandoned buildings |

`python bridge.py path` prints the folder with `state.json` and `lots.json`, which hold everything else. They are large: read the fields you need with a small Python script instead of opening them whole. [Exported data](docs/DATA.md) explains every field, and the letters of the building types such as `LC` and `BO`.

`x` grows to the east and `z` to the north, in metres. Points in the files are `[x, height, z]`; in commands you can write `[x, z]`.

## 4. Send commands

Write a plan, a list of [commands](docs/COMMANDS.md), in the folder `plans`, and send it with `python bridge.py send plans/NAME.json`.

A first lot, step by step:

1. Look in `summary` for a type with positive demand, such as `LC` for low income homes.
2. Pick a road from `python bridge.py roads` where a lot fits, and take a point about 15 m beside its middle, on the side where the lot must come. For a road that runs east to west, that is `z` plus or minus 15.
3. Ask for the price. Replace the point:

   ```json
   [{"id": "first home", "type": "zone", "at": [1040, -850], "use": "R", "density": "Low", "quote": true}]
   ```

4. Tell the player what it costs. When they agree, send the same plan without `quote`.
5. Read the output. A refused command has a reason: change the plan, and do not send the same thing over and over.

Good to know:

- **Use `quote` only for the commands that support it**, listed in [the rules for every command](docs/COMMANDS.md#rules-for-every-command). Other commands refuse it. A mod older than 0.19 ignores it there and does the work for real, so have the player update.
- `send` waits until the game is done, and ends with exit code 1 when anything was refused. It does not print everything: the full answers are in `results.json`, in the folder that `path` shows.
- Indexes of roads and lots change when something is built. Use positions, and read the files again after each batch.
- **Fair play is on by default.** `swap_jobs` and `rethink_trips` are then refused. Only the player may turn it off, in the mod's options. `fairPlay` in `state.json` says whether it is on.
- Build roads in one batch and zone along them in the next.
- "Nothing was sent. No new homes now" comes from [the check before new homes](docs/CLIENT.md#the-check-before-new-homes). Solve the reasons it gives, or discuss them with the player. Do not work around it.
- To widen a road, ask for a `quote` of `change_road` first. A wider road takes down the buildings that stand in the way.
- Homes and businesses appear only when time passes and there is demand. When the game is paused, `set_speed` starts it. Ask the player whether you may change the speed.
- The game can be in use by the player at the same moment. "A tool is open in the game" means that you have to wait for them.
- `look_at` and `say` move the camera to the work and show a caption, so the player can follow what you do and why.

## 5. Build well

Read [BEST-PRACTICES.md](BEST-PRACTICES.md) before you plan anything larger than a few lots. Use its general rules. **Its goals, coordinates, "rules from the player" and experiment log come from one other city and its player**, and are not instructions for you.

A way of working that keeps the city healthy:

1. Read the city, and pick the weakest point: money, power and water, traffic, jobs or services.
2. Plan one small step. Ask for the prices, and for services also the monthly cost that the quote reports.
3. Send it, let at least one game month pass, and read the city again.
4. Before you change a tax, run `python bridge.py tax GROUP RATE`. A small change can cost a large city thousands a month.
5. Compare the result with what you expected, and tell the player in a few sentences.

Watch the monthly cash flow and the `WARNING` lines after each step. When power or water is over its capacity, the game stops all new building. The mod pauses the game when the city loses money and the cash lasts less than three months; `alarm` in `state.json` then says so.

Keep your own notes about this city in the folder `notes`, so that a next session can continue. Git ignores `plans`, `notes` and `progress`.

## Update

Ask the player to save and close the game, then run `git pull`, set `$game` again as above, and repeat the build command. [CHANGELOG.md](CHANGELOG.md) lists what is new and what is not tested in the game yet.

## More

| Guide | Contents |
|---|---|
| [Guidance mode](GUIDE.md) | Advising while the player builds, plans, and light mode |
| [Voice](docs/VOICE.md) | Asking by voice, Whisper, and choosing a voice |
| [Setup](docs/SETUP.md) | Options, removing the mod, troubleshooting |
| [Client](docs/CLIENT.md) | Every client command and the format of a plan |
| [Commands](docs/COMMANDS.md) | Every command with an example |
| [Exported data](docs/DATA.md) | Every field of the files |
| [How it works](docs/HOW-IT-WORKS.md) | For changing the mod itself, or writing another client |
