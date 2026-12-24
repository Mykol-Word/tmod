# Existing tools

Checked 2026-12-24 by reading the source. "Usable" means the license allows its code in this project.

| Tool | What it has | License | Use |
| --- | --- | --- | --- |
| [Source.NET](https://github.com/SourceDotNET/Source.NET) | c# source engine; its readme says it connects to real gmod servers. Netchannel, datatables for gmod's classes, a large part of the lua api | Source 1 SDK: free distribution only, for modified valve games | Main reference and a second client to compare against. Do not copy code in |
| [sbox-mounts](https://github.com/Facepunch/sbox-mounts) `SourceEngine/` | facepunch's own gma, vpk, bsp, mdl, phy, vtf, vmt and pcf loaders for s&box, listed as fully working for gmod | none stated | Best fit for the content layer. Ask facepunch for permission first |
| [leysourceengineclient](https://github.com/Leystryku/leysourceengineclient) | small c++ client that joins gmod servers. Handles gmod's lua messages only as stubs | MIT, credit requested; `src/valve` is valve's code | Port the netchannel from here, with credit, leaving out `src/valve` |
| [garrysmod](https://github.com/Facepunch/garrysmod) | gmod's own lua: base gamemodes, derma, libraries (597 files) | none stated | Test corpus. Shipping it needs permission |
| [Lua-CSharp](https://github.com/nuskey8/Lua-CSharp) | fast lua 5.2 in c# | MIT | Does not fit: uses `unsafe`, which platform games cannot, and is not 5.1 (no `setfenv`) |
| [MoonSharp](https://github.com/moonsharp-devs/moonsharp) | lua 5.2 in c# | BSD-3 | Does not fit: relies on `System.Reflection`, and is not 5.1 |
| [gmod-mount](https://github.com/cmg-divined/gmod-mount) | community gmod mount | none stated | Superseded by sbox-mounts |

## Lua: our own

Both c# interpreters would need their core rewritten to pass the whitelist, then again for 5.1 semantics and gmod's syntax. The runtime is written here instead, using Lua-CSharp's MIT code as a guide where useful.
