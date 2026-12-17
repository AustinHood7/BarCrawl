# Reactive Pedestrians: design and build plan

**Goal:** pedestrians stop being scenery. You can bump them, knock them flat at run-up speed, hit them with a thrown bottle, and they react: stumble, fall, get up, glare, shove back, run away, gather to watch a fight, film you on their phones. Along the way this builds the **NPC foundation** that police, bouncers and gangs (ROADMAP M3) reuse.

**Done when:** in a 2-player session, one player sprints into a walker, the walker ragdolls on both screens, gets up, and (depending on who they are) shoves the player back or runs off; a nearby group scatters; ten seconds later the street looks normal again. No drop in frame rate with a full Midtown crowd.

---

## 1. Where we start

`PedestrianSystem` (on `Managers`) builds the crowd from the city seed when `CityLayout.Built` fires:

- **Walkers** loop a block's sidewalk. Position = a function of the shared server clock, so every machine agrees without sending anything. Each machine adds a local dodge (sidestep and slow down for players and props) and catches up afterwards.
- **Idlers** stand in groups by bar doors, on random doors and in the meeting bar.
- **Bodies** are clones of the player's `Character` (outfit from a seeded `PlayerAppearance`, drunk face), kinematic capsules so you bump into them. Hidden past 65 m.
- **Nothing is networked** and nothing can affect them.

That model is worth keeping: a crowd of 40–64 people costs zero bandwidth. The plan adds interaction **on top of it** instead of turning every pedestrian into a NetworkObject.

---

## 2. Core idea: three tiers

| Tier | Who | Simulated by | Synced how |
|---|---|---|---|
| **0 · Scenery** | Every pedestrian, most of the time | Every machine, from the clock (as now) | Not at all |
| **1 · Reacting** | A pedestrian something just happened to (bumped, hit, scared) | Every machine plays the reaction locally | The **host broadcasts an event** (who, what, direction, when); while a reaction moves them off their loop, the host sends their position a few times a second |
| **2 · Agent** | Later: cops, bouncers, gang members, an angry pedestrian chasing you | The host (NavMesh + AI) | A real NetworkObject (NetworkTransform + state) |

A pedestrian moves 0 → 1 when something happens and back to 1 → 0 once they've recovered and walked back to their loop. Tier 2 is out of scope here, but phase 3 builds the pieces it needs (runtime NavMesh, an NPC body that can fall and get up), so cops are mostly AI work afterwards.

**Why events, not full sync:** the reaction is short, mostly predictable (a stumble in a direction, a fall, a flee route) and cosmetic in its details. The traffic system already works this way (everyone simulates, the host corrects), and it keeps a busy street cheap.

---

## 3. Who owns what

Every new piece answers the project's standing question.

| Thing | Owner | Sync |
|---|---|---|
| Pedestrian identity (id, look, loop, personality) | Nobody: derived from the city seed | Same on every machine |
| Detecting that **my player** hit a pedestrian | The player's owner (like traffic hits) | Owner → host `PedHitRpc(id, impulse, kind)` |
| Detecting that **my punch / my thrown prop** hit one | The attacker / the prop's owner | Same RPC |
| Deciding what happens (cooldowns, reaction, personality) | **Host** | Host → all `PedEventRpc` |
| Playing the reaction (animation, ragdoll, sidestep) | Every machine, locally | From the event |
| Position while off the loop (fleeing, confronting) | Host | `NetworkList<PedState>` of active reactors only (≤ 16), 5 Hz, clients ease toward it |
| A pedestrian shoving a player back | Host decides, the **player's owner** applies it | `NetworkPlayer.ReceiveHitRpc` (exists) |
| Late joiners | Active `PedState` list replays current reactions; everyone else is clock scenery | Automatic |

New code lives in `Assets/Scripts/World/` (or a new `NPC/` folder): `PedestrianNet` (NetworkBehaviour on `Managers`, owns the RPCs and the active list), `PedestrianBody` (per-pedestrian reaction controller), personality data in `PedestrianSystem`.

---

## 4. What pedestrians do

### Personalities (seeded per pedestrian; mix set per `CityTheme`)

