# BarCrawl — CLAUDE.md

> This file is read automatically by Claude Code at the start of every session.
> Update it as the project evolves. Full game design reference: `docs/GDD.md`

---

## Project Overview

**BarCrawl** (working title: Drunken Journey Home) is a physics-based multiplayer party game built in Unity. Players choose a substance loadout at a bar, navigate a procedurally generated route home, complete bedtime routines as a rhythm game, then receive scores and carry-forward items for the next night. Sessions are structured as 3–5 night "crawls" that escalate in difficulty and reward.

- **Engine:** Unity (3D)
- **Language:** C#
- **Platform Target:** PC / Steam
- **Players:** 1–4 co-op (local + online)

---

## Folder Structure

```
Assets/
├── Scripts/
│   ├── Core/           # Game loop, session management, crawl state
│   ├── Player/         # Character controller, drunk physics, input
│   ├── Bar/            # Bar selection, substance loadout, menu logic
│   ├── Run/            # Procedural route generation, obstacle/event system
│   ├── Home/           # Nightly routines, rhythm input system
│   ├── Scoring/        # Points, multipliers, carry-forward logic
│   └── UI/             # Menus, HUD, score screen
├── Prefabs/
├── Scenes/
├── Art/
└── Audio/
docs/
└── GDD.md              # Full Game Design Document — read this for design intent
```

> Update this section when new folders are added.

---

## Core Systems & Naming Conventions

| System | Class/Namespace | Notes |
|---|---|---|
| Drunk movement physics | `DrunkPhysics` | The sway oscillation system — core of the game |
| Substance loadout | `SubstanceLoadout` | Built in bar phase, drives DrunkPhysics params |
| Crawl state | `CrawlManager` | Manages multi-night progression and carry-forwards |
| Nightly loop | `NightManager` | Sequences the 4 phases each night |
| Procedural route | `RouteGenerator` | Seeded per crawl, layout shifts per night |
| Event system | `RunEventSystem` | Weighted pool, reads substance state + crawl context |
| Rhythm input | `RhythmSystem` | Used in home phase routines |
| Carry-forwards | `CarryForwardData` | ScriptableObject — buffs and scars between nights |

Use these names consistently. Don't rename without updating this file.

---

## The Game Loop (Summary)

Each **Crawl** = 3–5 nights. Each **Night** = 4 phases:

1. **Bar Phase** — Player picks a bar and builds a `SubstanceLoadout`. This sets `DrunkPhysics` parameters for the run.
2. **Run Phase** — Navigate procedural route home. `DrunkPhysics` sway is the core mechanic. Obstacles and events fire from `RunEventSystem`.
3. **Home Phase** — Complete nightly routines via `RhythmSystem`. Harder when more intoxicated, higher reward.
4. **Score Phase** — Points tallied, `CarryForwardData` generated, next night previewed.

Carry-forwards persist within a crawl as **Buffs** (helpful) and **Scars** (flavor consequences, not hard punishments).

See `docs/GDD.md` for full detail on every system.

---

## Substance System

Each substance type sets distinct `DrunkPhysics` parameters:

- **Beer** — slow, durable, mild sway. Beginner-friendly.
- **Spirits** — fast intoxication peak, deep crash, erratic bursts.
- **Stimulants** — high speed, overconfident movement, fragile.
- **Depressants** — slow physics, wide sway, extended duration.
- **Mixed** — emergent unpredictable effects, high score multiplier.
- **Edibles** — delayed onset, peaks mid-run not at start.

The substance loadout is the game's stealth difficulty slider. Every loadout must have a viable path home — just a different one.

---

## Design Principles

These should inform every implementation decision:

- **Clip-worthy first.** Every event, animation, and physics interaction should be worth watching on a stream. If it's fun but visually boring, it needs work.
- **The bar choice is the difficulty slider.** Never make a loadout feel like a trap — chaotic loadouts should be rewarding, not just punishing.
- **Scars tell a story, they don't block progress.** Carry-forward consequences should add flavor and comedy, not feel like walls.
- **The home phase is the personality layer.** Invest in animation and audio here — it's where players attach to characters.
- **Sway is the rhythm game.** The drunk oscillation embedded in movement IS the rhythm mechanic. Don't add separate rhythm mini-games that break flow.

---

## Current Development Priority

Build in this order — don't skip ahead:

1. `DrunkPhysics` sway system — must feel right before anything else
2. Single-night loop (bar → run → home → score), no crawl persistence yet
3. `RouteGenerator` with 3–4 landmark archetypes
4. 2–3 substance types with distinct movement profiles
5. Home phase routines with `RhythmSystem`
6. Multi-night crawl with `CrawlManager` and carry-forwards
7. `RunEventSystem` with minimum 10 distinct events
8. Art pass — character expressiveness, substance VFX
9. Multiplayer (2-player first, then 4)
10. Steam page + streamer outreach

---

## Notes for Claude Code

- Always check `docs/GDD.md` before implementing a new system to verify design intent
- Prefer `ScriptableObject` for data-driven systems (substances, events, carry-forwards)
- Keep `DrunkPhysics` parameters serialized and tweakable in the Inspector — these will need constant tuning
- When in doubt about naming, use the table in the **Core Systems** section above