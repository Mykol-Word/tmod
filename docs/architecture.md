# Architecture

```
 s&box game (Code/)                         bridge (Bridge/)          gmod server
+---------------------------------+        +----------------+        +-----------+
| presentation  scene, ui, sound  |        |                |        |           |
| gmod api      ents, net, vgui   |        | pairing        |        |           |
| lua runtime   client lua        |  ws    | udp relay      |  udp   | unmodified|
| content       gma bsp mdl vtf   |<------>| steam ticket   |<------>| srcds     |
| protocol      netchannel, state |  8080  | downloads      |        |           |
+---------------------------------+        +----------------+        +-----------+
```

## Why a bridge

Platform games have no raw sockets. They do have `Sandbox.WebSocket` and `Http`, which can reach localhost on ports 80, 443, 8080 and 8443 only, and refuse ip addresses. So the player runs a small program that listens on `localhost:8080` (or 8443) and relays.

The bridge relays raw datagrams and never parses the source protocol. A protocol fix then ships as a game update, not as a new download for every player.

What only the bridge can do:

| Job | Why the game cannot |
| --- | --- |
| Udp to the server | no sockets |
| Steam auth ticket for app 4000 | the game runs as s&box's own app |
| Workshop downloads | needs steam, or valve's steamcmd |
| FastDL from ip addresses | `Http` refuses them |
| A server of the player's own | games cannot start programs |

## Bridge security

Any web page or other s&box game on the machine can try to reach a localhost port. An open one would be a free udp cannon, so the bridge:

- listens on localhost only
- refuses requests with an `Origin` header (web pages) or a host other than localhost (dns rebinding)
- relays nothing until the game sends the pairing code, which it gets once the player presses Allow in the bridge's window
- talks to one server per connection and drops datagrams from anywhere else
- starts one program only, gmod's own dedicated server, with map, gamemode and setting names checked and their values cleaned of what could end them in a config
- downloads only from addresses given as an ip, never follows redirects, and refuses private networks unless the game server is at that very address

## Bridge frames

Binary websocket messages, one byte of type then the payload. Defined once in `Code/Bridge/BridgeFrame.cs`, which the bridge project also compiles.

| Frame | Direction | Payload |
| --- | --- | --- |
| Hello | both | pairing code; answered with the bridge's version (1 byte, `BridgeVersion`) when accepted |
| Open | both | `host:port`; echoed empty when ready |
| Ticket | both | empty request; steam id (8 bytes), then the ticket |
| Datagram | both | one raw udp datagram |
| Error | to game | reason, utf8 |
| Fetch | both | `workshop/<id>:<version>`, with the next ones after commas and version 0 for those not here, `installed/` and a map or package of the server or gmod installed here, `gmod/` and a package, phrases, captions or particle file of the installed gmod, or a web address; a 1 with the file's size (8 bytes) and version (4 bytes), or a 0 and why not |
| Progress | to game | bytes received and expected (8 bytes each) |
| Chunk | both | offset (8 bytes) and, if less than 1 mb is wanted, the length (4 bytes); the fetched file from there |
| Close | to bridge | empty; the bridge passes on what came before it, then hangs up |
| Servers | both | `internet`, `lan`, `friends`, `favorites` or `history`; any number of times a 1 with servers as steam's `gameserveritem_t` describes them (372 bytes each), then a 0 and why there are no more, which is empty if that was all |
| Voice | both | a byte for what it is about (`VoiceFrame`). To the bridge: turn the microphone off or on, or decode with the sample rate (2 bytes), who speaks (1 byte) and their packet. To the game: a packet of the player's own, or who speaks and their voice as 16 bit samples |
| Pair | both | empty request; the pairing code once the player allowed it |
| Stored | to bridge | empty; the game has all of the fetched file, so the bridge can delete its copy |
| Host | both | a byte for what to do (`HostFrame`: status, install, start, stop), with `HostSettings` as json to start; how the server is doing, as a `HostStatus` in json |

## Finding servers

Steam takes gmod to be running for as long as the program that signed in as it runs, and then refuses to start the real one. So the bridge signs in through a second program (`SteamHelper`, the same exe) that only lives while a connection needs steam: `SteamUser` starts it, asks it things through a pipe and ends it when the game leaves. Real gmod can be started whenever the player is not on a server.

