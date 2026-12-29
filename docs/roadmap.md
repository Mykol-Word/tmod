# Roadmap

Each milestone ends in something that can be shown working against a real server. Later ones depend on earlier ones unless noted.

## 0. Foundations (done 2026-12-24)

- [x] Bridge relays udp for a paired game
- [x] Bit buffers, server info, join challenge
- [x] Gma reader
- [x] Lua lexer, reads all 597 of gmod's own files
- [x] Api coverage report

Done when: `gmod_probe <ip:port>` in the s&box console prints a live server's info and join challenge.

## 1. Join and stay connected (done 2026-12-24)

- [x] Local gmod dedicated server to test against (app 4020)
- [x] Bridge: steam auth ticket for app 4000
- [x] Connect packet
- [x] Netchannel: sequencing, checksums, reliable streams, fragments, split and compressed packets
- [x] Net messages with a handler or a logged "unsupported" for every type
- [x] Signon to fully connected, convar replies, keepalive, clean disconnect
- [x] Map changes

Done when: the client stays in a local server's player list for ten minutes and chat works both ways.

Owning gmod: a server with steam authentication refuses a join without a gmod ticket at once (`#GameUI_ServerRejectSteam`), and steam should only issue those tickets to accounts that own it. The game then joins without one where the server allows it, which means servers running with `sv_lan 1`. Installing gmod is not needed either way.

Two values in `GameClient` belong to one gmod build and must be updated when gmod is: `GAME_VERSION`, and `SEND_TABLE_HASH`, which `Tools/class_tables.py` reads from a running 64 bit dedicated server. A server refuses clients whose values differ from its own.

Testing against a server on the same machine:

- it ignores datagrams from 127.0.0.1, so the bridge sends from 127.0.0.5
- with `hide_server 1` it does not answer info queries, only join requests
- it does not load `.gma` files placed in `addons/`, only unpacked folders

## 2. See the world

- [x] String tables
- [x] Send tables, class info, entity snapshots and deltas
- [x] File system over a map's pakfile and downloaded files
- [x] Workshop gmas in the file system
- [x] Downloads over the connection, with a cache per server
- [x] Downloads from FastDL and the workshop. Most maps need these, as servers only send files up to `net_maxfilesize` (16 mb by default) themselves
- [x] Workshop addons for accounts without gmod, checked by running the bridge with `--anonymous`
- [x] Bsp geometry, displacements, collision, entities to s&box lights
- [x] Bsp static props and packed textures
- [x] Water surfaces, and the 3d skybox at its real scale
- [x] The map's own sky, light, reflections, overlays and decals
- [x] Rooms behind the sky stay hidden
- [x] Fog as scripts set it, and under water
- [x] Fog of the skybox room, with `SetupSkyboxFog`
- [x] Mdl, vvd, vtx, phy, vtf, vmt, with skins, body groups and animations. Checked against every model and texture a dedicated server comes with
- [x] Stand-ins for props, vehicles, map textures, characters and weapons, from s&box and its sandbox mode
- [x] Stand-ins for effects, creatures, plants and house fronts
- [x] Grass and pebbles on the ground
- [x] Optional: read an installed gmod through the engine's mounts

Done when: spectating a server shows its map, props and players moving.

## 3. Walk around

- [x] User commands: movement, weapons, physgun, tools, vehicles, noclip, death and respawn
- [x] Hud, chat, scoreboard, kill feed, pickups, notices, spawn menu, weapon menu and context menu, until gmod's own can run
- [x] On-screen text, screen fades and shakes, and the network variables lua gives entities
- [x] Driving props, persistent props
- [x] Source player movement with prediction and error correction: walking, sprinting, jumping, ducking, stairs, swimming, lifts and noclip
- [x] Prediction on ladders
- [x] Prediction of what the `SetupMove`, `Move` and `FinishMove` hooks change
- [x] Entity interpolation, animated players and human npcs
- [x] Shots, tracers, impacts and attack, reload and jump gestures of every player
- [x] Sounds of the player's own gun, bullet impacts by surface, closed captions, fast weapon switch
- [x] Hand gestures and taunts, with gmod's own taunt camera
- [x] Player models from addons, moved with s&box's animations, and outfits for gmod's own characters
- [x] Creature npcs, breaking props and bubbles
- [x] Creatures' own movement: legs that step as fast as they go, and wings
- [x] Sounds the server starts, the player's own steps and shots. Files servers provide are played, gmod's own are substituted by the ones listed in `Assets/stand_ins/sounds.txt`, and unknown ones are logged
- [x] Made sounds for those no shipped one resembles. Measured against the originals, not judged by ear yet
- [x] Soundscapes, with generated ambience for those of gmod itself
- [x] Voice chat, and wordless stand-ins for spoken sentences and voice lines

