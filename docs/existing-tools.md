# Existing tools

Checked 2026-12-24 by reading the source. "Usable" means the license allows its code in this project.

| Tool | What it has | License | Use |
| --- | --- | --- | --- |
| [Source.NET](https://github.com/SourceDotNET/Source.NET) | c# source engine; its readme says it connects to real gmod servers. Netchannel, datatables for gmod's classes, a large part of the lua api | Source 1 SDK: free distribution only, for modified valve games | Main reference and a second client to compare against. Do not copy code in |
| [sbox-mounts](https://github.com/Facepunch/sbox-mounts) `SourceEngine/` | facepunch's own gma, vpk, bsp, mdl, phy, vtf, vmt and pcf loaders for s&box, listed as fully working for gmod | none stated | Best fit for the content layer. Ask facepunch for permission first |
| [leysourceengineclient](https://github.com/Leystryku/leysourceengineclient) | small c++ client that joins gmod servers. Handles gmod's lua messages only as stubs | MIT, credit requested; `src/valve` is valve's code | Port the netchannel from here, with credit, leaving out `src/valve` |
| [sandbox mode](https://github.com/Facepunch/sbox-public) `game/addons/sandbox` | s&box's own gmod-like game: hud, weapon models, animations and effects, prop lists | MIT; its Envato sounds and `SandboxID` font are not | How the game looks and feels, see below |
| [garrysmod](https://github.com/Facepunch/garrysmod) | gmod's own lua: base gamemodes, derma, libraries (597 files) | none stated | Test corpus. Not shipped: every server sends it |
| [Lua-CSharp](https://github.com/nuskey8/Lua-CSharp) | fast lua 5.2 in c# | MIT | Does not fit: uses `unsafe`, which platform games cannot, and is not 5.1 (no `setfenv`) |
| [MoonSharp](https://github.com/moonsharp-devs/moonsharp) | lua 5.2 in c# | BSD-3 | Does not fit: relies on `System.Reflection`, and is not 5.1 |
| Breen (`Game.Scripting`) | s&box's own c# scripting, callable from published games | part of s&box | Too slow to translate lua into, see below |
| [gmod-mount](https://github.com/cmg-divined/gmod-mount) | community gmod mount | none stated | Superseded by sbox-mounts |

## Sandbox mode: the look, not the rules

A gmod server decides what every weapon, tool and prop does, so sandbox mode's own weapon, tool, undo and networking code has nothing to act on here. What it shows the player is reused:

- `Code/ThirdParty/Sandbox`: hud, spawn menu, scoreboard, kill feed, notices, nameplates, tool info, crosshairs, damage indicators, view models, the physgun's beam and screen, and the tool gun's effects and screen, adapted to read gmod's values. The license is beside it
- `Code/ThirdParty/Menu`: the chat box of s&box's own menu. The platform's chat only shows in s&box lobbies, which this game does not use
- `Code/UI` and `Code/Gmod` hold what feeds these; new interface should start from sandbox mode's version where it has one
- `Localization`: the phrases those use, in every language sandbox mode has
- `Assets/weapons`, `Assets/animations`: animation graphs, view and world model prefabs, effects and screens for the weapon models s&box ships. Weapon graphs and screen materials are only available compiled
- `Assets/models/construction`, `Assets/materials/construction`, `Assets/vehicles/buggy`: beams, gears, wheels, robot parts and a car, only available compiled
- `Assets/ui`, `Assets/shaders`: weapon icons and hud effects
- `Assets/spawnlists/props.json`: which props the spawn menu lists, written by `Tools/spawnlists.py`

The ground textures in `Assets/textures/ground` come from the `benchmark` addon of the same repository, also MIT. Its trees are not in the repository, only in s&box's own files, so they are not used.

Left out for their licenses: the Envato sounds and the `SandboxID` font. Inconsolata is used instead, under the SIL Open Font License (`Assets/fonts/OFL.txt`).

## Icons

- Silk icons by Mark James, which gmod's scripts name as `icon16`: CC BY 2.5, credit required
- Material Symbols by Google, used by `Tools/material_images.py`, `Tools/overlay_images.py` and the interface: Apache 2.0
- Roboto and Poppins, which the words in our pictures are drawn with: Apache 2.0 and the Open Font License

## Lua: our own

Both c# interpreters would need their core rewritten to pass the whitelist, then again for 5.1 semantics and gmod's syntax. The runtime is written here instead, using Lua-CSharp's MIT code as a guide where useful. `math.random` repeats luajit's generator (MIT), since scripts rely on a seed giving the same numbers on the server and its players.

Breen was the other candidate: translate lua to c# and let s&box compile it. Measured in the editor on 2026-12-24, engine 26.12.18, against the lua interpreters on .net 10:

| Test | Breen | Lua-CSharp | MoonSharp |
| --- | --- | --- | --- |
| `fib(32)`, about 7 million calls | 4250 ms | 424 ms | 1486 ms |
| loop, 1 million steps | about 350 ms | 23 ms | 177 ms |

Ours runs `fib(32)` in 385 ms and a million loop steps in 14 ms, measured the same way.

It also stops any script after 1,000,000 loop iterations, has no `goto`, and took 2.2 s to compile 238 kb of source. Worth measuring again if facepunch speeds it up.
