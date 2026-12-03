# SayaBar

**English** · [Français](README.fr.md)

A [Dalamud](https://github.com/goatcorp/Dalamud) plugin (API 15) for **Final Fantasy XIV** that gives you a clean,
flat HUD in the style of DelvUI: hotbars, party frames and a boss bar. It never invents game rules: every icon,
cooldown, proc and upgraded action is read live from the game itself, so it works for every job, crafters and
gatherers included, and stays right after patches.

The interface is available in the four languages of the game: **English, French, German and Japanese** (it follows Dalamud's language).

## What it does

### Hotbars
- Mirrors your **native hotbars** (which you can hide) into flat grids you lay out freely: `3:1-12`, `1:1-6, 2:1-6`…
- Shows the **keybind** on each icon (Ctrl in blue, Alt in orange, Shift in green), **cooldowns** with a sweep and a
  number, **charges**, and a pulsing **gold glow** on procs and combo steps (exactly the ones the game highlights).
- **Upgraded actions** follow the game (Glare IV under Sacred Sight, Liturgy of the Bell, Divine Caress…).
- Clicking an icon uses the slot like its native key, with the game's action queue.
- As many bars as you want, each with its own size, spacing, opacity and visibility (always / in combat / out of combat).

### Party frames
- **Three profiles**, picked automatically: party of **4** (large rows), party of **8** (compact rows) and
  **24-player alliance** raids (your party normal, the other 16 small in a corner, because your party heals do not
  reach them).
- Each row: **job icon** tinted by role (blue tank, green healer, red DPS), name, HP that turns orange then red under
  50 %, **shield**, MP, **your heals over time**, and **debuffs** with a purple frame when Esuna can remove them.
- Out-of-range members fade, dead members turn grey. **Left click** targets, **right click** sets the focus target.

### Boss bar
- In combat it follows the **engaged enemy with the most HP** (the boss), even while you target an ally to heal.
- Name, HP and percentage, the boss's **buffs and debuffs** (yours first, framed in gold) and its **cast** with the
  ability name and remaining time (purple when interruptible).

### Player, target and job gauges (no DelvUI needed)
- **Unit frames** for you, your target and your target's target: HP in job colours, mana, shield, cast bars, buffs and debuffs.
- **Job gauges for all 21 jobs** (lilies, cards, Aetherflow, Beast Gauge, cartridges, chakras, Kenki, Heat, Polyglot…) with DoT and buff timers. The game's own gauge and cast bar are hidden while SayaBar draws them.
- **Raid-buff cooldowns** of your party (Divination, Technical Finish, Battle Litany…), the **limit break** bar and the **pull countdown**.
- Same layout and colours as DelvUI by default; every element can be turned off, moved and scaled.

### Comfort
- Every element **slides under game windows** (Journal, Character, Duty Finder…), and clicks go to the window.
- **Placement preview**: fake party, boss and target to place everything at once; it turns itself off when the menu closes.
- **Per-job configs**: one click copies your general config for the job you play; the whole menu then edits that job's config, and SayaBar switches to it by itself when you change job. A job without its own config uses the general one.
- Uses DelvUI's **Expressway** font when DelvUI is installed (a private copy is kept in your config folder, never distributed); otherwise the game's own font.

## Requirements

| What | Required? | Why |
|---|---|---|
| [XIVLauncher](https://goatcorp.github.io/) with [Dalamud](https://github.com/goatcorp/Dalamud) (API 15) | **Required** | SayaBar is a Dalamud plugin. |
| [DelvUI](https://github.com/DelvUI/DelvUI) | Optional | Only to get the Expressway font. Without it, the game's font is used. SayaBar replaces DelvUI's HUD, so you can disable DelvUI after the first launch. |

## Install

1. In game, open `/xlsettings` → **Experimental** → **Custom Plugin Repositories** and add:
   ```
   https://raw.githubusercontent.com/alphaziod/ffxiv-sayabar-hud/main/repo.json
   ```
2. Save, then install **SayaBar** from `/xlplugins`.
3. Type `/sayabar` to open the settings. Hide your native hotbars with `/hotbar display 1 off` (and 2, 3…): their
   keybinds keep working.

## Settings (`/sayabar`)

| Section | What you set |
| --- | --- |
| Top of the window | Lock / unlock (drag everything with the mouse), **Placement preview**, **Editing config** (General or a job: + Copy for the current job, Delete) |
| A bar | Name, size, spacing, opacity, visibility, keybind size and corner, layout rows and presets |
| Party | Profile (4 / 8 / raid 24): width, row height, position; alliance size and position; range, sort by role, heals over time, debuffs |
| Boss | Scale, width, bar height, cast, buffs / debuffs, HP numbers, position |

## Build

Maintainers: read [AGENTS.md](AGENTS.md) first (architecture, rules, release).

```
dotnet build SayaBar.csproj -c Release -p:DalamudPath=/path/to/Dalamud
```
The output folder contains `SayaBar.dll`, `SayaBar.json` and the `Jobs/` icons. To load it as a dev plugin, add the
DLL path in `/xlsettings` → **Experimental** → **Dev Plugin Locations**.

## Credits

- Job icons: [xivapi/classjob-icons](https://github.com/xivapi/classjob-icons) (MIT, see `Jobs/LICENSE-xivapi-classjob-icons.txt`).
  The artwork itself belongs to SQUARE ENIX.
- Style inspired by [DelvUI](https://github.com/DelvUI/DelvUI).
- FINAL FANTASY XIV © SQUARE ENIX. SayaBar is a fan project, not affiliated with SQUARE ENIX.
