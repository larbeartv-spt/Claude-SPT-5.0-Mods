# SPT 5.0 Mods

Every mod I know of that works on **SPT 5.0.0**, in one list: made with Claude, ported with Claude, or updated by others.

## All mods

| Mod | What it does | Where it's from | Get it |
|:---|:---|:---|:---:|
| **[AI Limiter](AILimiter)** | Puts far away bots to sleep to save FPS | 🤖 Made with Claude | [**Download**](https://github.com/larbeartv-spt/Claude-SPT-5.0-Mods/releases/tag/AILimiter-1.0.2) |
| **[Raid HUD](RaidHUD)** 🧪 | Compass with tasks and extracts, health and ammo | 🤖 Made with Claude | [**Download**](https://github.com/larbeartv-spt/Claude-SPT-5.0-Mods/releases/tag/RaidHUD-1.3.0) |
| **[SmoothRaid](SmoothRaid)** | Pauses memory cleanup in raids to avoid stutter | 🤖 Made with Claude | [**Download**](https://github.com/larbeartv-spt/Claude-SPT-5.0-Mods/releases/tag/SmoothRaid-1.0.1) |
| **[BossNotifier](https://github.com/larbeartv-spt/BossNotifier)** | Lists and marks the bosses in a raid | 🍴 Fork of [Mattexe's mod](https://github.com/Mattexe21/BossNotifier) | [**Download**](https://github.com/larbeartv-spt/BossNotifier/releases/tag/1.2.1-spt5.3) |
| **[Show Me The Money](https://github.com/larbeartv-spt/spt-show-me-the-money)** | Trader and flea prices in item tooltips | 🍴 Fork of [SwiftXP's mod](https://github.com/swiftxp-hub/spt-show-me-the-money) | [**Download**](https://github.com/larbeartv-spt/spt-show-me-the-money/releases/tag/2.0.0-spt5.2) |
| **[Stash Management Helper](https://github.com/larbeartv-spt/StashManagementHelper)** 🧪 | Better stash sorting | 🍴 Fork of [Markosz's mod](https://github.com/Markosz22/StashManagementHelper) | [**Download**](https://github.com/larbeartv-spt/StashManagementHelper/releases/tag/0.3.0-spt5.2) |
| **BigBrain** | Needed by SAIN | 🔗 Updated by its author, DrakiaXYZ | [Their page](https://sp-mod.com/mod/902/bigbrain) |
| **Brighter Interiors** | Less dark building interiors | 🔗 Updated by its author, 7Bpencil | [Their page](https://github.com/7Bpencil/SPT.BrighterInteriors/releases/tag/1.1.2) |
| **Use Items Anywhere** | Use items without moving them to your rig or pockets | 🔗 Updated by its author, CJ-SPT | [Their page](https://github.com/CJ-SPT/UseItemsAnywhere/releases/tag/V3.0.0) |
| **Amands Sense** | Highlights loot near you | 🔗 [Amands2Mello's mod](https://github.com/Amands2Mello/AmandsSense), ported by Hazeofdream | [Their page](https://github.com/Hazeofdream/SPT-AmandsSense/releases/tag/3.2.0) |
| **GamePanelHUD** | Combat and raid info on screen | 🔗 [kmyuhkyuk's mod](https://github.com/kmyuhkyuk/GamePanelHUD), ported by Hazeofdream | [Their page](https://github.com/Hazeofdream/GamePanelHUD/releases/tag/5.0.0) |
| **SAIN** | Smarter bots | 🔗 Solarint's mod, ported by NeoMindStd | [Code only](https://github.com/NeoMindStd/SAIN/tree/port/spt5-48982) |
| **Waypoints** | Better bot paths, needed by SAIN | 🔗 DrakiaXYZ's mod, ported by NeoMindStd | [Code only](https://github.com/NeoMindStd/SPT-Waypoints/tree/port/spt5-48982) |
| **Hidden Caches** | Smoke, light and sound on buried stashes | ⏳ [RaiRaiTheRaichu's mod](https://github.com/RaiRaiTheRaichu/HiddenCaches) | Not on 5.0 yet |
| **Server Value Modifier** | Change the server's settings | ⏳ [GhostFenixx's mod](https://github.com/GhostFenixx/svm-csharp) | Not on 5.0 yet |

🤖 Made with Claude · 🍴 Forked, then ported to 5.0 with Claude · 🔗 By others, so get help on their page · ⏳ No confirmed 5.0 version as of 24 December 2026 · 🧪 Pre-release, this exact build has not been tested in a game yet

I have not tried the Amands Sense or GamePanelHUD ports myself. "Code only" means you have to build it yourself. The SAIN port was made alongside NeoMindStd's [own BigBrain port](https://github.com/NeoMindStd/SPT-BigBrain/tree/port/spt5-48982), and I have not tried it with the official BigBrain.

Know of a 5.0 version that's missing? [Open an issue](https://github.com/larbeartv-spt/Claude-SPT-5.0-Mods/issues) and I'll add it.

## How to install

1. Close the game and back up your profile (`SPT_Runtime\user\profiles`).
2. Click **Download** and get the zip under **Assets**.
3. Extract it into your SPT folder, the one with `EscapeFromTarkov.exe`.

## About

- **Testing:** I play with these mods on the 5.0 beta of 9 December 2026. The full release's code was compared with it and showed nothing that should break them, but they have not been played on the full release yet.
- **Built with Claude:** the code for my mods and ports was written by Claude, Anthropic's AI model, at my direction. This is a personal project, not made or endorsed by Anthropic, SPT or Battlestate Games.
- **Bugs:** open an issue with your `BepInEx\LogOutput.log`. Check it for your Windows username first.
- **Authors:** if you want something changed or removed, open an issue.
- **License:** my mods are [MIT](LICENSE). Each fork keeps its original license.
