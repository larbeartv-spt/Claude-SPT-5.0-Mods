# Raid HUD 1.5.0

A compass with task and extract markers, plus health, energy, water and ammo panels. F10 shows or hides it; everything else is in F12.

> **SPT 5.0.0** (EFT 1.3.5.1.48982). Back up your profile (`SPT_Runtime\user\profiles`) before installing.

## Good to know

- Some tasks have no marker, because the game gives them no location.
- Places that need an item you don't carry stay hidden until you bring it.
- Shows up to 6 tasks at once, nearest first. Story tasks always show.
- It can also mark the bodies of players and bots you killed.

### New in 1.5.0

- Markers for the spots where a task wants a signal flare, for cameras you have to shoot, and for switches you have to use.
- It says so when you don't carry the flare a task needs.
- A small arrow shows if a marker close to you is on a higher or lower floor. The distance is in F12.
- Story steps such as finding documents and tapes now have markers.

### New in 1.4.4

- Tasks that belong to another map no longer put a marker on this one.
- Task items kept at home are now counted in the menu, so they are recognized in raids.

### New since 1.3.0

- Every spot of a task has its own marker, and +1 or +2 shows how many are grouped.
- Markers sit in the middle of the area where you can plant. Some were up to 5 m off.
- Task items you already have at home are no longer marked.
- Tidier compass and body markers.

## Install

Close the game, then extract the zip from Releases into your SPT folder (the one with `EscapeFromTarkov.exe`). To remove it, delete the same files.

## Testing and help

I play with my own build, which has a few more features. The compass and task code is the same, and I tested it in raids on SPT 5.0.0, with flare spots and cameras on Customs, and the arrows on Customs and Ground Zero. **The markers for switches have not been tried yet.** **This exact build has not been run in a game yet**, so it is marked as a pre-release.

The code was written by Claude, Anthropic's AI model, at my direction. Report bugs under Issues with your `BepInEx\LogOutput.log`, and check it for your Windows username first.

## Build

```
dotnet build -c Release -p:SPTPath="C:\SPT"
```