Steam keeps the list of servers, and only a program signed in as gmod gets it, so the bridge asks steam and `ServerBrowser` reads the answer as it comes in. Favourites and servers played before are kept by the game (`KnownServers`) next to steam's own, and asked about themselves one by one. Accounts without gmod get no list, but can join by address.

## Hosting

The menu starts a server as gmod's does: a map, a gamemode with its own settings, and who can join. It is facepunch's dedicated server, unmodified, which the bridge installs through steamcmd (`HostedServer`) and the game then joins like any other. The bridge writes its config and one server script, which makes whoever plays on this machine the host and has the others download the addons. The server stops with the bridge, or a minute after the last game left.

It is kept in the bridge's folder; `server-folder.txt` there names another one for those who have a server already.

## Scenes and keys

The game starts in `menu.scene`. What is behind the menu is part of that scene: `MenuBackdrop` moves it and `GroundLook` gives its ground and ramps gmod materials, from what maps use for missing content. `MenuMusic` plays its quiet loop there, on the music volume. That loop and the taps every menu's buttons make come from `Tools/menu_sounds.py`; a sound's path must not be one s&box itself has, or that one is played instead. Joining a server opens `gmod.scene`, and leaving it for any reason goes back to the menu, which says why. `GameMenu` is the same menu in both; escape opens it over a server, unless a script's `OnPauseMenuShow` says no. Escape twice, or with shift, opens it even then. `BridgeLink` looks for the bridge while the menu is shown, which is locked to the page that sets it up until it is there. Its console shows what scripts and the server print, and runs commands as gmod's does.

The loading screen stays until the map is drawn smoothly. The first visit to a map compiles its shaders, which can hold up the game for many seconds, so `GameClient` does not count a long frame as a silent server.

The platform keeps F1 to F12 and no game can take them. Alt and the row from 1 to = stand for them (`FunctionKeys`), for scripts that watch the key too. `gm_showhelp`, `gm_showteam`, `gm_showspare1` and `gm_showspare2` are console commands, so players can bind the keys themselves (`bind f1 gm_showhelp`); the menu has buttons for them and shows the lines to type.

## Downloads

A server lists files its players need in the `downloadables` table. Workshop addons come first, as `<id>.gma`, since they may hold the rest.

- **Workshop**: the bridge gets valve's steamcmd (about 180 mb with its updates) and has it download the addon without an account, as gmod's own servers do, a few of the server's addons at a time. Then the game copies it to `gmod/workshop`, shared between servers and replaced when the addon is updated, and the bridge deletes steamcmd's copy. An addon the player's own steam has is read from there, and one that is private or steamcmd cannot get is downloaded by it. What steam has is never deleted, as it notices and downloads it again. The bridge asks steam's web api for the versions of all the server's addons at once, so those already here are not fetched again
- **FastDL** (`sv_downloadurl`): the game asks for the `.bz2` first, then the plain file. Addresses without a name go through the bridge
- **The connection**: whatever the web does not have is asked of the server itself

Up to 8 files from the web come at once. The bridge has steam queue the next 5 addons while one is fetched, and gives up on those that were removed from the workshop after 3 seconds.

Files from the web and the server are kept apart per server in `gmod/downloads`. Two kinds are shared between servers, since their hash proves they are the same:

- **Scripts** (`gmod/lua`, `ScriptCache`): only those not here yet are asked for, like gmod does
- **The map** (`MapCopy`): servers refuse files over 16 MB unless told otherwise, and expect players to have `gm_construct` and `gm_flatgrass`, which are larger. A copy another server sent is used, or that of an installed gmod, which the bridge reads. Without either such a server cannot be joined

Servers from before gmod's current network format are refused with their version, as gmod itself cannot join them either.

The menu's addons page lists and deletes all of this (`StoredDownloads`).

Addons a script asks for while playing (`steamworks.DownloadUGC`) come the same way.

On a map change the connection stays and everything about the map starts over. A server that wants to send the player to another one can only ask: the player has to press a button first.

## Layers in the game

