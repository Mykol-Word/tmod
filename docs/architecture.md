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

## Bridge security

Any web page or other s&box game on the machine can try to reach a localhost port. An open one would be a free udp cannon, so the bridge:

- listens on localhost only
- refuses requests with an `Origin` header (web pages) or a host other than localhost (dns rebinding)
- relays nothing until the game sends the pairing code shown in the bridge window
- talks to one server per connection and drops datagrams from anywhere else
- downloads only from addresses given as an ip, never follows redirects, and refuses private networks unless the game server is at that very address

## Bridge frames

Binary websocket messages, one byte of type then the payload. Defined once in `Code/Bridge/BridgeFrame.cs`, which the bridge project also compiles.

| Frame | Direction | Payload |
| --- | --- | --- |
| Hello | both | pairing code; echoed empty when accepted |
| Open | both | `host:port`; echoed empty when ready |
| Ticket | both | empty request; steam id (8 bytes), then the ticket |
| Datagram | both | one raw udp datagram |
| Error | to game | reason, utf8 |
| Fetch | both | `workshop/<id>` or a web address; a 1 with the file's size (8 bytes) and version (4 bytes), or a 0 and why not |
| Progress | to game | bytes received and expected (8 bytes each) |
| Chunk | both | offset (8 bytes); up to 1 mb of the fetched file from there |
| Close | to bridge | empty; the bridge passes on what came before it, then hangs up |

## Downloads

A server lists files its players need in the `downloadables` table. Workshop addons come first, as `<id>.gma`, since they may hold the rest.

- **Workshop**: the bridge has steam download the addon for the signed in account, then the game copies it to `gmod/workshop`, shared between servers and replaced when the addon is updated. If steam cannot, because the account has no gmod, the bridge gets valve's steamcmd (about 180 mb with its updates) and has it download the addon without an account, as gmod's own servers do
- **FastDL** (`sv_downloadurl`): the game asks for the `.bz2` first, then the plain file. Addresses without a name go through the bridge
- **The connection**: whatever the web does not have is asked of the server itself

Files from the web and the server are kept apart per server in `gmod/downloads`.

On a map change the connection stays and everything about the map starts over.

## Layers in the game

Each layer only knows the ones below it. The lower five are plain c# with no scene access, so they can be unit tested without the engine.

- **Protocol** `Code/Protocol`: bit buffers, connectionless packets, netchannel (sequencing, reliable streams, fragments, lzss and lzma), net messages, string tables, datatables, entity snapshots, user commands. Output is a list of entities with named properties.
- **Content** `Code/Content`: one virtual file system in gmod's search order (map pakfile, server downloads, workshop gmas, legacy addons, base), then decoders for bsp, mdl/vvd/vtx, phy, vtf, vmt, pcf and sounds.
- **Movement** `Code/Movement`: source player movement and the convex shapes it collides with.
- **Lua** `Code/Lua`: gmod's dialect of lua 5.1 (luajit). `LuaParser` makes syntax, `LuaCompiler` register instructions, and `LuaThread` runs them on a stack of its own, so coroutines and `pcall` need no threads and deep recursion cannot exhaust c#'s stack. Loops and calls count against a limit so server lua cannot freeze the game, and `pcall` cannot catch running out of it.
- **Gmod api** `Code/Gmod`: the libraries, classes, hooks and enums addons call, each tagged with its wiki address so coverage can be measured.
- **Presentation** `Code/Presentation`: turns entities, materials, panels and sounds into s&box ones.

## Where s&box replaces gmod

The server simulates the game, so visuals can be better without breaking anything:

- lightmaps in the bsp are ignored in favour of s&box lighting built from the map's light entities
- vmt materials are translated to s&box pbr materials rather than emulating source shaders
- prop physics runs on the server; s&box physics is for client side ragdolls, gibs and effects

Player movement is the exception. It is predicted, so it must reproduce source movement exactly instead of using s&box's controller. `PlayerPrediction` runs each command at once, and with every snapshot goes back to where the server says the player is and runs the unconfirmed commands again. It collides with the map's own brushes and terrain, and with props' collision shapes or boxes, not with what s&box shows.

Its `Error` is how far the server disagreed. On `gm_construct` that is 0.000 units for everything but touching props, so a larger one is a bug.

## Base content

A server never sends gmod's or half-life 2's own files, since it expects every player to have them. Those files are not ours to ship. Paths that no download provides resolve to stand-ins made from s&box assets, matched by size and purpose, and a textured box when nothing resembles them.

`Assets/stand_ins` says what is shown for which path:

- `exact.txt`: gmod's construction models that sandbox mode has its own copy of. The meshes match, turned by 270 degrees
- `props.txt`: words in a path, and the shipped model or simple shape to show. The first match decides
- `sizes.txt`: the bounding boxes of gmod's own models, as a map does not say how large its static props are. Networked entities bring their own size
- `people.txt`: words in a character's path, and the clothes or creature to show

A file the server does provide always wins over a stand-in. Player models come without their animations, which are in files servers do not send, so `BorrowedMotion` poses them after a hidden s&box person. Characters no download provides are s&box people dressed by `people.txt`.
