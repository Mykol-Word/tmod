# Terry's Mod

A full Garry's Mod compatibility layer built in s&box: connect to real gmod servers, download their addons and content, and play, without owning or installing gmod. It is published on the s&box platform; a small separate download, the bridge, carries traffic between the game and gmod servers. The renderer, lighting and physics are s&box's own.

The design and build order are in `docs/architecture.md` and `docs/roadmap.md`; keep them current when either changes.

## Coding Rules

- Code must be concise, minimal and human readable; no over-engineering or premature abstraction
- Little or no comments beyond the function descriptions below; all lowercase, no emojis
- Modular and extensible architecture; keep systems separate from visuals wherever possible
- No hardcoding or shortcut design choices that compromise future flexibility
- Do not abuse language features that make code unreadable
- Do not null or invalid check objects/components whose absence would break the game anyway (e.g. a player's rigidbody); only guard where the missing case is genuinely valid and handled
- Keep unrelated refactors out of focused changes

## Coding Style

- Follow `.editorconfig`: tabs, CRLF, spaces inside parentheses that hold arguments or conditions
- `PascalCase` for classes, methods, properties, and events
- `THIS_IS_A_CONSTANT` for constants
- `snake_case` for local variables, method parameters, and public/private fields
- `kebab-case` for css classes in scss
- Braces on their own line (Allman style)
- One statement per line
- Explicit access modifiers on all members (`private`, `public`, etc.)
- No unused `using` directives
- Functions have a single-line comment above them
- Function comments are one plain sentence saying what the caller gets (result, side effect or precondition)
- Do not restate the name, list the steps, or append reasons and benefits

```csharp
// returns true if the player has no health left
public bool IsDead()
{
	return current_health <= 0f;
}
```

## s&box Specifics

- s&box is not Unity; check engine APIs in the docs or source before using them instead of guessing
- Extend `Component` for scene behavior and keep components focused
- `[Property]` on inspector-exposed values, organized with `[Group( "Category" )]`; add `[Description( "..." )]` where the purpose is not obvious from the name
- Use `OnFixedUpdate` for physics and movement; `OnUpdate` for input, camera and visuals only
- Property values are saved into scenes and prefabs, so changing a default in code does not affect objects already placed
- `MathF` requires `using System;` (it is not in the global usings)
- Editor utilities go in `Editor/`
- Never hand edit generated files (`.csproj`, `.slnx`, `*_c`, `.sbox/`)
- When the editor has the project open, change scenes, prefabs and project settings through it (see the CLI below), not by hand editing json; it can write its own copy back over hand edits
- After code changes, check that the project compiles without new errors or warnings

## Gmod Compatibility

- Servers are real, unmodified gmod servers; never require anything installed on the server
- Never require a gmod install or read from one at runtime; one exists on this machine, so make sure nothing works only because of it
- Match gmod's actual behavior, including quirks addons rely on; check it against the gmod wiki, public source or a real server instead of guessing
- Fix compatibility in the general system; no special cases for individual addons, gamemodes or servers
- The game must stay publishable on the platform: everything in `Code/` passes the api whitelist
- Keep the bridge thin; it only does what game code cannot (udp, steam tickets, workshop and ip address downloads), everything else belongs in the game
- Never bypass steam authentication or ownership checks; use the player's real ticket or connect without one
- Do not copy third party code into the project without a license that allows it; what is usable is listed in `docs/existing-tools.md`
- Keep the layers separate: source protocol, content (gma, vpk, bsp, mdl, vtf), lua runtime, gmod api, and the s&box side that presents them
- Unsupported lua functions, messages and formats must log what is missing, never fail silently
- Everything from a server is untrusted (packets, lua, files): validate sizes and paths, and keep server lua sandboxed from the engine and disk
- Do not commit gmod, valve or addon content to the project

## Networking

- The gmod connection speaks the source engine protocol, not s&box networking; `[Sync]`, `[Rpc.*]` and s&box lobbies play no part in it
- The gmod server is authoritative; the client only predicts what gmod's own client predicts
- Only add s&box netcode when I say to
- s&box game code is whitelisted and has no raw sockets, so gmod traffic goes through the bridge; check `docs/code/code-basics/api-whitelist.md` in the docs before relying on a .NET api
- Test networking changes against a real gmod server

## References

- s&box docs: `../code_together_top/sbox-docs`
- Gmod wiki: https://wiki.facepunch.com/gmod
- Gmod's shipped lua (base gamemodes, derma, libraries): https://github.com/Facepunch/garrysmod
- Source engine formats and protocol: https://developer.valvesoftware.com/wiki and https://github.com/ValveSoftware/source-sdk-2013
- s&box engine source: `C:\Users\purpl\source\repos\sbox-public` (can lag the installed build)
- Engine API docs matching the installed build: `Sandbox.Engine.xml`, beside the CLI
- s&box CLI, run from the project folder: `"C:/Program Files (x86)/Steam/steamapps/common/sbox/bin/managed/sbox-cli.exe" --call <tool> '<json>'`. Its own guide: `sbox-cli --skill sbox-cli`

## Git Rules

- Commit messages are one concise, minimal line
- Only add extra lines after it if really necessary, to give a justification or context the diff cannot show
- No emojis
- No AI crediting or co-author lines

Not necessary, the extra lines only repeat the diff:

```
add dash cooldown

- added a cooldown field to the dash
- dash now checks the cooldown before firing
```

Necessary, the reason would otherwise be lost:

```
run dash movement on the host

client side dashes let laggy players pass through walls,
so the small input delay is intentional
```