Each layer only knows the ones below it. The lower six are plain c# with no scene access, so they can be unit tested without the engine.

- **Protocol** `Code/Protocol`: bit buffers, connectionless packets, netchannel (sequencing, reliable streams, fragments, lzss and lzma), net messages, string tables, datatables, entity snapshots, user commands. Output is a list of entities with named properties.
- **Content** `Code/Content`: one virtual file system in gmod's search order (map pakfile, server downloads, workshop gmas, legacy addons, base), then decoders for bsp, mdl/vvd/vtx, phy, vtf, vmt, pcf and sounds.
- **Particles** `Code/Particles`: runs the systems of pcf files step by step the way source does. Functions are found by the names files use, in `ParticleInitializers`, `ParticleOperators` and `ParticleForces`; what is not there is logged. `EngineParticles` says which systems the engine starts by itself. `ParticleRenderer` draws them through the same path as lua's shapes.
- **Movement** `Code/Movement`: source player movement and the convex shapes it collides with.
- **Lua** `Code/Lua`: gmod's dialect of lua 5.1 (luajit). `LuaParser` makes syntax, `LuaCompiler` register instructions, and `LuaThread` runs them on a stack of its own, so coroutines and `pcall` need no threads and deep recursion cannot exhaust c#'s stack. Loops and calls count against a limit so server lua cannot freeze the game, and `pcall` cannot catch running out of it.
- **Gmod api** `Code/Gmod`: the libraries, classes, hooks and enums addons call, each added under its wiki address with `api.Add`. `Vgui` holds gmod's panels, their layout and text, without drawing them. What it needs from the game goes through interfaces such as `IGameWorld`, `IGameScreen` and `IStage`, so it runs in unit tests too.
- **Presentation** `Code/Presentation`: turns entities, materials, panels and sounds into s&box ones. Its `Lua` folder does the same for what scripts draw.

## Movement

Player movement is predicted, so it must reproduce source movement exactly instead of using s&box's controller. `PlayerPrediction` runs each command at once, and with every snapshot goes back to where the server says the player is and runs the unconfirmed commands again. Scripts take part through `IMoveHooks`, which runs `SetupMove`, `Move` and `FinishMove` for every step, also the repeated ones. It collides with the map's own brushes and terrain, and with props' collision shapes or boxes, not with what s&box shows.

Its `Error` is how far the server disagreed. On `gm_construct` that is 0.000 units on open ground. Stairs, swimming and lifts stay under about 0.05, with single steps up to 0.3, also with 120 ms of delay and 3 % loss. A larger one is a bug.

## Running gmod's lua

Servers send every client side script, gmod's own included, so nothing of it has to be shipped. `ClientLua` runs them in gmod's order. `docs/api-coverage.md` says which engine functions do not work; each logs its name once when used.

- `Assets/lua` holds what scripts expect the engine to know: constants, convars, ammo, fonts, stock weapons and phrases. `members.txt` lists every engine function of a client, so that those not written yet fail with a log instead of an error
- Meshes of scripts stay on the graphics card while they move (`StageMeshes`), so only their places are sent each frame
- `images.txt` there gives gmod's materials that no server sends a picture of our own, drawn by `Tools/material_images.py` and, for what players build with, `Tools/build_images.py`. Maps and models from servers that use one of them get it too
- `gestures.txt` there says how hands, head and body move for gmod's gestures and taunts, whose animations are not here. `CharacterGesture` plays them on s&box's people. A server only tells others which taunt it is, so a player's own starts with the `act` they typed once `m_fGestureEndTime` moves on
- `sounds.txt` there gives the names gmod's own sounds go by, with the paths and loudness behind them, written by `Tools/sound_names.py`
- `convars.txt` there lists the console variables scripts expect and their usual values; `+` marks those servers are told, `*` those only kept. `PlayerSettings` keeps the player's under gmod's own names, so the options menu, scripts and the console all change the same ones
- `surfaces.txt` there, written by a server through `Tools/dump_surfaces.lua`, says how gmod's surfaces sound and behave. `ImpactSounds` plays what bullets hit from it, which servers leave to each client
- Servers do not send whoever fires the sounds and flashes of their own gun. `WeaponWatch` finds what a gun did from how its networked state changes, and `weapon_sounds.txt` says how that sounds
- `PoseApi` asks scripts how each player stands and holds their weapon (`CalcMainActivity`, `UpdateAnimation`, `TranslateActivity`), less often for those far away, and `CharacterView` shows the nearest of s&box's animations
- `AnimationEvents` does what animations say happens at points in them, like sounds, flashes and shells, unless `FireAnimationEvent` of the script stops it
- Drawing is recorded into a `PaintList` and replayed when the engine draws, on the screen, on panels, on planes in the world and into render targets. Stencils are kept as pictures of where each number is
- Panels are gmod's own derma running on `Vgui`. Sandbox mode's interface shows the spawn menu, scoreboard and hud where a gamemode does not replace gmod's, filled from the server's own lists
- The context menu's bar, its icons and the groups of the spawn menu are filled from what scripts register, in gmod's order
- `Captions` shows gmod's closed captions, from an installed copy or those scripts bring
- Render views of scripts are cameras of their own (`WorldViews` for the real world, `Studios` for models on panels)

