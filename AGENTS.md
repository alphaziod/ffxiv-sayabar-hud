# AGENTS.md — maintaining SayaBar

**English** · [Français](AGENTS.fr.md)

Guide for anyone (human or coding agent) changing this repository. Read it before touching the code.

## What SayaBar is

A Dalamud plugin (FFXIV, Dalamud API 15, .NET 10, C# + ImGui) that draws a flat, DelvUI-style HUD:

- **Hotbars** mirrored live from the game's native hotbars (keybinds, cooldowns, charges, proc glow, upgraded actions).
- **Unit frames** for the player, target and target of target (HP, mana, shield, cast bar, buffs/debuffs).
- **Job gauges** for all 21 jobs.
- **Party frames** for 4, 8 and 24 players (+ alliance), and a **boss bar** (HP, casts, your DoTs).
- **Extras**, opt-in: party raid-buff cooldowns, limit break, pull countdown.

It replaces DelvUI for the user: one plugin to share with friends. Interface in French, English, German and Japanese.

Golden rule: **never invent game rules.** Every icon, cooldown, charge, status and timer is read from the game (or from
its Excel sheets through Lumina). If a value cannot be read, show nothing rather than a guess.

## Repository map

| File | Role |
|---|---|
| `Plugin.cs` | Entry point (`Plugin : IDalamudPlugin`), `Config` (version 3, migrations in `LoadConfig`), hotbars, shared helpers (`CoveredByGameWindow`, `ShouldHide`), `/sayabar` command, `ConfigWindow` (the menu). |
| `Units.cs` | `UnitFrames` + `UnitsConfig`: player / target / target-of-target frames, cast bars, buffs, the "Combat" menu page (tabs: whole block, player, target, ToT, gauge). |
| `Gauges.cs`, `Gauges/*.cs` | `JobGauges`: one file per job, shared drawing in `DpsCommon.cs` / `HealTankCommon.cs`. |
| `Party.cs` | Party and alliance frames. |
| `Boss.cs` | Boss bar. |
| `Extras.cs` | Raid-buff cooldowns (read-only hook on `ActionEffectHandler.Receive`), limit break, pull countdown. |
| `Style.cs` | All DelvUI-style drawing: colours (job colours from DelvUI), bars, gradients, text, status icons, and menu layout helpers (`Section`, `BeginForm`, `Row`, `CheckRow`, `PercentRow`, `PosControl`). |
| `Placement.cs` | Moving / scaling groups of HUD elements from the menu. |
| `Loc.cs` | Translations (see below). |
| `Diag.cs` | Read-only diagnostic logger (game error toasts + modifier state) written to the Dalamud log. Light mode by default. |
| `Jobs/` | Job icons shipped with the plugin (copied next to the DLL). |
| `SayaBar.json` / `repo.json` | Plugin manifest and custom Dalamud repository entry. |
| `scripts/check_privacy.py` | Privacy gate (CI and before every push). |

## Build and test

```sh
# Local build. DalamudPath defaults to the local XIVLauncher dev hooks (see SayaBar.csproj).
dotnet build SayaBar.csproj -c Release

# Build somewhere else while work is in progress:
dotnet build SayaBar.csproj -c Release -o <some/tmp/dir>

python3 scripts/check_privacy.py
```

- `bin/Release/net10.0-windows/` is loaded as a **dev plugin with hot reload**: building there reloads the plugin in a
  running game. Build to another folder (`-o`) until a change is finished, and never deploy while the player is inside
  a duty/instance. A town or the open world is fine.
- After a hot reload the menu reopens by itself if it was open (marker file `menu-ouvert` in the plugin config folder).
- There are no automated tests: CI checks the build, privacy, and that `SayaBar.json` and `repo.json` agree. Behaviour
  must be checked in game, ideally side by side with a DelvUI screenshot when the change is visual.

## Release

1. Bump `AssemblyVersion` (`x.y.z.0`) in **both** `SayaBar.json` and `repo.json`, plus `<Version>` in `SayaBar.csproj`.
2. Commit, push `main`, then push the tag `vX.Y.Z`. `.github/workflows/release.yml` checks that the versions match
   the tag, builds and attaches `SayaBar.zip` (DLL + manifest + `Jobs/`).
3. `repo.json` points to `releases/latest/download/SayaBar.zip`: a release is what users actually receive.
4. Release notes and READMEs stay neutral and factual.

## Hard rules

- **Privacy.** The repository is public. `scripts/check_privacy.py` must pass before every push. It rejects home
  paths, e-mail addresses and every word listed in the local, untracked `.prive` file (character name, world…).
  Never commit those, not even in comments or examples.
- **Stage files explicitly** (`git add <file>`), never `git add -A` / `commit -a`: local-only changes may exist in the
  working tree on purpose and must not be published.
- **Font licence.** Expressway is **not** distributable (Typodermic licence). `LoadDelvUIFont` makes a private local
  copy from an installed DelvUI into the plugin config folder; otherwise the game font (Axis) is used. Never add the
  font file to the repository or the release zip.
- **Config.** `Config.Version` is 3. Any change of meaning gets a migration in `LoadConfig` and a version bump; old
  settings are migrated, never silently dropped. Example: the per-frame `HideWorldBuffs` was folded into
  `UnitsConfig.HideWorldBuffs`.
- **Never put default values inside config lists.** Dalamud loads configs with Newtonsoft, which *appends* to lists that
  were already initialised, so defaults would be duplicated on every load. Lists start empty and are filled after
  loading (see `Bars` / `BarConfig.Default()`).
- **Everything is set in the menu** (`/sayabar`). Do not add mouse dragging, wheel or right-click editing on the HUD.
  Positions are shown and edited as real screen X/Y fields; sizes are percentages.
- **Block size is a zoom, not an edit.** `UnitsConfig.BlockScale` zooms the whole block (frames, gauge, casts) around a
  fixed pivot through `UnitFrames.ToScreen` / `ToBase`. It must never rewrite the per-element settings, and 100 % must
  give back exactly the original layout.
- **The player cast bar is its own element** (`CastX` / `CastY` / `CastScale`). It stays where the user puts it; do not
  tie it to HP-bar position changes.
- **Hide behind game windows.** Every HUD element is skipped when a game window covers it (`CoveredByGameWindow`) and
  when the game hides its UI (`ShouldHide`: zoning, cutscenes, logged out).
- **Read-only toward the game**, with the exceptions a native UI also offers: left click targets, right click opens the
  game's own context menu or sets focus, right click on one of *your* buffs removes it (`StatusManager.ExecuteStatusOff`,
  same as the native right click). Hooks only read (`Extras` reads who cast an action). Native UI elements hidden by
  SayaBar (cast bar `_CastBar`, job gauges) must be shown again when the option is turned off or the plugin unloads.
- **Status and action ids are checked against the game sheets** (Status / Action through Lumina), not copied from
  memory or another plugin.

## Translations

`Loc.T("texte français")`: the **French text is the key**; English, Japanese and German sit next to it. Each module adds
its own table with `internal static partial class Loc { private static readonly Dictionary<string, (string en, string ja, string de)> XxxTexts = … }`,
picked up by reflection. Any new visible string needs all four languages. Japanese text uses the Dalamud font
(Expressway has no kana). Code comments and identifiers are in French; keep that style.

## Style

DelvUI look: right angles, thin black border, flat bars with a light vertical gradient, bold Expressway text
(18 px for bars, 24 px `frameFont` for frames and gauges, both loaded in `Plugin`). No rounded panels, boxes or invented styles. When in doubt, match DelvUI's
default layout and sizes.
