# Zone Skip 1.0.0

Picks PvE Zone for you on the character screen when the game starts, by pressing the same button you would. You can set it to PvP in F12.

> **SPT 5.0.0** (EFT 1.3.5.1.48982). Back up your profile (`SPT_Runtime\user\profiles`) before installing.

## Good to know

- Hold Shift while the screen appears to choose yourself.
- It works once per game start. Opening the screen from the menu later is left alone.
- If it can't pick within 20 seconds, it gives up and you choose.

## Install

Close the game, then extract the zip from Releases into your SPT folder (the one with `EscapeFromTarkov.exe`). To remove it, delete the same files.

## Testing and help

I play with this version in my own game, on the full SPT 5.0.0 release.

The code was written by Claude, Anthropic's AI model, at my direction. Report bugs under Issues with your `BepInEx\LogOutput.log`, and check it for your Windows username first.

## Build

```
dotnet build -c Release -p:SPTPath="C:\SPT"
```
