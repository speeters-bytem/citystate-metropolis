# Setup

[Back to the README](../README.md)

## Requirements

- Citystate Metropolis on Windows. This version needs Early Access v2.0 or later. Version 0.13 was the last one for v1.2.
- A .NET SDK. The project targets `netstandard2.1` and was built with SDK 10.
- Python 3.10 or later for the client, tested with 3.14. No packages to install.

[AGENTS.md](../AGENTS.md#1-install) has commands that install both and find the game folder.

The build uses the game's own assemblies from your installation. They are not in this repository.

## Install

Without building: subscribe on the [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3861179307) and restart the game. That version can be older than this repository. To build it yourself:

1. Close the game. Code mods load once, when the game starts.
2. In this folder, run:

   ```
   dotnet build -c Release -p:Deploy=true -p:GameDir="<Steam library>\steamapps\common\Citystate Metropolis"
   ```

   You can leave out `GameDir` once the default in `ClaudeBridge.csproj` is right for your PC. Without `Deploy=true` the command only compiles. Installing also runs a small Python script, so `python` must work as a command.
3. Start the game. The Mods window lists "Claude Bridge", with a badge that says it contains code.
4. Load a city and run `python bridge.py summary`.

`Deploy=true` copies `ClaudeBridge.dll`, `mod.json` and `BEST-PRACTICES.md` to:

```
%USERPROFILE%\AppData\LocalLow\Andy Sztark\Citystate Metropolis\Mods\Claude Bridge
```

Warning MSB3277 during the build is harmless: the build ends with "0 Error(s)".

## Options

In the game: Mods > Installed > Options.

| Option | Default | Effect |
|---|---|---|
| Accept commands | on | Off: the mod still exports the city, but leaves `commands.json` alone |
| Guide: ask the AI for advice in the game | on | The window that opens with G. You can choose another key in the game under Settings > Input. See [guidance mode](../GUIDE.md) |
| Light mode: for an AI with a small allowance | off | The assistant gets a short summary with each question and answers from that alone. See [which AI can you use](AI-PLANS.md) |
| Fair play: no payday trick, no job swaps, always pay | on | See [fair play](HOW-IT-WORKS.md#fair-play) |
| Charge the city budget (always with fair play) | on | Off, with fair play off too: roads, lots, bus lines and demolition are free. A lot must still be affordable when it is zoned, because the game charges it first and the mod then gives the money back |
| Pause when the money runs out | on | At the start of a month, pauses the game when the city loses money and the cash lasts less than three months. The reason is in `alarm` in `state.json`. It works even when "Accept commands" is off |
| Warn before power, water or waste runs out | on | At the start of a month, shows a message when one of them is over its limit or soon will be. The warnings in the files stay |
| Warn before a road jams | on | Shows a message when a road is jammed or close to it. The warnings in the files stay |
| Help prevent the jam after loading a city | on | See [loading a city](#loading-a-city) |
| Show the month and day | on | Shows the date at the top of the screen, with the same numbers as `state.json` |
| Show coordinates and direction | on | Shows the coordinates under the mouse, and the direction the camera faces, at the top of the screen |
| Move the camera to the work | on | Off: `look_at` commands leave the camera alone |
| Show what is being built and why | on | Shows the captions of `say` and `look_at` at the bottom of the screen |
| Voice: hold a button or key to ask by voice | off | Shows "Hold to talk" in the Ask Claude tab. The key is V; you can choose another one in the game under Settings > Input. See [voice](#voice) |
| Voice: read new answers aloud | off | See [voice](#voice) |

## Voice

You can ask questions by voice and have the answers read aloud. It is optional, and off until you turn it on:

1. Turn on one or both options under "Voice".
2. Start the helper in PowerShell, in the folder of the scripts, and leave it open while you play:

   ```powershell
   powershell -ExecutionPolicy Bypass -File voice.ps1
   ```

3. In the game, press G, open Ask Claude, hold "Hold to talk" or V, and ask in English.

The helper is not part of the Workshop download: it comes with the scripts in this repository. [Voice](VOICE.md) tells how to use another language, choose the voice that reads the answers, and solve problems.

## Loading a city

The game saves everyone who is out shopping as "at home". While it loads, it puts about two thirds of those with a car on the road at random places, also in the middle of crossings. In a large city that can cause a jam within a game month.

With "Help prevent the jam after loading a city" on, the mod parks those cars at their shop before the first car moves. Each stays there for a random part of a normal visit, so they do not all leave together. The save file does not change. `shoppersKeptInside` in `state.json` tells how many people it kept inside.

The game also lets every parked commuter leave at a random moment in the 12 months after loading, instead of after a stay of 6 to 12 months. That gives fewer trips in the first half year, and a wave of extra traffic about a year after loading. Since version 0.18 the same option spreads those departures as in a running city. This was calculated from the game's code and has not been measured yet.

Keeping shoppers inside was tested with one load of one large city on game version 1.2, so it may not prevent every jam. Turn the option off to load a city as the game does; that works from the next load.

## Update

Close the game, get the new source, and run the install command again.

After an update **of the game**, load a city and run a `zone` command with `"quote": true`. Zoning, bus lines and lane links use parts of the game that are not in its modding API, so a game update can break them. `zoning.missing` in `state.json` names what the zoning code can no longer find; it is `null` when all is well.

## Remove

Turn the mod off in the Mods window, or close the game and delete the `Claude Bridge` folder from `Mods`. The mod stores nothing in saved cities. Roads, lots, bus lines, signals and lanes belong to the city and stay.

The exchange folder and the options are in `ModSettings\353d434897df4684885a63703aeeaa2e`, next to `Mods`. Delete that folder too if you want nothing left.

## Troubleshooting

| What you see | What to do |
|---|---|
| Build error "Game assemblies not found" | Pass the right `-p:GameDir="..."` |
| The build cannot copy the DLL | The game is still running. Close it |
| "Cannot read ... Is a city running with the Claude Bridge mod on?" | Load a city, and check in the Mods window that the mod is on |
| "The game did not pick up the commands" | Check "Accept commands", and that a city is loaded. The client has withdrawn the commands |
| "commands.json is still waiting to be picked up" | An earlier batch was never read. Delete the file named in the message and send again |
| "These commands were planned for another loaded city" | The city was loaded again between reading and sending. Read `state.json` again |
| "A tool is open in the game" | Close the building tool, and approve or cancel lots that wait for approval. The mod waits a minute before it gives up |
| "This game version changed the zoning tool" | The mod needs an update for this version of the game |
| "Nothing was sent. No new homes now" | The client found that the city is not ready. See [the check before new homes](CLIENT.md#the-check-before-new-homes) |
| "This needs version 0.11 of the mod" | The installed mod is older than the scripts. Update the mod and restart the game |
| Residents and construction stand still while the days go on | The game window is minimized. Bring it back up; it does not have to be in front |
| The guide window gets in the way of zooming, or its marks stay | The mod is version 0.17. Update it |
| The guide window says "Is the AI running and listening?" | An assistant must be running `python guide.py wait`. See [guidance mode](../GUIDE.md) |
| The guide window says "No AI is listening now" | Start `python guide.py wait`. Your question is kept as long as the same city stays loaded. If an assistant is running, its `guide.py` may be older than 0.21 |
| The talk keeps saying "Waiting for Claude to pick it up" | The mod is version 0.20, and no assistant is listening. Start `python guide.py wait` |
| "Fair play is on, and the game has no button for ..." | The command is refused on purpose. You can turn fair play off in the options |
| There is no "Hold to talk" button, or it says "Voice is off" | See [when voice doesn't work](VOICE.md#when-it-doesnt-work) |
| `state.json` stays old on game version 2.0 | The mod is older than 0.15. Update it |
| `flowMin` and `flowMean` are `null` | No traffic is running yet |
| A traffic jam soon after loading a save | Update to version 0.13 and check that "Help prevent the jam after loading a city" is on. See [loading a city](#loading-a-city) |
| The game pauses by itself at the start of a month | The city is running out of money. Read `alarm` in `state.json`, or turn off "Pause when the money runs out" |
| The game no longer starts | Start it with the Steam launch option `--no-code-mods`, turn the mod off, then clear the option |

The game's log is `%USERPROFILE%\AppData\LocalLow\Andy Sztark\Citystate Metropolis\Player.log`. Lines from this mod start with `[Code Mod: Claude Bridge]`.
