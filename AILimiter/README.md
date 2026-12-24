# AI Limiter 1.0.2

Puts bots far from you to sleep, to save FPS. The distance can be set for each map in F12. It is off on Factory, Labs and Labyrinth by default.

> **SPT 5.0.0** (EFT 1.3.5.1.48982). Back up your profile (`SPT_Runtime\user\profiles`) before installing.

## Good to know

- Sleeping bots do not move or fight, so distant fights between bots happen less.
- The idea comes from [AI Limit](https://github.com/dvize/SPT-AILimit) by dvize. No code was taken from it.

## Install

Close the game, then extract the zip from Releases into your SPT folder (the one with `EscapeFromTarkov.exe`). To remove it, delete the same files.

## Testing and help

I play with this version in my own game. Built on the 5.0 beta of 9 December 2026 and not yet played on the full release.

The code was written by Claude, Anthropic's AI model, at my direction. Report bugs under Issues with your `BepInEx\LogOutput.log`, and check it for your Windows username first.

## Build

```
dotnet build -c Release -p:SPTPath="C:\SPT"
```
