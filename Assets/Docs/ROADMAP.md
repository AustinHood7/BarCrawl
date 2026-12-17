# BarCrawl — Development Roadmap

_Last updated: 2026-12-13_

This is the **what we're building and in what order** document. Design intent for each system lives in [GDD.md](GDD.md); this file turns it into milestones with priorities and a "done when" for each.

**Priority key**
- **P0**: needed for a playable networked vertical slice. Nothing else matters until these work.
- **P1**: makes it a real game loop people would replay.
- **P2**: depth, variety, polish.
- **P3**: platform, launch, marketing.

---

## 1. Locked decisions

| Decision | Choice | Consequence |
|---|---|---|
| **Camera** | **First person by default**, optional third person (V / R3, remembered). | Needs a visible character body, a camera rig separate from the player, and camera collision. The current first-person head-sway/roll effects move to a subtle camera offset; the drunk feel is mainly carried by the **visible body** now. |
| **Players** | **1–4 player online co-op is the core experience.** Solo must still work. | Networking is built in from the start, not bolted on at the end. Every new system must answer "who owns this, and how is it synced?" |
| **Health** | **HP bar separate from balance.** | Balance = staggers and knockdowns (short term). HP = damage (long term). Hits affect both, differently. |
| **Unconscious** | HP 0 → **unconscious**, not dead. Teammates can **drag or carry you to the finish**. | Downed state, drag/carry mechanics and team-wipe rules are core systems, not polish. |
| **Fail state** | Arrest, team wipe or blackout **ends the night with a funny scar**, not a game over (GDD: "scars tell a story, they don't block progress"). | |

### Implementation choices
- **Network stack.** Implemented with Unity **Netcode for GameObjects** and **Relay via Multiplayer Services Sessions**, with an option to switch the transport to Steam (Facepunch.Steamworks) for launch. Use **owner-authoritative movement** (each client simulates its own player and `DrunkPhysics`, then syncs to others): responsive, simple, and cheating doesn't matter in co-op. Use **host-authoritative** NPCs, cops, props and HP.
- ~~**Map approach.**~~ **Decided (2026-12-13):** generated cities, one theme per night (Lethal Company-style moons). `CityGenerator` builds a seeded 4×4-block grid from a `CityTheme`; the hand-built street stays as a test scene. Loop: hit bars until last call (escalating bar quota), get home before sunrise.

---

## 2. Historical milestone snapshot (December 13)

For the working camera, automation and testing workflow see [AGENTS.md](../../AGENTS.md). Verify milestone status in code before planning.

| Area | State |
|---|---|
| Drunk movement | ✅ **`DrunkPhysics` balance model + `PlayerController` rewrite**, third person. Sway, momentum, stagger, catch-step, animated falls, hit impulses, debug balance HUD. |
| Character | 🟡 Mixamo placeholder with idle/walk/run blend, fall/get-up clips and a procedural drunk layer (lean, head loll, balance arms). |
| Night loop | 🟡 `NightManager` switches Bar → Run → Home → Score and toggles UI panels. The phases are empty placeholders and it's a singleton that assumes one player. |
| Run finish | 🟡 `RunFinishTrigger` (HomeZone) ends the run on the first player that touches it. Needs "all players / team" rules. |
| Map | 🟡 Generated cities (`CityGenerator` + 3 `CityTheme`s): blocks, alleys, parks, bars, home, taxi drop-off. Greybox primitives. The hand-built street + neighborhood is kept as a test area (hidden while a city exists). |
| Crawl loop | 🟡 First pass: briefing (city + quota, host can reroll), clock (last call 02:00, sunrise 05:00), drink by standing in a bar doorway, bar quota per night, results. Placeholder IMGUI HUD (`CrawlHUD`). Untested in multiplayer. |
| Networking, HP, downed/drag, combat, police, NPCs, substances, scoring, home routines, audio, characters | ❌ Not started. |
| Input | ✅ `BarCrawlControls.inputactions` via `PlayerInputReader` (keyboard/mouse + gamepad, per-player copies). |
| Prefabs, audio | ❌ None yet. |