Everything a script writes stays in one folder of the game's storage, and it reaches the web only through the platform's `Http`.

## Showing the world

The server simulates the game, so visuals can be better without breaking anything. Prop physics runs on the server; s&box physics is for client side ragdolls, debris and effects.

- **Water**: the engine draws the world again for every clear or mirroring pool on screen, so `WaterDetail` keeps that for pools within the distance the map sets (`water_lod_control`) and in sight by its own visibility (`BspVisibility`). The rest is opaque, like gmod's cheap water. `MapWater` carries the sea of the skybox room on in the map's own colour, rougher so that it does not glitter
- **Ground detail**: `BspDetail` reads the grass and pebbles of a map, and `GroundDetail` shows those near the player
- **Windows**: `GlassPane` cuts what is left of a broken `func_breakable_surf` out of the map's own surface, with jagged edges as real geometry, and `Shards` throws the pieces
- **Props out of sight**: `PropFader` hides static props past the distances the map gives them, and those in parts that `MapSight` says cannot be seen from where the player or a script's camera looks (`BspVisibility`), as source does. The map itself stays one model, which costs little
- **Shots**: bullets, their marks and the context menu use `WorldView.Shoot`, the same trace scripts get, as the engine only traces what is drawn in its editor
- **Light**: `BspLightmap` reads the light the map was given when it was made, and `MapLighting` takes the sun out of it, so the sun and its shadows are live while bounced and lamp light stay as the author made them. The same light, worked out for the open space, fills a probe volume for props and players. `LightStore` keeps the result in `gmod/light`, as it takes a while. Lamps that flicker or get switched have a style, whose light is kept apart as `LightPart`s and mixed in again whenever the pattern the server gives for it moves on. Models are lit by the `ProbeGrid` of the level they are on, which only works for materials that ask for it, as those of `SourceSurface` do
- **Reflections** are taken at the places the map was made to have them. Lakes are s&box water, and `EyeAdaptation` picks the exposure by source's rule within the map's own limits: it has the brightnesses in the picture counted, and `SourceExposure` keeps all but the brightest 2% below 60% of white. While playing, `PictureTones` shows those tones and the glow of bright light in one step (`source_tones.shader`), in place of the camera's own
- **Smoke**: `StageClouds` draws particles that cover the screen many times over at half or a quarter of the resolution
- **Materials**: `SurfaceLook` reads what a vmt says and `source_surface.shader` shows vmt materials as s&box surfaces, with roughness from what source used for highlights
- **Sky**: a map's own six pictures or gmod's painted sky, in `source_sky.shader`. The miniature skybox room is drawn at its real scale
- **Sky openings**: maps have rooms behind their sky that source never draws, thanks to its visibility data. `SkyOpenings` draws the sky's sides instead: they hide what is behind them, then become as far away as the sky itself
- **Overlays and decals** are cut to the faces they cover, each keeping the light of what is under it. `StandInOverlays` gives those whose files are not here a picture of our own
- **Models** of servers are read, with their textures, on other threads a few at a time, and `ContentModels` hands them to the engine for about a millisecond of each frame, so that someone new does not hold the game up
- **Halos** are drawn as gmod's are: the objects flat into a texture (`halo_shape.shader`), then a glow around that shape (`halo.shader`). The camera's `Halos` does it for every `Halo`, once for all that look the same, so the cost does not grow with a model's triangles. Scripts, the freeze flash, the context menu and the main menu share it
- **Held things** that no shipped weapon resembles are put in the hands of a shipped one by `HeldItem`
- **Entities** are shown slightly in the past to move smoothly. Models from a server keep their own bones; `BorrowedMotion` moves players' ones with s&box's animations, as gmod's are in files servers do not send. Those out of sight are posed every fourth frame only

