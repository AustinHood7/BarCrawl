# Combat pass: plan

## Current controls

Assisted is the default in the city and at playground startup. It supports elbow flare and shoulder rotation while you trace the strike. The playground's saved profiles stay local to that tool.

For a combination hold both buttons and reverse across the same opponent. Alternate hands within 0.85 seconds of the last contact. The second impact gets 8% more power and the third and later alternating contacts get 16%. Returning to the same hand or changing targets restarts the count. This counts physical contacts, including blocked hits, before the victim resolves defense. Dashing or falling clears the count. Each hand still needs to recover.

Sprint forward and swing to put your shoulder into a running hit. Swing after leaving the ground for a jumping attack. A downward drag in the air adds up to 15 cm of downward wrist travel. You still have to reach the target. Neither running nor jumping fires a punch on its own.

Press either fist button and whip your view across them to punch, and hold Q or LB to block (GDD, sections 3 and 7). The rest of this page covers the free hand, which you get by holding a fist button for longer than 0.28 seconds without whipping.

Hold left mouse or LT for the left fist, right mouse or RT for the right. Drag the fist out to its side to bend the elbow and pull it back. Move across your opponent to make a hook. Lift your hand first and sweep down for an overhand, or start low and sweep up for an uppercut. You supply the path, including the wind-up and follow-through. You can pause, change direction or stop short. Releasing lowers the hand.

The hand retains its horizontal and vertical position within the aiming range. Faster movement opens the elbow for reach. The physical joints lag the moving grip and resist solid surfaces. A punch starts when the moving wrist follows a deliberate sweep. As the elbow opens, a hook can still connect while the fist drives forward and the player continues the original gesture. Slow placement and recoil cannot start a punch. Motion beyond the hand range turns the camera. Lower both hands to return to normal look.

Tap G or D-pad down with a fist raised to focus a visible opponent near the center of the view within 6 m. The camera tracks them while the hands move freely. Tap again or lower both fists to leave focus. Losing sight, moving beyond 8 m or a knockdown also ends focus.

With both up, sweep left to lead with the right fist or right to lead with the left. Vertical gestures keep the selected hand. An arm that swings at striking speed recovers for 0.45 s, including on a miss. Recovery limits hits while leaving the arm free to move. The other arm stays available. Lowering a hand never clears its cooldown. R / X with hands down grabs a prop and either punch button throws it.

### Clinch

Face an opponent up close and hold R / X. No raised fist needed: you lunge and reach for them. Press a fist and whip the view to throw them that way, or click to push. Steer or step back to pull them. Release Grab or lower the gripping hand to let go. F / B shoves them away. Moving into the shove increases force. The holder can dodge to disengage. A player being held can dodge out of reach. The hold breaks after three seconds (one and a half for a fighter who isn’t worn down), on falls, obstruction or separation. Release Grab before attempting another hold.

### Evasion

Tap Left Ctrl or RB for a 1.35 m step along your movement direction, or a backstep at rest. A step takes 0.18 s and starts a 0.52 s cooldown. Press up to 0.09 s early to queue the next grounded step. Double-tap the sprint binding (Left Shift by default) within 0.30 s to dash 1.8 m in 0.24 s. A dash starts a 0.7 s cooldown. Both actions check the same timer. Holding sprint still runs.

The dash uses camera-relative movement on the second tap, including diagonals. At rest it goes forward. The player stays upright in the selected view. Dashing drops props and lowers fists. Normal collision, hit and drunken fall rules apply.

### Physics and authority

Owners drive the dash and resolve their own falls. Two bytes in DrunkState carry current dash phase and world yaw for peers and late joiners. The existing fall flags take over on impact. Despawning removes the pose. The contact chain lives on the attacking owner and modifies the existing outgoing hit strength. NPC reactions remain host decisions. No chain history is replayed on join or retained after owner disconnect. Use matching client and host builds.

The owner simulates upper arm, forearm and fist rigid bodies connected by a shoulder socket, elbow hinge and limited wrist. Only raised hands instantiate the rig. It is separate from the character ragdoll. Arm colliders resist the environment, while the existing owner sweep and target cooldown determine combat hits. Local elbows guide the visual skeleton. Peers reconstruct the pose from the replicated hand positions.

The host validates reach, facing, line of sight and exclusive holds. A server-written grip on the holder identifies the victim and hand to peers and late joiners. The host moves held pedestrians through their existing collision checks and pose stream. A held player integrates the bounded pull on their own controller and receives the host’s shove. The clinch constrains movement at the torso, with no limb ownership transfer. A missing victim invalidates the grip. Removing the holder from the spawned player list stops the pull. Clients and host need matching network builds.

NPCs retain their guard. Older player guard drills below are historical.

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