---

## 3. Core rules: health, balance, unconscious

These two meters drive combat, police, hazards and co-op. Everything that can be knocked over gets a `DrunkPhysics` + `Health`.

| | **Balance** (`DrunkPhysics`) | **HP** (`Health`) |
|---|---|---|
| Timescale | Seconds | Whole night |
| Damaged by | Shoves, hits, sharp turns, collisions, slippery ground | Punches, falls from height, cars, bottles, dog bites |
| Recovers | Constantly, by itself | Only via items/events: kebab, water, bench rest, teammate help |
| At zero | **Stagger → knockdown** (ragdoll, get back up) | **Unconscious** (ragdoll, stays down) |
| Drunk modifier | Drunker = wobblier, knocked over more easily | Drunker = **takes less damage** ("liquid courage") but heals less. Keeps chaotic loadouts rewarding. |

Interactions:
- A knockdown (losing balance) deals a small HP hit. Falling off something high deals more.
- Getting hit while already knocked down deals bonus HP damage, so protect your downed friends.

### Unconscious & team carry
- **Going down:** HP 0 → full ragdoll, player can't move. The camera switches to spectating a teammate, and the player can **groan/ping** to call for help (and say funny voice lines).
- **Drag:** a teammate grabs a limb or collar and drags the ragdoll. Slow, and the weight **pulls on the dragger's balance**, so drunk friends dragging drunk friends is the comedy.
- **Fireman carry:** faster than dragging, but a big hit to the carrier's balance; a stagger drops the body. Two players can carry one together (stable, slow).
- **Revive:** optional, short channel (splash water, smelling salts, slap) that restores a little HP. Rewards stopping in a safe spot.
- **Reaching home unconscious counts.** The body crossing the finish = that player finishes, with a score penalty and a scar ("Carried Home").
- **Threats to downed players:** cops can **arrest** an unconscious player (teammates can interrupt before they reach the squad car), muggers loot them, dogs drag them off.
- **Team wipe:** everyone unconscious → night ends ("Woke up in a bush", scar for all).
- **Solo:** with no teammates, unconscious = wake up after ~10 s with low HP at a nearby "embarrassing" spot (bin, bench, fountain), with a score penalty and a scar. A second time ends the night.

---

## 4. Milestones

