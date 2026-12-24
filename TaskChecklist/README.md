# Task Checklist 1.3.1

Pick a map and see which items your active tasks need you to bring there: what you carry, what is in your stash and what is missing.

- **Take** packs items from your stash.
- **Buy** gets missing items from the cheapest trader or flea offer and packs them. It shows the price and asks again before paying.
- Drag the window by its title, resize it at the corner, fold it with the - button, or hide it with F9.

> **SPT 5.0.0** (EFT 1.3.5.1.48982). Back up your profile (`SPT_Runtime\user\profiles`) before installing.

## Good to know

- It only counts items you have to place or plant, not items you hand in to a trader.
- It buys with roubles, dollars or euros only, never by trading items.
- Trader purchase limits are respected. When a trader runs out, it uses the flea market.
- Items that must be found in raid are listed but never bought.

## Install

Close the game, then extract the zip from Releases into your SPT folder (the one with `EscapeFromTarkov.exe`). To remove it, delete the same files.

## Testing and help

I play with this version in my own game, on the full SPT 5.0.0 release.

The code was written by Claude, Anthropic's AI model, at my direction. Report bugs under Issues with your `BepInEx\LogOutput.log`, and check it for your Windows username first.

## Build

```
dotnet build -c Release -p:SPTPath="C:\SPT"
```
