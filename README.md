<img src="docs/store/logo.png" width="96" alt="">

# Terry's Mod

Play on real Garry's Mod servers from s&box. This is a beta, so expect bugs.

## How to play

You need Windows, s&box and Steam. Most servers also need you to own Garry's Mod. You don't have to install it.

1. Open **Terry's Mod** in s&box.
2. Press **Download**, or [download the bridge here](https://github.com/Mykol-Word/tmod/releases/latest/download/terrys-mod-bridge.exe).
3. Open `terrys-mod-bridge.exe`. If Windows says it protected your PC, press **More info**, then **Run anyway**. It says that because the file is not signed.
4. In the game, press **Connect**. In the bridge, press **Allow**.
5. Press **Find Multiplayer Game** and pick a server.

You only do this once. Next time, open the bridge, then play. Tick **Start with Windows** in the bridge to skip that too.

## What is the bridge?

s&box can't connect to Garry's Mod servers on its own. The bridge forwards the traffic between them and signs you in through Steam as playing Garry's Mod, since servers only accept Garry's Mod players.

It only accepts connections from your own computer, and only from games you allowed.

## Something is wrong

| Problem | Fix |
| --- | --- |
| The menu is gray | Open the bridge. |
| "Another program is using ports 8080 and 8443" | Close that program, then open the bridge again. |
| A server says Steam rejected you | You need to own Garry's Mod for that server. |
| The first join takes long | The game is downloading the server's addons. The next join is faster. |
| The game takes up too much space | Open **Addons** in the menu and delete what you don't need. |
| F1 to F4 do nothing | Hold Alt and press 1 to 4. |

Still stuck? Ask on [Discord](https://discord.gg/QTuUY58f42) or [make an issue](https://github.com/Mykol-Word/tmod/issues), and attach `%localappdata%\terrys-mod-bridge\log.txt`.

## Feedback

For feedback, issues or suggestions, [make an issue](https://github.com/Mykol-Word/tmod/issues) or join the [Discord](https://discord.gg/QTuUY58f42).

## For developers

How it works is in [docs/architecture.md](docs/architecture.md), and what is left to do in [docs/roadmap.md](docs/roadmap.md).

To build the bridge as one file, with the .NET 10 SDK or newer:

```
dotnet publish Bridge/Bridge.csproj -c Release -o release
```

## License

[MIT](LICENSE). Parts made by others keep their own licenses, which are listed in [docs/existing-tools.md](docs/existing-tools.md).

Terry's Mod is a fan project. It is not made or endorsed by Facepunch or Valve.
