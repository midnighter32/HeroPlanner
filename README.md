# HeroPlanner

Automatic hero progression and build planner for **Mount & Blade II: Bannerlord** (v1.5.7, War Sails / `NavalDLC`, and optional **Bannerlord Coop v0.1.9** bridge).

![HeroPlanner Cover](workshop/preview_v2.jpg)

**Steam Workshop:** https://steamcommunity.com/sharedfiles/filedetails/?id=3867275276

**Full Mod Description & Screenshots / Подробное описание со скриншотами:** [English](docs/OVERVIEW.md) | [Русский](docs/OVERVIEW_RU.md)

---

## Features / Основные возможности

- **Native Bannerlord UI Integration** — mirrors Bannerlord's Character Developer screen 1:1 and renders planned perks, focus pips, attribute deltas (`+N`), and the 3-zone skill bar (current / full learning limit / planned ceiling) directly inside vanilla widgets.
- **Automatic Progression** — automatically unlocks marked perks and spends attribute & focus points as heroes level up or reach skill thresholds, while keeping manual leveling unlocked at all times.
- **Ordered & Smart Spend Modes** — independent queues for attributes and focus points with custom ordering (`Ordered`) or learning-rate optimization (`Smart`).
- **Exact Skill Ceilings & Max-Level Bonuses** — calculates ceilings using the active campaign's `CharacterDevelopmentModel` (compatible with balance mods and War Sails 21-skill campaigns) and previews skill bonuses at the projected ceiling.
- **Personal Template Library & JSON Sharing** — save, duplicate, rename, apply, export, and import full hero builds or individual skill perk branches (`Documents\Mount and Blade II Bannerlord\Configs\HeroPlanner`).
- **Safe Paid Perk Reset** — detects perk conflicts without spending gold silently; supports confirmed branch resets with full cost quote, remaining gold preview, and permanent-bonus loss warning.
- **Progression History & 13 Languages** — tracks the last 30 automatic actions per hero and includes full localizations for EN, RU, DE, FR, ES, IT, PL, PT-BR, TR, JP, KO, CNs, and CNt.

---

## Project Structure

- `src/HeroPlanner.Core` — pure domain models, plan calculator, progression engine, template library, and JSON serialization (`netstandard2.0`, zero game runtime dependencies).
- `src/HeroPlanner` — Bannerlord campaign behavior, save persistence, model adapters, and paid perk reset integration (`net472`).
- `src/HeroPlanner.UI` — GauntletUI ViewModels, native widget painter, overlays, and Character Developer patches (`net472`).
- `src/HeroPlanner.Coop` — optional server-authoritative sync bridge for Bannerlord Coop v0.1.9 (`net472`).
- `module/` — `SubModule.xml`, GauntletUI prefabs/brushes, and 13-language localization XMLs.
- `tests/HeroPlanner.Tests` — xUnit test suite covering progression planning, reachability, serialization, templates, and authoritative execution.

---

## Building & Testing

### Prerequisites
- .NET SDK (with .NET Framework 4.7.2 reference assemblies via NuGet)
- Mount & Blade II: Bannerlord installed (set `BANNERLORD_DIR` environment variable if installed outside the default Steam path)
- Optional: Bannerlord Coop v0.1.9 installed in `$(BANNERLORD_DIR)\Modules\Coop` to compile `HeroPlanner.Coop`

### Run Unit Tests
```powershell
dotnet test tests\HeroPlanner.Tests\HeroPlanner.Tests.csproj -c Release
```

### Build & Stage Module
```powershell
dotnet msbuild HeroPlanner.proj -t:Stage -p:Configuration=Release
```

The staged module is written to `artifacts\Modules\HeroPlanner\`.
