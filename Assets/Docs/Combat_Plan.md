# Combat pass: plan

## Current controls

Hold left mouse or LT for the left fist, right mouse or RT for the right. Drag slowly to position a hand and stop to hold it there. Sweep quickly to strike. The spring carries the wrist forward through the sweep, then returns it to the chosen position. With both raised, the hands move together and one leads each strike. Moving past the hand range turns the view. Lower both hands to return to normal look.

Tap G or D-pad down with a fist raised to focus a visible opponent near the center of the view within 6 m. The camera tracks them while the hands move freely. Tap again or lower both fists to leave focus. Losing sight, moving beyond 8 m or a knockdown also ends focus.

With both up, flick left to swing the right fist or right to swing the left. Vertical gestures keep the selected hand. Each arm recovers for 0.45 s from the start of a swing, including a miss. The other arm stays available. Lowering a hand never clears its cooldown. R / X grabs a prop and either punch button throws it.

Tap Left Ctrl or RB to dodge along your movement input or backstep at rest. A grounded step travels about 1.35 m in 0.23 s with a 0.7 s cooldown. It uses normal collisions and grants no invulnerability. NPCs retain their guard. Older player guard drills below are historical.

Goal (ROADMAP M3 "drunken brawling"): fights that are clip-worthy, readable from first person, and fair online.
Ownership stays as it is: the attacker's machine detects hits, the victim's owner applies them (balance, reactions),
the host owns anything persistent (HP, knockouts, NPC decisions).

## Phase 1: aim and feel (DONE 2026-12-14)

- **Punches aim where the camera looks.** `PlayerCombat` takes the camera yaw through the wind-up; the hit sphere
  goes along it, and `PlayerController.HoldFacing` turns the body to it (a quicker turn on the normal drunk
  spring, so a wasted swing can still overshoot). Remote players see the body turn, so the clip points the same way.
- **First person shows only your arms** (`FirstPersonBody`): arm-only copies of the body + clothing meshes; the
  full body is shadows-only again (shadow keeps its head). Punches are re-animated for the eyes (jab = left
  straight, haymaker = right hook) and land on the attack's real impact time.
- **Momentum:** + up to 50% for punching at a sprint along the punch (speed when the swing started, since the swing
  slows you), + up to 40% for punching with your lean. Drunk punches + up to 20%.
- **A stagger works as a dodge:** a hit on someone already staggering lands at 60%.
- **Feel:** hit-stop (animation freeze 0.05 s / 0.1 s, attacker and the victim's copy), camera shake + a kick
  (attacker: small nod; victim: head snaps away from the hit), a spark burst and placeholder synthesized sounds
  (`CombatFX`: thuds, whooshes; one effect per hit, so the attacker's instant one and the victim's replicated one
  don't double).

Tested by **BarCrawl → Test → First Person Play Test** (arms only, aim within 0°, momentum ×1.5 at a sprint).

### Phase 1b (2026-12-14): swings
- First person: no hands while idle; punches are swings (wind-up out to the side, arc through the middle, follow-through), arms rise from the bottom corners (shoulders moved in view space).
- Whip to hit: the fist is a weight on a spring following the swing path in your view; whipping the camera drags it round. The hit is swept along the fist's real path every frame and power comes from the fist's speed ((v/5)^1.5, 0.5–2.4×).
- Fists up: hold Grab (RMB) with empty hands, the fist is held out like a weapon on a soft spring; flick the camera to swing it, LMB thrusts. Synced so others see the arm out (GrabHandIK).
- Blocking (done): fists up blocks hits from the front (70% / 50% heavy absorbed, costs guard, guard break = full hit + fists down 1.2 s); raising fists ≤ 0.2 s before a hit parries (attacker reels, locked out 0.6 s).
- Still to do: a guard meter on the HUD, a block pose / sound visible to others, a proper swing sound per speed, a third-person fists pose beyond the IK arm.

## Phase 2: health and knockouts

- `Health` on the player, **host-authoritative** (`NetworkVariable<float>`); damage requests go to the host with
  the hit (punches, props, cars, falls from height), which applies the drunk modifier (drunker = takes less).
- HP 0 = **unconscious**: ragdoll that stays down, camera spectates a teammate, groan ping. Solo: wake up after ~10 s
  somewhere embarrassing (GDD rule). Getting hit while down = bonus damage.
- Friendly fire: balance always, HP off by default (lobby option later).
- HUD: own HP bar, teammate HP / downed markers.
- Open question: the Shove input is used by the haymaker today. A separate shove (big push, no damage)?

## Phase 3: people who fight back

- Grumpy pedestrians escalate: after a shove, a real fistfight (telegraphed wind-up, swing, can be knocked out).
  Reuses phase 3 of the pedestrian plan (NavMesh follow) and the host-decides event model.
- Bouncers at bar doors (refuse entry when you're too wasted or wanted).
- Same `DrunkPhysics`-style balance for NPC hits, so the rules read the same.

## Phase 4: carrying the fallen

- Drag (grab a collar / limb, weight pulls on your balance) and fireman carry; two-person carry.
- Bodies crossing the home line count (GDD).

## Later polish

- Real impact / whoosh sounds (replace `CombatFX` clips), hit decals, a short slow-mo on knockouts (local only,
  never `Time.timeScale` in a networked game).
- Blocking / ducking if fights need more depth.
