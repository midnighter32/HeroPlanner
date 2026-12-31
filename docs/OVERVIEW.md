> **Language:** **English** | [Русский](OVERVIEW_RU.md)
> **Links:** [README](../README.md) · [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3867275276)

# HeroPlanner — Automatic Hero Progression & Build Planner

![HeroPlanner Cover](../workshop/preview_v2.jpg)

Tired of constantly reopening the Character screen to remember each companion's build and manually clicking attributes, focus points, and perks? **HeroPlanner** lets you plan any clan hero's full progression inside a native Bannerlord UI — and then automatically allocates points and unlocks your chosen perks as the hero levels up.

![Main HeroPlanner Editor Overview](../workshop/screenshots/01_editor_overview.jpg)

---

## Key Features

- **Native Bannerlord UI Integration** — the editor mirrors Bannerlord's Character Developer screen 1:1, while the normal Character screen displays planned perks, focus pips, attribute deltas (*+N*), and the projected blue skill zone directly inside vanilla widgets with zero floating clutter.
- **Automatic Progression Without Fighting the Game** — as soon as a hero gains levels, unspent points, or reaches a perk threshold, HeroPlanner automatically unlocks your marked perks and spends points up to your targets. Unmarked perks are never picked automatically.
- **Two Independent Spend Modes: Ordered & Smart**
  - *Ordered* — strict custom queue with up/down reordering and step removal.
  - *Smart (Focus)* — automatically boosts the planned skill currently suffering the lowest learning factor.
  - *Smart (Attributes)* — picks the planned attribute giving the highest total learning-rate gain across all planned skills.
- **Exact Skill Ceiling & Max-Level Bonuses** — calculates real skill ceilings using the active campaign's `CharacterDevelopmentModel` (full support for balance mods and **War Sails / NavalDLC**), previews skill bonuses at the planned maximum reachable level, and locks unreachable perks with clear reasons.
- **Personal Build & Branch Template Library** — save full hero builds or individual skill perk branches, duplicate, rename, apply to new companions, and export/import portable JSON files to share with friends.
- **Safe Paid Perk Reset for Conflicts** — if a hero already owns an opposite perk, HeroPlanner never spends gold silently. Your intended perk stays recorded in the plan, and you can optionally reset conflicting branches from anywhere for the standard arena reset cost with a full quote, remaining gold preview, and permanent-bonus loss warning.
- **Progression History Log** — keeps the last 30 automatic actions per hero (timestamp, change, and exact reason).
- **13 Languages Included** — English, Russian, German, French, Spanish, Italian, Polish, Brazilian Portuguese, Turkish, Japanese, Korean, Simplified Chinese, and Traditional Chinese.

![Normal Character Screen with Native Planned Markers](../workshop/screenshots/02_character_screen.jpg)

---

## How to Use

1. Open the Character screen (**C**) and select any hero in your clan.
2. Click **Development Plan** next to the hero nameplate.
3. Set target attributes, focus points, and click desired perks along each skill bar (quick helpers included: *All Top*, *All Bottom*, *Base on Hero*).
4. Adjust spend order and choose *Ordered* or *Smart* independently for attributes and focus in the right-hand queue panel.
5. Click **Save** — the plan stays attached to that hero inside your campaign save.

### Skill Ceiling, Max-Level Bonuses & Unreachable Perk Tooltips

![3-Zone Skill Bar and Unreachable Perk Tooltip](../workshop/screenshots/03_skill_bar_tooltip.jpg)

### Templates Library (Full Builds & Individual Skill Branches)

![Templates Window — Builds Tab](../workshop/screenshots/04_templates_builds.jpg)

![Templates Window — Branches Tab](../workshop/screenshots/05_templates_branches.jpg)

### Attribute & Focus Queues Panel

![Right-Hand Attribute and Focus Queues Panel](../workshop/screenshots/06_queues_panel.jpg)

---

## Compatibility & Load Order

- **Game Version:** Mount & Blade II: Bannerlord **v1.5.7** (supports both base 18-skill campaigns and **War Sails / NavalDLC** 21-skill campaigns).
- **Dependencies:** No external mods required (Harmony 2.4.2 is bundled). If you also use standalone **Harmony**, place **HeroPlanner** after Harmony and after official modules (*Native, SandBoxCore, Sandbox*).
- **Save Compatibility:** Safe to add mid-campaign. Removing the mod leaves all already-acquired stats, focus, and perks intact.
- **Templates Folder:** `Documents\Mount and Blade II Bannerlord\Configs\HeroPlanner` (*Import* and *Export* subfolders for sharing).
- **Bannerlord Coop Support:** Includes a dedicated sync bridge for **Coop v0.1.9** (server-authoritative execution; load HeroPlanner after Coop).
- **Source Code (GitHub):** [https://github.com/midnighter32/HeroPlanner](https://github.com/midnighter32/HeroPlanner)

### Perk Conflicts, Paid Reset Confirmation & Progression History

![Perk Conflicts Resolution Dialog](../workshop/screenshots/07_perk_conflicts.jpg)

![Paid Perk Reset Confirmation Quote](../workshop/screenshots/08_paid_reset_confirm.jpg)

![Progression History Log](../workshop/screenshots/09_history_log.jpg)

---

## FAQ

**Does this block manual leveling?**
No. You can spend points or pick perks manually at any time — the plan never locks vanilla controls and simply continues handling remaining goals.

**What do the three colors on the skill bar mean?**
Yellow is your hero's current skill level; green is the full-speed learning zone before the learning-limit penalty begins; blue shows the additional reachable range up to the projected ceiling under your active plan.

**How do I share builds with friends?**
Click *Export* in the Templates window and share the JSON file from `Configs\HeroPlanner\Export`. Place received files in `Configs\HeroPlanner\Import` and import them from the *Import* tab.

---

> **Language:** **English** | [Русский](OVERVIEW_RU.md) · [Back to README](../README.md)
