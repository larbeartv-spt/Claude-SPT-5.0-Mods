# SmoothRaid 1.0.1

Pauses the game's memory cleanup during raids and runs it while you have a menu open, to avoid stutter.

> **SPT 5.0.0** (EFT 1.3.5.1.48982). Back up your profile (`SPT_Runtime\user\profiles`) before installing.

## Good to know

- Uses more memory during raids. It leaves cleanup on whenever the PC has less than 10 GB free, so it does little on PCs with 16 GB.
- Only tested on a PC with 64 GB.

## Install

Close the game, then extract the zip from Releases into your SPT folder (the one with `EscapeFromTarkov.exe`). To remove it, delete the same files.

## Testing and help

I play with this version in my own game. Built on the 5.0 beta of 9 December 2026 and not yet played on the full release.

The code was written by Claude, Anthropic's AI model, at my direction. Report bugs under Issues with your `BepInEx\LogOutput.log`, and check it for your Windows username first.

## Build

```
dotnet build -c Release -p:SPTPath="C:\SPT"
```
