# PMC Gear 1.0.0

A server mod that gives enemy PMCs better loadouts: ammo about as good as yours, and fewer pistols, SMGs and shotguns.

> **SPT 5.0.0** (EFT 1.3.5.1.48982). Back up your profile (`SPT_Runtime\user\profiles`) before installing.

## Good to know

- Settings are in `SPT_Runtime\user\mods\PmcGear\config.json`. Restart the server after changing them.
- PMCs at levels 1 to 20 get slightly weaker ammo.
- It never changes your profile or SPT's own files.
- Don't use it with another mod that changes bot gear. That has not been tested.

## Install

Close the game, then extract the zip from Releases into your SPT folder (the one with `EscapeFromTarkov.exe`). To remove it, delete the same files.

## Testing and help

I play with this version in my own game, on the full SPT 5.0.0 release.

The code was written by Claude, Anthropic's AI model, at my direction. Report bugs under Issues with your `BepInEx\LogOutput.log`, and check it for your Windows username first.

## Build

```
dotnet build -c Release -p:SptRuntime="C:\SPT\SPT_Runtime"
```