### M0: Housekeeping & third-person (2–3 days) · P0
- [ ] Commit the current work (the movement rewrite isn't committed yet).
- [x] Rename `SampleScene` → `Night_Greybox` (done 2026-12-12; profile is now `Night_GreyboxProfile`).
- [x] Fix the docs (done 2026-12-12): `GDD.md` is now the real design doc; root `CLAUDE.md` describes the current architecture.
- [x] Move input to the Input Actions asset (done 2026-12-12): `Assets/Input/BarCrawlControls.inputactions` + `PlayerInputReader`. Move/Look/Sprint/Jump are wired; Punch, Shove, Grab, Interact, Ping are bound but not used yet. Gamepad bindings are untested on real hardware.
- [x] **Third-person conversion** (done 2026-12-12; needs hands-on tuning):
  - Camera rig as a separate object: orbit, follow with lag, shoulder offset, camera collision (spherecast), and a subtle roll/offset from the player's lean.
  - Character turns to face the move direction (drunk: turns lag and overshoot), not the camera.
  - Visible placeholder body with lean (the capsule already leans; make it always visible).
  - Fall/ragdoll camera reuses the existing third-person fall cam.
- [ ] Move `DrunkPhysics` tuning into a `SubstanceProfile`-ready shape (no hard-coded sobriety in the scene).

**Done when:** the player runs around the greybox in third person on keyboard/mouse and gamepad, and the stagger is readable *from behind*.

---

### M1: Networking foundation (P0)
Build this before content, so every later system is built networked from the start.

| Task | Notes |
|---|---|
| Netcode for GameObjects + Relay/Lobby | Host / join with a code. 4 players. |
| Networked player prefab | Owner-authoritative movement + `DrunkPhysics`; others see interpolated position, lean and stagger. |
| Networked ragdoll/falls | Sync fall direction + pose (start with root transform only; full limb sync later). |
| `NightManager` → networked | Host drives phase changes; per-player state (ready, finished, unconscious). Remove single-player singleton assumptions. |
| Player-vs-player bumps | Players colliding apply balance impulses to each other (the first co-op comedy). |
| Spawn points ×4, name tags, simple ping | |

**Done when:** 4 people join from different machines, stumble around together, knock each other over, and it looks the same on every screen.

**Status (2026-12-12): first pass built, not yet tested in play** (blocked on a Unity restart for Burst). Built: NGO 2.14 + Multiplayer Services (Relay sessions by code, LAN by IP, Solo); `Player.prefab` with owner-authoritative `NetworkTransform`/`NetworkRigidbody`; `NetworkPlayer` syncing drunk state (lean, sway, stagger, falls, speed) so remote players animate the same; networked `NightManager` (host-driven phases, 4 spawn slots, run ends when everyone is home); player-vs-player bumps; name tags; pings; Multiplayer Play Mode for in-editor testing. Still to do: full ragdoll/limb sync (falls are animated, so root + state is enough for now), a real lobby UI, and a test with 4 machines.

---

### M2: Vertical slice: one complete co-op night (P0)
The goal: a team plays **bar → walk home through one street with hazards → bedtime routine → score**, and it's fun for 10 minutes.

| System | Scope for M2 | Folder |
|---|---|---|
| **Health & unconscious** | `Health` component (host-authoritative), HP bar, downed state, **drag** (carry can wait for M3), revive, team-wipe rule, solo wake-up rule. | `Player/`, `Core/` |
| **Substance profiles** | `SubstanceProfile` ScriptableObject driving `DrunkPhysics` + movement + damage resistance. Ship **Beer** and **Spirits**. | `Player/` |
| **Intoxication over time** | Sobriety curve during the run (spirits peak then crash, beer is steady). | `Player/` |
| **Bar phase** | Each player picks 2–4 drinks from a simple menu; team sees everyone's loadout and the combined multiplier. | `Bar/` |
| **Run hazards** | 5 hand-placed hazards: open manhole, puddle (low friction), shoving pedestrian, crossing car (big HP + balance hit), curb/stairs trip. | `Run/` |
| **Finish rules** | Night ends when every player is home, unconscious, or arrested. Bodies dragged into HomeZone count. | `Run/` |
| **Home phase (minimal)** | 2 routines played with the sway rhythm (input timed to `SwayPhase`). All players simultaneously, at their own houses or one shared flat (see open questions). | `Home/` |
| **Scoring** | Team score + individual awards ("Most Falls", "Designated Dragger", "Untouchable"). | `Scoring/` |
| **HUD** | HP bar, balance meter (promoted from the debug HUD), teammate HP/status, downed-teammate markers, objective marker home. | `UI/` |
| **Drunk post-processing** | Volume weights driven by local sobriety: blur, chromatic aberration, vignette pulse on stagger. | `VFX/` |
| **Placeholder audio** | Footsteps, grunts, impacts, ambient city, bar music, groan pings. | `Audio/` |

**Done when:** a 4-player night runs start to finish, at least one player gets dragged home unconscious, and everyone laughs.

---

### M3: Combat, carry & police (P1)

#### Combat (drunken brawling)
- **Moves:** Punch (small balance impulse + HP damage), Shove (big balance impulse, little damage), Grab/Throw (NPCs, props, **teammates**).
- **Drunken-master hooks:**
  - Attacks thrown *with* your lean hit harder (momentum transfer).
  - A stagger works as a dodge: reduced hit impulse while lurching.
  - Drunker = hit harder, wobble more, take less HP damage.
- **Friendly fire:** balance impulses ON (pushing friends is funny), HP damage OFF by default, as a lobby option.
- **Throwables:** bottles, bins, cones, chairs.
- **Enemies:** 1 brawler NPC type (bouncer / angry drunk): approach, telegraphed wind-up, swing, get knocked over. Uses the same `DrunkPhysics` + `Health`.
- **Feedback:** hit-stop, camera shake, ragdolls, impact SFX. This is where "clip-worthy" is won or lost.
- **Fireman carry + two-person carry** (from §3).

#### Police / heat system
- **Team heat level 0–3**, raised by fighting, vandalism, being *seen staggering* near a cop, causing car accidents.
- **Cop AI** (NavMesh, already in packages): patrol → notice (line of sight + suspicion meter) → chase → tackle.
- **Tackle = big balance hit.** If a player goes down near a cop → cuffed and walked to the squad car. **Teammates can rescue** them before they're loaded in (shove the cop).
- **Arrested** = that player's night ends in the drunk tank (scar). Cops also target unconscious players.
- **Escape:** break line of sight, hide (dumpsters, porta-potties, ducking into a bar), heat cools over time. Splitting up spreads the cops.

**Done when:** the team can start a bar fight, flee cops through two streets, rescue a cuffed friend, and carry an unconscious one home.

---

### M4: Maps & city generation (P1) — first pass pulled forward (2026-12-13)

**Built:** `CityGenerator` (seeded, runtime, identical on every client), `CityTheme` (Neon Downtown, Old Harbour, College Town in `Assets/Resources/Cities`), `BarVenue` doorways, crawl rules in `NightManager`. **Next:** NavMesh bake at runtime (for cops/NPCs), more block types (construction site, plaza, main road with traffic), per-theme props and hazards, bar specialties (substances), interiors (optional), performance (merge window meshes), a real lobby/briefing UI with a city picker.

The original plan, still the direction for content:

#### Map plan
1. **Modular street kit** (greybox): road, sidewalk, curb, crosswalk, corner, T-junction, alley, facades (3–4 heights), doorways, stairs, fences, lamp posts, benches, bins. Streets need to be **wide enough for 4 players + a dragged body**.
2. **One handcrafted neighborhood**, about 4×4 blocks:
   - **Bar strip** (start): neon, crowds, bouncers, high cop presence.
   - **Residential** (end): quiet, dark, dogs, sprinklers, fences.
   - **Park**: open space, uneven ground, fountain, ducks.
   - **Alleys**: shortcuts, hiding spots, muggers. Tight for dragging bodies (risk/reward).
   - **Construction site**: scaffolding, holes, risky shortcut.
   - **Main road**: traffic crossing, the most dangerous straight line.
3. **Landmark archetypes**: 3–4 set pieces the route must pass (kebab shop, bridge, 24h store, park fountain).

#### City generator (was RouteGenerator)
- Seeded per night; a new city and theme each night. Deterministic from the seed, so every client generates the same map. ✅ first pass
- Bars spread over the city, more than the quota, so the crew chooses a route. ✅ first pass
- Swap primitive blocks for authored chunks (facade kits, landmark set pieces) per theme.
- Guarantees **every drink mix has a viable way home**: a safe-but-long route plus risky shortcuts.
- Places hazards/events from the event pool.

**Done when:** each seed produces a different, navigable city with recognisable districts, identical on all clients, and a crew can plan a crawl through it.

---

### M5: Content depth (P1 → P2)

| System | Scope |
|---|---|
| **More substances** | Stimulants, Depressants, Edibles (delayed onset), Mixed (emergent, high multiplier). Each distinct **in movement**. |
| **RunEventSystem** | Weighted pool reading substance + crawl + team context. 10+ events: street preacher shove, pigeon swarm, ex-partner encounter, kebab detour (heal + sober), lost shoe (limp), rain (slippery), mugger (targets downed players), food truck fight, sprinklers, loose dog (drags bodies), cop checkpoint, stranger joins the crawl. |
| **Pedestrian NPCs** | Crowds that walk, react, get bumped (balance both ways), film you on phones. |
| **Interactables** | Doors, fences to climb (boost a teammate over), benches (heal), street food (heal + sober), vending machines. |
| **Home phase expansion** | 5–6 routines. Harder when more intoxicated; co-op routines (one holds the key steady, one turns it). |

---

### M6: Multi-night crawl (P1)
- `CrawlManager`: 3–5 nights, escalating difficulty and reward. Host owns crawl state.
- `CarryForwardData` (ScriptableObject): **Buffs** and **Scars** per player (black eye = vignette, lost shoe = limp, "Carried Home" = starts next night with low HP, drunk tank = starts at the police station).
- Save/load of crawl progress; handle a player dropping out or joining mid-crawl.

**Done when:** a 3-night co-op crawl is playable, and scars from night 1 visibly change night 2.

---

### M7: Art, audio & feel pass (P2)
- Humanoid character model with an **active ragdoll / procedural animation driven by `DrunkPhysics` lean**. Needed for convincing drag/carry poses. Customisable outfits/colours so 4 players are easy to tell apart.
- Substance VFX, neon night environment art, wet streets.
- Reactive music (lowpass/pitch wobble when wasted), voice lines for groans/pings.
- Main menu, lobby UI, settings including **reduced motion** (camera roll/shake/FOV kick sliders). Drunk games make people motion-sick.

---

### M8: Multiplayer polish & ship (P3)
- Steam transport, Steam friends invites, reconnection handling.
- Optional proximity voice chat (very on-brand for a drunk party game).
- Local split-screen (stretch goal; depends on the M0 input refactor).
- Steam page, trailer from real co-op clips, streamer outreach, demo build.

---

## 5. Build order at a glance

```
M0 Housekeeping + 3rd person ─► M1 Networking ─► M2 Co-op vertical slice ─► M3 Combat/Carry/Police
                                                                                    │
                                                         M4 Maps + RouteGenerator ◄─┘ (can overlap with M3)
                                                                    │
                                     M5 Content ─► M6 Multi-night crawl ─► M7 Art/audio ─► M8 MP polish + ship
```

Greyboxing the neighborhood (M4 steps 1–2) can start during M3, since fights and chases need streets to happen in.

---

## 6. Planned code layout

```
Assets/Scripts/
├── Core/       NightManager ✅ (→ networked), CrawlManager, GameManager, SaveSystem
├── Network/    NetworkBootstrap, LobbyManager, PlayerSpawner
├── Player/     PlayerController ✅, DrunkPhysics ✅, ThirdPersonCamera, Health, Downed,
│               DragCarry, SubstanceProfile, Intoxication, PlayerCombat
├── Combat/     HitImpulse, Throwable, BrawlerAI, HitFeedback
├── Police/     HeatSystem, CopAI, ArrestHandler, HidingSpot
├── NPC/        Pedestrian, CrowdSpawner
├── Bar/        BarMenu, SubstanceLoadout
├── Run/        RunFinishTrigger ✅, RouteGenerator, RunEventSystem, Hazards/
├── Home/       RoutineRunner, RhythmSystem (sway-timed)
├── Scoring/    ScoreTracker, Awards, CarryForwardData
└── UI/         HUD, HealthBar, BalanceMeter, TeamStatus, ResultsScreen, Menus
```

Shared rules:
- Anything that can be knocked over has `DrunkPhysics` (balance) + `Health` (HP).
- Damage and knockbacks go through one `HitInfo` path (balance impulse + HP damage + source), so combat, hazards, cops and cars all behave consistently and sync the same way.

---

## 7. Open questions
- Home phase with 4 players: one shared flat (co-op chaos) or each player's own home (separate finishes)?
- Fixed protagonists (4 distinct characters with personalities) or customisable avatars?
- Real-world substances vs. fictional drinks: affects platform/rating. Fictional cocktails keep the mechanics and avoid rating issues.
- ~~Run timer~~ Decided: last call (02:00) closes the bars, sunrise (05:00) ends the night.
- Target night length: ~8–12 min suggested for streamability.
- Do players have to stick together (e.g. a tether/buff for staying close) or can they split up freely?