## Base content

A server never sends gmod's or half-life 2's own files, since it expects every player to have them. Those files are not ours to ship. Paths that no download provides resolve to stand-ins made from s&box assets, matched by size and purpose, and a textured box when nothing resembles them.

`Assets/stand_ins` says what is shown for which path. These are names and measurements, not content:

- `exact.txt`: gmod's construction models that sandbox mode has its own copy of. The meshes match, turned by 270 degrees
- `props.txt`: words in a path, and the shipped model, simple shape or plant to show. The first match decides. Large things without a match are shown as frames or in muted colours
- `sizes.txt`: the bounding boxes of gmod's own models, as a map does not say how large its static props are. Networked entities bring their own size
- `people.txt`, `faces.txt`: words in a character's path, and the clothes, body and face to show
- `bodies.txt`: the hit boxes and joints of creatures and machines, which are built from them. `CreatureMotion` steps their legs at the speed they go
- `skeletons.txt`: the bones, attachments and solid parts scripts and ragdolls ask for
- `entities.txt`, `seats.txt`: the models of things to spawn, and where drivers sit
- `sounds.txt`: words in a sound's path, and what to play for it: a shipped sound, one of the kinds below, or `none`, with a loudness and pitch
- `made.txt`: short sounds `MadeSounds` makes out of tones and noise, like clicks, beeps, hums and energy weapons. The file explains its own format
- `sentences.txt`: which of the voices `StandInSpeech` makes speaks each run of gmod's numbered sentences. They follow the rhythm of speech but have no words
- `soundscapes.txt`: gmod's soundscapes in the order servers number them, and which of the sounds `StandInAmbience` makes is heard in each, written by `Tools/soundscapes.py`
- `ambience.txt`: the same for single sounds of places that maps play

Map materials that are missing get a surface picked by the words in their name (`StandInMaterials`), in the average colour the map gives for them. Fronts of houses, doors, windows and pavements are drawn by `Tools/surface_images.py`, leaves and bark by `Tools/plant_images.py`. Road paint, graffiti, posters, signs, grates, dirt and ivy laid over them are drawn by `Tools/overlay_images.py`, and `overlays.txt` says which is shown for which name.

A file the server does provide always wins over a stand-in.

Players who have gmod installed can let the engine mount it (`InstalledGmod`, on by default, `gmod_use_installed`): its models, materials, sounds and skies then come before stand-ins. What the engine leaves out, like phrases, captions and particles, is read through the bridge (`InstalledPackages`). Nothing may depend on it, so check changes with it off as well.

## What the platform does not allow

- Web pages may be opened by address, but games cannot make their own html or run scripts in pages. Such panels show the page's text only
- Binary modules, source's own compiled shaders and recording videos do not work
- Saves are only kept, since loading them is up to whoever hosts

## Working on it

- Shaders are not compiled while the game runs. After changing one, compile it in the editor so that its `.shader_c` is up to date, and restart the editor if its parameters changed
- Hot reload keeps the values of static fields, so changes to static tables and to files in `Assets/lua` and `Assets/stand_ins` need an editor restart. Restart play after every code change
- Recompiling while playing can cause lua errors and a warning that the scene is still referenced; neither happens in a normal session
- The engine runs every static initializer as it loads the game, before the storage is there. What reads the storage has to wait until it is first asked for
- The engine keeps hold of destroyed components for a while, so those with links to much else drop them in `OnDestroy`
- Every recompile leaves the old code in the editor's memory. Restart the editor before measuring performance
- The engine gives a freed material's name to the next one it loads, so copies of materials are kept for good
