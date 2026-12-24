# Raid HUD 1.3.0

A compass with task and extract markers, plus health, energy, water and ammo panels. F10 shows or hides it; everything else is in F12.

> Made for **SPT 5.0.0** (EFT 1.3.5.1.48982). Built and played on the 5.0 beta of 9 December 2026. The code of the full release was compared with that beta, which showed nothing that should break these mods, but they have not been played on the full release yet. Back up your profile first (`SPT_Runtime\user\profiles`). Not affiliated with SPT or Battlestate Games.

## Good to know

- Some tasks have no marker, because the game gives them no location.

## Install

Close the game, then extract the zip from Releases into your SPT folder (the one with `EscapeFromTarkov.exe`). To remove it, delete the same files.

## Built with Claude

The code was written by Claude, Anthropic's AI model, at my direction. I play with a slightly different version. **This exact build has not been tested in a game yet**, so it is marked as a pre-release. Please report bugs under Issues, with your `BepInEx\LogOutput.log`. Logs can contain your Windows username, so check before posting.

## Build

```
dotnet build -c Release -p:SPTPath="C:\SPT"
```