| Personality | Bumped | Knocked down | Fight nearby |
|---|---|---|---|
| **Calm** (most) | Stumble, "hey!", carry on | Get up, glare, walk off | Step back, watch from a distance |
| **Timid** | Flinch, hurry past | Get up and **run** | Scatter |
| **Grumpy** | Turn and **shove back** (balance impulse) | Get up and **confront**: follow and shove, gives up after a few seconds | Watch, maybe cheer |
| **Drunk** | Both stumble, laugh | Stay down longer, then wobble off | Cheer, try to join (later) |
| **Filmer** | Annoyed | Get up and film you | **Phone out**, flash on, stands and films |

Theme examples: Midtown = more calm and timid; Brooklyn = more grumpy; bar doors = more drunk.

### Reactions (what triggers what)

| Trigger | Detected by | Reaction |
|---|---|---|
| A brush at walking speed | Player owner (contact, low speed) | Look at you, sidestep (exists), a small personality bark |
| A bump (≥ ~2.5 m/s head-on) | Player owner | **Stagger**: a short animated stumble in the push direction, 0.3–0.8 m. Grumpy shoves back |
| A slam (run-up speed, ≥ ~5 m/s) or a haymaker | Player owner / attacker | **Ragdoll** (`CharacterRagdoll`), lie 2–4 s, get up, then the personality reaction |
| A thrown or swung prop | Prop owner (`GrabbableProp` impact already finds players; add pedestrians) | Light prop = stagger, heavy = ragdoll |
| A drunk player staggering past within ~3 m | Each machine locally (cosmetic) | Head turns, a wider berth |
| A punch thrown within ~10 m | Host (from the combat event) | Bystanders: scatter / watch / film by personality |
| A pedestrian ragdolled nearby | Host | Gasp, look, timid ones back away |

**Rules that keep it fun:**
- Pedestrians **never knock players down**: a grumpy shove is a balance impulse under the impact window, like a jab. Getting floored stays reserved for real threats (cops, gangs, cars).
- **Cooldown per pedestrian** (~1.5 s) so a wobbly player pinballing through a crowd doesn't spam ragdolls.
- **Reactions resolve**: everyone returns to their loop within ~15 s. The street never stays in chaos.
- Every reaction is visible on the body before it affects you (the same principle as drunk movement): a grumpy pedestrian squares up for half a second before shoving.

### Hooks for later (built now, unused until M3)
- **Witness log** (host): `(event, place, time, players involved, witnesses)`. The heat system reads it, so "seen staggering near a cop" and "a bystander filmed you" come for free.
- **Promote to agent**: a grumpy confrontation is the first tier-2-style behaviour (host-run, leaves the loop, targets a player). Bouncers and gang members reuse it.

---

## 5. Build phases

Each phase ends with something playable and a play test.

### Phase 1: knockdowns and events (the foundation) — DONE (Dec 14, 2026; verified by the Pedestrian Play Test, solo host)
- Stable pedestrian ids (already deterministic from the seed) and a lookup id → body.
- `PedestrianNet` on `Managers`: `PedHitRpc` (owner → host), host validation (distance, cooldown), `PedEventRpc` (host → all).
- Detection: the player owner checks its own player against nearby pedestrians each physics step (`PlayerController` collisions already know the head-on speed; add the pedestrian case). PlayerCombat's impact sphere and `GrabbableProp` impacts include pedestrians.
- `PedestrianBody`: a small state machine `Scenery → Stagger | Down → GettingUp → Returning → Scenery`. Make `CharacterRagdoll` drivable without a `PlayerController` (it has `GoLimp` / `Recover`); build the ragdoll **lazily** on the first knockdown (crowd cost stays the same).
- While reacting, the body leaves clock control; `Returning` walks it straight back to its loop point, then the existing catch-up takes over.
- The player gets the bump too: bumping a person slows you and kicks your balance like hitting any big obstacle.
- **Play test:** `PedestrianPlayTest` (like `MovementPlayTest`): put the player beside a walker, sprint into them, check the event, the ragdoll, the get-up and the return; log timings.
- **Done when:** knocking someone down looks the same on two clients (Multiplayer Play Mode) and they rejoin the crowd.