Done when: walking, jumping and bunny hopping on a server shows no visible corrections at normal ping.

## 4. Run lua

Can start any time, only its last step needs milestone 1.

- [x] Parser with `continue`, `goto` and gmod's operators, compiling all 635 lua files of a dedicated server
- [x] Compiler and vm for lua 5.1: metatables, coroutines, varargs, `setfenv`, pcall, instruction budget. Its output is compared with what a real server printed, see `UnitTests/lua`
- [x] Standard library, `bit`, `jit` stubs
- [x] `include`, `AddCSLuaFile`, `require`, file realms
- [x] Reloading scripts a server changes while playing
- [x] Receive the server's client lua, gmod's own included

Done when: gmod's own `includes/` loads without errors and its `hook`, `net` and `table` libraries pass tests.

## 5. Gmod api

`docs/api-coverage.md` lists what is left. Add functions under their wiki address, `api.Add( "surface.DrawRect", ... )`, then run `gmod_missing` on a server and rerun the report with the file it writes.

- [x] Globals, `hook`, `timer`, `net`, `util`, `file`, `sql`, `http`
- [x] Entity, Player, Weapon, PhysObj, Vector, Angle, VMatrix
- [x] `surface`, `draw`, `render`, `cam`, `mesh`, materials, render targets
- [x] `vgui` base panels on s&box ui, then derma on top
- [x] Scripted entities, weapons and effects; usermessages, network vars, datatables
- [x] `sound.PlayURL`, and web pages as far as the platform allows them
- [x] Dupe files, saved with a picture and listed in the spawn menu. Saves are kept, in a format not checked against gmod yet
- [ ] Videos and sentences. They log their names
- [x] Sandbox, darkrp and trouble in terrorist town checked on a local server
- [x] Trying it on public servers: sandbox, darkrp, terrortown, murder, prop hunt, deathrun and zombie survival join and draw
- [ ] 100 frames a second on a full server. 24 armed bots and 250 props spread over a downtown map run at about 88
- [ ] Playing on public servers with others
- [ ] Gmod's own maps for players without gmod, on servers that do not send them

Done when: sandbox, then trouble in terrorist town, then darkrp are playable on public servers.

## 6. Better than gmod

- [x] Pbr materials from vmt with sensible roughness and normals
- [x] Live sun and shadows over the map's own bounced light
- [x] Lamps that flicker, and switch on and off live
- [x] Particles from pcf files of addons, servers and maps. Systems whose files are not here are shown with s&box's own
- [x] Particles that bend the light behind them
- [x] Main menu, escape menu and server browser, with every server steam lists, favourites and those played before
- [x] Starting a server of one's own from the menu
- [ ] Joining a server a friend started that way, from another machine
- [x] A page that lists what is stored, and can delete it
- [ ] A limit on stored addons
- [x] Gmod's console, and alt with a number for the function keys
- [x] The bridge is one file with a window, allowed once with a button
- [ ] Sign the bridge, so that windows does not warn about it

## How each part of gmod gets supported

| Part of gmod | Approach |
| --- | --- |
| Server simulation, npcs, prop physics, constraints | stays on the server, only its networked state is shown |
| Addon lua | runs in our runtime; server files are never sent to clients, so only client and shared code matters |
| Gmod's own lua, about 2,000 api members | runs unmodified once the runtime works |
| Engine api, about 2,200 members on a client | written here, see `docs/api-coverage.md` |
| Hooks, about 600 | fired from the matching engine event |
| Renderer, lighting, client physics | s&box |
| Player movement | reimplemented exactly, it is predicted |
| Binary modules (`.dll`) | not possible for client modules, `require` fails with a clear log; server ones need nothing |
| Source shaders, `screenspace_general` | mapped to s&box shaders by hand for common ones; custom compiled shaders cannot run |
| VAC | the bridge never touches it; servers that need a vac secured client may refuse us |

## Open questions

- **Ownership.** Public servers ask for a steam ticket for gmod, so players without gmod can only join servers that accept them.
- **sbox-mounts.** Ask facepunch whether its source engine loaders may be used here.
- **Platform rules.** Ask facepunch whether a published game may depend on a separate download.
