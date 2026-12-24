# Raid HUD 1.3.0

A compass with task and extract markers, plus health, energy, water and ammo panels. F10 shows or hides it; everything else is in F12.

> **SPT 5.0.0** (EFT 1.3.5.1.48982). Back up your profile (`SPT_Runtime\user\profiles`) before installing.

## Good to know

- Some tasks have no marker, because the game gives them no location.

## Install

Close the game, then extract the zip from Releases into your SPT folder (the one with `EscapeFromTarkov.exe`). To remove it, delete the same files.

## Testing and help

I play with a slightly different version. **This exact build has not been tested in a game yet**, so it is marked as a pre-release. Built on the 5.0 beta of 9 December 2026 and not yet played on the full release.

The code was written by Claude, Anthropic's AI model, at my direction. Report bugs under Issues with your `BepInEx\LogOutput.log`, and check it for your Windows username first.

## Build

```
dotnet build -c Release -p:SPTPath="C:\SPT"
```
