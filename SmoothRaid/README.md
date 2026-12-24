# SmoothRaid 1.0.1

Pauses the game's memory cleanup during raids and runs it while you have a menu open, to avoid stutter.

> Made for **SPT 5.0.0** (EFT 1.3.5.1.48982). Built and played on the 5.0 beta of 9 December 2026. The code of the full release was compared with that beta, which showed nothing that should break these mods, but they have not been played on the full release yet. Back up your profile first (`SPT_Runtime\user\profiles`). Not affiliated with SPT or Battlestate Games.

## Good to know

- Uses more memory during raids. It leaves cleanup on whenever the PC has less than 10 GB free, so it does little on PCs with 16 GB.
- Only tested on a PC with 64 GB.

## Install

Close the game, then extract the zip from Releases into your SPT folder (the one with `EscapeFromTarkov.exe`). To remove it, delete the same files.

## Built with Claude

The code was written by Claude, Anthropic's AI model, at my direction. I play with this version in my own game, on the 5.0 beta. Please report bugs under Issues, with your `BepInEx\LogOutput.log`. Logs can contain your Windows username, so check before posting.

## Build

```
dotnet build -c Release -p:SPTPath="C:\SPT"
```
