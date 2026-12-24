# Claude Bridge

Build your city together with an AI assistant. Claude Bridge is a code mod for Citystate Metropolis that lets an outside program, such as Claude, read a running city and build in it. The mod and the program exchange JSON files in a folder on your own PC. The mod opens no network connection.

There are two ways to use it. The program can build for you, or it can [guide you](GUIDE.md): you ask for advice in a window in the game, by typing or [by voice](docs/VOICE.md), and build yourself. That window also has eight tips about your city, with details and charts, and a yearly report. Those need no AI.

This is an unofficial, player-made mod. Version 0.23 **needs game version 2.0 or later**. Several new parts have not really been tried in a city yet: the [changelog](CHANGELOG.md) lists them.

## What it can do

| Area | Read | Change |
|---|---|---|
| Advice | what the player asks in the guide window | answers in the game, with spots marked on the ground; plans with their price, which the player can let it build |
| Roads | position, length, style, traffic flow, parked cars, load and queues per direction, history per month | build, curve, change the type, move junctions, make roundabouts, remove |
| Lots | use, residents, jobs, land value, air quality, parking and more | zone homes, shops, offices, industry and services, also private schools; change the layout of a finished lot; remove |
| Services | capacity, users, monthly cost and funding per building | expand a building, set its funding |
| Junctions | lights, signs, lanes | lights, signs, lane links |
| Buses | users, buses and cost per line, and why buses are missing | add and remove lines, make tickets free, and, with fair play off, ask people to rethink their trip and let people swap jobs |
| Parks | the props you can place, monthly upkeep, the score of each park | lay out and remove parks, plazas and ponds; place and remove trees, benches and other props |
| Money | balance, cash flow, debt, demand and tax per group | tax rates and land tax (with a forecast first), the sovereign fund, repaying the loan |
| Power, water, waste | load, growth and months left, with warnings | build plants (as services) |
| People | how many drive, ride, are at home or at work, and when they leave | |
| Game | speed, date, goals for the city's stars | make a new save, pause and set the speed, move the camera, show a caption |
| Map | terrain heights, water | |

It cannot change policies, or lay any transit other than buses.

## Let an AI assistant do it

You need an AI assistant that runs on the PC with the game and can use the command line there, such as Claude Code. An assistant in a browser or in the cloud can read this repository, but cannot reach your game. You can still copy a question to it from the guide window, and paste the answer back.

Is a free plan enough? See [which AI can you use](docs/AI-PLANS.md).

Paste this to your assistant:

```text
I play Citystate Metropolis on this PC and want you to help me build my city through the Claude Bridge mod.
Get https://github.com/speeters-bytem/citystate-metropolis and follow its AGENTS.md from the start:
install the mod, test the connection, and show me a short summary of my city.
Ask me before you install software, close the game, take a loan or demolish anything.
Do not build anything until I have told you what I want.
```

The assistant installs the mod with the game closed. You save and close the game, start it again, and load your city. [AGENTS.md](AGENTS.md) is the full guide it follows.

## Quick start

The mod is also on the [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3861179307). If you subscribe to it there, restart the game and continue with step 2; you then need Python and this folder, but not the .NET SDK. The Workshop version can be older than this one.

You need the game on Windows, the [.NET SDK](https://dotnet.microsoft.com/download) to build the mod, and Python 3 for the client. The client uses only the standard library.

1. Close the game, then build and install the mod from this folder:

   ```
   dotnet build -c Release -p:Deploy=true -p:GameDir="C:\Program Files (x86)\Steam\steamapps\common\Citystate Metropolis"
   ```

   Change `GameDir` to where your game is installed. In Steam, right-click the game > Manage > Browse local files shows the folder.
2. Start the game and load a city.
3. Check the connection:

   ```
   python bridge.py summary
   ```

4. Save a plan as `plan.json`. This one only asks for the price of a home lot, so it builds nothing. Replace the point with one beside a road in your city: the line at the top of the screen shows the coordinates under the mouse.

   ```json
   [
     {"id": "price of a house", "type": "zone", "at": [1290, -770], "use": "R", "density": "Low", "quote": true}
   ]
   ```

5. Send it:

   ```
   python bridge.py send plan.json
   ```

Without `"quote": true`, the same command builds the lot and charges the city. There is no undo, so save your city before you let a program build in it.

## Documentation

| Guide | Contents |
|---|---|
| [Guide for AI assistants](AGENTS.md) | Installing, testing the connection, reading the city and building, step by step for any AI |
| [Which AI can you use?](docs/AI-PLANS.md) | Free and paid plans of Claude, ChatGPT and Gemini, and how much the mod uses |
| [Guidance mode](GUIDE.md) | How an AI assistant advises while the player builds |
| [Voice](docs/VOICE.md) | Asking by voice and hearing the answers, other languages, and choosing a voice |
| [Setup](docs/SETUP.md) | Requirements, installing, options, updating, removing, troubleshooting |
| [Client](docs/CLIENT.md) | Every `bridge.py` command, plan files, exit codes, and the scripts for finding problems and checking traffic |
| [Commands](docs/COMMANDS.md) | Every building command with its fields, an example and what it returns |
| [Exported data](docs/DATA.md) | Every field of `state.json`, `lots.json` and `results.json` |
| [How it works](docs/HOW-IT-WORKS.md) | The file protocol, the source files, limits, writing your own client |
| [Best practices](BEST-PRACTICES.md) | What building a real city with the bridge taught us, with the experiment log |
| [Changelog](CHANGELOG.md) | What each version added |

## Safety

- **Any program that runs under your Windows account can send commands**, because the bridge is an ordinary folder. Turn off "Accept commands" in the mod's options to refuse all commands. The mod then only exports the city, and still pauses it when the money runs out.
- **Fair play is on by default.** The mod refuses what the game has no button for, always charges for building, and counts taxes and service funding as the average of the month. See [fair play](docs/HOW-IT-WORKS.md#fair-play).
- **The bridge does not borrow by accident.** A lot, road, bus line, park or expansion that costs more than the balance is refused, unless the command has `"allowLoan": true`.
- **The game pauses before the money runs out.** At the start of a month, the mod pauses the game when the city loses money and the cash lasts less than three months. You can turn this off in the options.
- **The client saves before a big demolition.** `bridge.py send` makes a new save when a plan takes down five or more roads and buildings, at most once per game month. You can also ask for one with `python bridge.py save`.
- **The client refuses new homes when the city is not ready for them**, in cities of 5,000 residents and more. See [the homes check](docs/CLIENT.md#the-check-before-new-homes).
- **The mod changes two things the game does while loading a city**, to prevent traffic jams. It keeps people who are out shopping at their shop, and it spreads the moments at which parked commuters leave. This works without any commands, and you can turn it off: see [loading a city](docs/SETUP.md#loading-a-city).
- **Plans belong to one loaded city.** The mod refuses commands that were planned for another city, or before the city was loaded again.

## Licence

[MIT](LICENSE). You may use, change and share this mod, as long as you keep the copyright notice.
