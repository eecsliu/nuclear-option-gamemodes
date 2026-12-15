# Nuclear Option Gamemodes

A BepInEx plugin and five custom missions for Nuclear Option.

## Install on Windows

1. Install BepInEx in your Nuclear Option game folder and close the game.
2. [Download and extract TankerDuel.zip](./TankerDuel.zip?raw=true). Copy `TankerDuel.dll` into `Nuclear Option\BepInEx\plugins`. Replace any older copy of the plugin.
3. Copy the mission folders you want into `%USERPROFILE%\AppData\LocalLow\Shockfront\NuclearOption\Missions`. Each mission needs its own folder with its mission JSON and `meta.json`. Keep the folder names as provided.
4. Launch Nuclear Option and select a mission from your saved missions. The host runs the mission rules. For multiplayer, use the same plugin version on the host and clients.

## Missions

| Mission | Objective |
| --- | --- |
| **Operation Lifeline** | Blue-only co-op escort. Screen the Intelligence Tarantula while Red fighters start airborne from Broken Atoll. AI wingmen fill open Blue combat slots. They take off from the destination airbase and rendezvous with the Tarantula. Red uses guns against the transport. |
| **Operation Airlift** | Escort your transports and intercept the other side. First to three successful airdrops wins. |
| **Operation Rearguard** | Evacuate personnel from forward bases and get them home. The team that rescues the most people wins. |
| **TankerDuel** | Defend your team's Tarantula and shoot down the opposing tanker with guns. |
| **Tanker Duel 6v6** | Airborne tanker objectives with AI fighter backfill. |

For aerial resupply in the Operations missions, stay within 2 km of your friendly service tanker for 10 seconds. The optional `dev.tankerduel.host.cfg` goes in `BepInEx\config`. It enables tanker air starts in the standard Duel mission.

## Lifeline difficulty

On the host, edit `BepInEx/config/dev.tankerduel.host.cfg`. Under `[Lifeline]`, set `Difficulty = Easy`, `Normal`, or `Hard`, then restart the game. Normal is the default.

| Difficulty | Blue combat slots | Red fighters by human pilot count |
| --- | ---: | --- |
| Easy | 6 | 7 / 8 / 9 / 10 / 11 / 12 |
| Normal | 6 | 8 / 10 / 12 / 12 / 12 / 12 |
| Hard | 4 | 8 / 10 / 12 / 12 |

Easy uses the original co-op scaling of one Red fighter per AI wingman and two per human, with a floor of six. Normal raises the floor to eight and counts three per human. Hard keeps Normal's Red counts and reduces the combined human and AI Blue roster to four. All levels cap Red at twelve.

## Build from source

With the .NET 8 SDK installed, run `dotnet build -c Release -p:NuclearOptionDir="/path/to/Nuclear Option"`. The build uses the game assemblies and BepInEx installed in that game folder. You can override `BepInExDir` to point to another BepInEx installation. The plugin builds to `bin/Release/netstandard2.1/TankerDuel.dll`.

Run `python3 test_mission.py` and `bash test_rules.sh` for the offline checks. Run `python3 operations.py` to regenerate the three Operations missions from the checked-in template.
