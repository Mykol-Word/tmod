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

Owning gmod: a server with steam authentication refuses a join without a gmod ticket at once (`#GameUI_ServerRejectSteam`), and steam should only issue those tickets to accounts that own it. Without one, only servers running with `sv_lan 1` let a player in. Installing gmod is not needed either way.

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
- [ ] Fog of the map, the skybox and under water, and the map's own sky
- [x] Mdl, vvd, vtx, phy, vtf, vmt, with skins, body groups and animations. Checked against every model and texture a dedicated server comes with
- [x] Stand-ins for props, vehicles, map textures, characters and weapons, from s&box and its sandbox mode
- [ ] Stand-ins for effects and creatures

Done when: spectating a server shows its map, props and players moving.

## 3. Walk around

- [x] User commands: movement, weapons, physgun, tools, vehicles, noclip, death and respawn
- [x] Hud, chat, scoreboard, kill feed, pickups, notices, spawn menu, weapon menu and context menu, until gmod's own can run
- [x] On-screen text, screen fades and shakes, and the network variables lua gives entities
- [ ] Using weapons through the context menu's cursor, driving props, persistent props
- [x] Source player movement with prediction and error correction: walking, sprinting, jumping, ducking, stairs, swimming and noclip. Not ladders, vehicles, slippery floors or what a gamemode's lua changes, such as sandbox's jump boost
- [x] Entity interpolation, animated players and human npcs
- [x] Shots, tracers, impacts and attack, reload and jump gestures of every player
- [x] Player models from addons, moved with s&box's animations, and outfits for gmod's own characters
- [ ] Creature npcs, other gestures, other world events
- [x] Sounds the server starts, the player's own steps and shots. Files servers provide are played, gmod's own are substituted by the ones listed in `Assets/stand_ins/sounds.txt`, and unknown ones are logged
- [ ] Soundscapes, spoken sentences, voice chat

Done when: walking, jumping and bunny hopping on a server shows no visible corrections at normal ping.

## 4. Run lua

Can start any time, only its last step needs milestone 1.

- [x] Parser with `continue`, `goto` and gmod's operators, compiling all 635 lua files of a dedicated server
- [x] Compiler and vm for lua 5.1: metatables, coroutines, varargs, `setfenv`, pcall, instruction budget. Its output is compared with what a real server printed, see `UnitTests/lua`
- [x] Standard library, `bit`, `jit` stubs
- [ ] `include`, `AddCSLuaFile`, `require`, file realms, autorefresh
- [x] Receive the server's client lua

Done when: gmod's own `includes/` loads without errors and its `hook`, `net` and `table` libraries pass tests.

## 5. Gmod api

Order comes from `docs/api-coverage.md`. Tag every binding with its wiki address, `[LuaApi( "surface.DrawRect" )]`, and rerun the report.

- [ ] Globals, `hook`, `timer`, `net`, `util`, `file`, `sql`, `http`
- [ ] Entity, Player, Weapon, PhysObj, Vector, Angle, VMatrix
- [ ] `surface`, `draw`, `render`, `cam`, `mesh`, materials, render targets
- [ ] `vgui` base panels on s&box ui, then derma on top
- [ ] Scripted entities, weapons and effects; usermessages, network vars, datatables
- [ ] Html panels, `sound.PlayURL`

Done when: sandbox, then trouble in terrorist town, then darkrp are playable on public servers.

## 6. Better than gmod

- [ ] Pbr materials from vmt with sensible roughness and normals
- [ ] Real time map lighting, tuned per light entity type
- [ ] Particles from pcf
- [ ] Server browser, bridge installer and in game pairing

## How each part of gmod gets supported

| Part of gmod | Approach |
| --- | --- |
| Server simulation, npcs, prop physics, constraints | stays on the server, only its networked state is shown |
| Addon lua | runs in our runtime; server files are never sent to clients, so only client and shared code matters |
| Gmod's own lua, about 2,000 api members | runs unmodified once the runtime works |
| Engine api, about 3,100 members | written here, most used first |
| Hooks, about 600 | fired from the matching engine event |
| Renderer, lighting, client physics | s&box |
| Player movement | reimplemented exactly, it is predicted |
| Binary modules (`.dll`) | not possible for client modules, `require` fails with a clear log; server ones need nothing |
| Source shaders, `screenspace_general` | mapped to s&box shaders by hand for common ones; custom compiled shaders cannot run |
| VAC | the bridge never touches it; servers that need a vac secured client may refuse us |

## Open questions

- **Ownership.** Public servers ask for a steam ticket for gmod. Test what happens without one, and with `sv_lan 1`. Players without gmod can only join servers that accept them.
- **Gmod's own lua.** Servers do not send it, since every client normally has it. Ship it with facepunch's permission, or rewrite it.
- **sbox-mounts.** Ask facepunch whether its source engine loaders may be used here.
- **Platform rules.** Ask facepunch whether a published game may depend on a separate download.
