# MorePeak

Skip the daily map timer. Play any island you want, filter by biome, or let the mod pick one at random.

**Compatible with PEAK 2.0.a** · Version **2.1.0**

[Thunderstore](https://thunderstore.io/c/peak/p/smckeen/MorePeak/) · [GitHub](https://github.com/SeanMcKeen/MorePeak)

![Island row on the boarding pass](docs/screenshots/boarding-pass.webp)

---

## Screenshots

| Island picker — by biome | Island picker — daily |
| --- | --- |
| ![Pick a biome per stage and a variant filter](docs/screenshots/picker-biomes.webp) | ![Yesterday's or tomorrow's daily island, biomes hidden until you click the eye](docs/screenshots/picker-daily.webp) |

| In-game HUD | Settings |
| --- | --- |
| ![Island number, biomes and variants during a round](docs/screenshots/hud.png) | ![MorePeak HUD option in Esc › Settings › General](docs/screenshots/settings.webp) |

---

## Features

- **Island row on the boarding pass** — pick the island right where you pick the difficulty. The arrows cycle the modes, the pencil opens the island picker.
- **Daily** — keep the vanilla daily island, or go up to 7 days back or ahead (replay yesterday's island, try tomorrow's). Its biomes are hidden by default (eye button) so you don't spoil it.
- **Random** — a new island every ascent
- **By biome** — choose a biome per stage (Tropics/Roots, Alpine/Mesa, Volcano/Swamp, or any) and get a random island among the matching ones. Hell variants (the hardest) are excluded by default; pick *Hell* or *All* to change that.
- **No repeats** — in Random and By biome, an island you already played won't come up again until you've played them all
- **Fixed island** — e.g. `Level_42`
- **Custom pool** — comma-separated list, random pick from that set (config file)
- **No badge penalty** — choosing the island never turns the run into a "custom run"
- **Optional HUD** — island number, coloured biomes and variants (Hell flagged), plus the config for speedrunners, set in *Esc › Settings › General*
- **English and French** — follows the game language (English for every language other than French)
- **Host only** — only the host needs the mod; other players load the island the host picked

---

## Installation (manual)

1. Install **BepInExPack PEAK** (required dependency).
2. Extract / copy BepInEx into your PEAK install folder  
   (`Steam -> PEAK -> Manage -> Browse Local Files`).
3. Launch PEAK once so `BepInEx/plugins` is created.
4. Place `MorePeak.dll` into `BepInEx/plugins` (or `BepInEx/plugins/MorePeak`).
5. Launch PEAK again.

Thunderstore / r2modman users can install normally through the mod manager.

---

## Configuration

Everything is available in game (boarding pass, *Custom run › Expedition*, *Esc › Settings › General*). The file is

`BepInEx/config/com.smckeen.morepeak.cfg`

| Setting | Options |
| --- | --- |
| `SelectedLevel` | `Random`, `Daily` (`Daily-1`, `Daily+2`…), `Biomes:ST?V` (`+H` Hell only, `+*` all variants), a level name, or a comma-separated list |
| `NoRepeat` | Random / By biome: no island twice until all were played (on by default) |
| `ShowCurrentLevel` | Show the island and its biomes during a round |
| `ShowSelectedLevelConfig` | Show your current config value during a round |
| `ShowDailyBiomes` | Reveal today's biomes on the boarding pass (spoiler) |
| `VerboseLogging` | Extra diagnostic logs and UI dumps (off by default) |

`Biomes:` codes use one letter per stage: `S` Shore (always), `T`/`R` Tropics/Roots, `A`/`M` Alpine/Mesa, `V`/`S` Volcano/Swamp, `?` any.
Example: `Biomes:SR?V` = Roots then any, ending on the volcano, Hell variants excluded. `Biomes:S??V+H` = any island ending on the volcano, Hell variants only.

Available level names are printed to the BepInEx log the first time you start a game.

If a game update changes the boarding pass and the island row can't be added, the old settings cog comes back in the top-right corner of the airport.

---

## Compatibility

- **Peak-A-Map** and **PeakLevelSelect** also pick the island: don't use them together with MorePeak. If one of them is installed, the boarding pass shows a warning.
- **PeakGeneralImprovements**: its airport skip loads the island chosen in MorePeak.
- Other mods asking the game for a level (map lists, previews) get the real level: MorePeak only replaces the island the airport kiosk is about to load.

---

## Speedrunners

For a seedless-valid run, set *Esc › Settings › General › MorePeak HUD* to **Island + biomes + config**.

---

## Changelog

Older versions are listed on the [Thunderstore versions page](https://thunderstore.io/c/peak/p/smckeen/MorePeak/versions/).

### 2.1.0
- Island row on the boarding pass (modes, island picker, spoiler-free daily)
- New **By biome** mode (`Biomes:ST?V`) with a variant filter (normal / Hell / all)
- **No repeats** option for Random and By biome (fixes the same island coming back a few rounds later)
- Daily mode can pick a past or upcoming daily island (±7 days)
- Island setting mirrored in *Custom run › Expedition*
- HUD setting in *Esc › Settings › General*; HUD shows the island number, coloured biomes and variants
- English / French texts
- Settings cog only kept as a fallback
- Removed a dead RNG re-seed patch

### 1.9.3
- Updated for PEAK **2.0.a**
- Updated `BeginIslandLoadRPC` patch for the new run-settings parameter
