# Task Checklist 1.4.0

> ⚠️ **Using 1.3.1? Update before you press Buy again.** In 1.3.1, buying from the flea market took the whole stack of money instead of the price. Buying from traders was not affected. SPT keeps profile backups in `SPT_Runtime\user\profiles\backups` if it happened to you.

Pick a map and see which items your active tasks need you to bring there: what you carry, what is in your stash and what is missing.

- **Take** packs items from your stash.
- **Buy** gets missing items from the cheapest trader or flea offer and packs them. It shows the price and asks again before paying.
- Drag the window by its title, resize it at the corner, fold it with the - button, or hide it with F9.

### New in 1.4.0

- Lists the signal flares your tasks need, yellow or red, and can buy them. Flares go into your pockets or rig, because you can't use them from a backpack.
- Task items you carry and task items left in the stash are now told apart, and **Take** can pack them.

> **SPT 5.0.0** (EFT 1.3.5.1.48982). Back up your profile (`SPT_Runtime\user\profiles`) before installing.

## Good to know

- It only counts items you have to place, plant or launch, not items you hand in to a trader.
- It buys with roubles, dollars or euros only, never by trading items.
- Trader purchase limits are respected. When a trader runs out, it uses the flea market.
- Items that must be found in raid are listed but never bought.
- After a purchase it compares your money with the price. If too much was taken, it switches its buttons off and says so.
- If the price changes after your first click, it asks again. If the payment doesn't add up to the price exactly, nothing is sent.
- "Allow buying" in F12 turns buying off completely. It also switches off by itself if a purchase ever takes too much.

## Install

Close the game, then extract the zip from Releases into your SPT folder (the one with `EscapeFromTarkov.exe`). To remove it, delete the same files.

## Testing and help

I play with my own build, which has a few more features and the same buying code. In it, nine purchases from the flea market and traders (roubles, dollars and euros) were checked against my save on SPT 5.0.0: only the price was taken every time, also from a stack larger than the price. Buying a signal flare and packing it was tried too. **Packing a task item from the stash has not been tried yet.** **This exact build has not been run in a game yet**, so it is marked as a pre-release.

The code was written by Claude, Anthropic's AI model, at my direction. Report bugs under Issues with your `BepInEx\LogOutput.log`, and check it for your Windows username first.

## Build

```
dotnet build -c Release -p:SPTPath="C:\SPT"
```
