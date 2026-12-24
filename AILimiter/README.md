# AI Limiter 1.0.2

Puts bots far from you to sleep, to save FPS. The distance can be set for each map in F12. It is off on Factory, Labs and Labyrinth by default.

> Made for **SPT 5.0.0** (EFT 1.3.5.1.48982). Built and played on the 5.0 beta of 9 December 2026. The code of the full release was compared with that beta, which showed nothing that should break these mods, but they have not been played on the full release yet. Back up your profile first (`SPT_Runtime\user\profiles`). Not affiliated with SPT or Battlestate Games.

## Good to know

- Sleeping bots do not move or fight, so distant fights between bots happen less.
- The idea comes from [AI Limit](https://github.com/dvize/SPT-AILimit) by dvize. No code was taken from it.

## Install

Close the game, then extract the zip from Releases into your SPT folder (the one with `EscapeFromTarkov.exe`). To remove it, delete the same files.

## Built with Claude

The code was written by Claude, Anthropic's AI model, at my direction. I play with this version in my own game, on the 5.0 beta. Please report bugs under Issues, with your `BepInEx\LogOutput.log`. Logs can contain your Windows username, so check before posting.

## Build

```
dotnet build -c Release -p:SPTPath="C:\SPT"
```