### Phase 2: personalities and bystanders — DONE (Dec 14, 2026; Pedestrian Play Test, solo host)
- As built: no NavMesh yet, so flee / confront are short straight-line moves stopped by walls; confront only starts within 5 m and gives up after 3.5 s. The shove is applied by the culprit's own machine (it checks reach there) instead of a host `ReceiveHitRpc`.
- Seeded personality per pedestrian; mix per theme (`CityTheme.pedestrianMix`, bump `PresetVersion`).
- Stagger vs ragdoll thresholds; the grumpy shove back (via `ReceiveHitRpc`), timid flinch, drunk stumble, calm glare.
- Bystander reactions to knockdowns and punches within a radius (host picks who reacts; same event channel).
- Look-at: heads track a staggering player nearby (local, cosmetic).
- **Done when:** the same crash gets different reactions from different people, and a punch makes a group scatter.

### Phase 3: off the loop (NavMesh) — DONE (Dec 14, 2026; Pedestrian Play Test, solo host)
- As built: the NavMesh is baked with `NavMeshBuilder` (no `NavMeshSurface` component) in the background, ~0.2 s. Every machine simulates the paths; the host's position stream (named message, not a `NetworkList`) corrects clients. Not yet verified with two clients.
- **Runtime NavMesh** of the generated city (AI Navigation's `NavMeshSurface` on the city root, built after generation, sidewalks + roads + plazas + parks; bake time measured and kept under ~1 s, async if needed). Every machine bakes the same city.
- Flee (timid) and confront (grumpy: follow the player, square up, shove, give up) use NavMesh paths; the host runs them and syncs position through the active `PedState` list; clients ease toward it.
- Return-to-loop by path instead of a straight line.
- **Done when:** a timid pedestrian runs around a corner to get away and a grumpy one follows you across the street, both matching on two clients.

### Phase 4: crowd moments
- **Filmers:** phone prop in hand, screen glow, an occasional flash; they stop to film fights, knockdowns and very drunk players.
- **Fight ring:** during a fight, nearby pedestrians form a loose ring at ~4 m, watch, cheer (animation hooks; audio later).
- The witness log fills in (for police in M3).
- **Done when:** a bar-door brawl draws a filming, cheering crowd that breaks up once it's over.

### Phase 5: cars and pedestrians (overlaps the "smarter cars" work)
- Cars brake for pedestrians who stumble or flee into the road; a car can hit a pedestrian (ragdoll, the driver stops and yells).
- Occasional jaywalkers so the road isn't only for players.

---

## 6. Performance budget

- **Crowd size stays as now** (`CityTheme.pedestrians`: 36–64). Reacting pedestrians: at most 16 at once (oldest reactions end early past that).
- **Ragdolls are built on demand** and stay built, but only ~4 can be limp at once; extra knockdowns use the animated fall.
- **Distance rules stay**: past 65 m pedestrians are hidden and their animators stop; reactions out there resolve instantly (snap back to the loop).
- **Network:** events are a few bytes each; the active list is ≤ 16 entries at 5 Hz.
- **Known cost to fix first:** each pedestrian clones the full `Character` with every clothing mesh, so a Midtown crowd holds ~7,800 skinned mesh renderers (most inactive; seen in the memory test). Phase 1 strips the inactive clothing from pedestrian clones after dressing them. That's cheap and makes room for ragdolls.

---

## 7. Testing

- `PedestrianPlayTest` (editor, like `MovementPlayTest`): scripted crashes, punches and prop hits per personality; logs reaction type, down time, return time and frame time to `Logs/pedestrian_test.txt`.
- Multiplayer: Window > Multiplayer > Multiplayer Play Mode with a virtual player; check both screens agree on who's down and where fleeing pedestrians end up.
- Memory Soak Test after phase 1 (ragdolls and stripped clothing should leave memory flat or lower).

---

## 8. Open questions

1. **Can pedestrians hurt you?** Proposed: no HP damage until the HP system exists; shoves are balance only. Afterwards, maybe a small amount from grumpy ones.
2. **Can you grab and throw pedestrians** (the GDD mentions grabbing NPCs)? It fits phase 3 (once they can ragdoll, a held ragdoll is close), but it's a lot of chaos for a crowd. Proposed: later, behind a design check.
3. **Does hurting bystanders cost you?** Proposed: nothing directly now; once police exist, the witness log raises heat. A scoring penalty ("menace to society") is a nice scar for M6.
