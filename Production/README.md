# BarCrawl studio guide

## Start a session

Open Night_Greybox in Unity 6000.2.8f1, leave Play Mode, open Blender, and run these from the repository root in PowerShell 7.

~~~powershell
git status -sb
./Production/Check.ps1
./Audit/Capture.ps1
~~~

Check makes a live read-only Unity MCP scene request and queries the Blender add-on. Verify the actual file before Blender edits. The startup cube scene is a scratch space. Capture uses the file bridge even without MCP and refreshes Logs. View the dated sheet in Audit. Render comparisons use Brooklyn 12345, Midtown 12346 and The Village 12347. Rows are themes, columns are spawn, regular bar, meeting interior. These temporary cameras do not reproduce the player camera or HUD.

### Recover a connection

- Unity uses local HTTP at 127.0.0.1 port 8080. Allow a minute for first startup. If stopped, use BarCrawl → Tools → Enable Local Unity MCP in Edit Mode. This resets Unity editor-wide MCP preferences to local HTTP with auto-start and requests a script reload. Disable auto-start in the package settings when unwanted. Confirm the scene in Check before modifying anything. If Codex has stale tools, reconnect its MCP client or open a fresh session after startup.
- Blender uses localhost port 9876. In the 3D View press N, open MCP for Blender and connect. On this Windows installation, when Blender is closed, launching blender-launcher.exe --addons blender_mcp loads the installed add-on. Only one instance should own the port. Save work before changing add-on versions. The checked version 2.3 handles basic operations but reports an update available.
- For a Unity menu fallback, create Temp/BarCrawl.run with one exact menu path using New-Item -ItemType File -Value. Never overwrite a pending request. Confirm fresh output in Logs or the Unity editor log. Use only locally trusted commands.

## Evidence by task

### Combat playground

With Night_Greybox open in Unity, press Play and click **Combat Playground** beside **Play Solo**. Wait for the hanging red bag and mode label. Play Solo takes you to the regular city where the training switches are inactive. To leave either session, stop Play Mode. The alternative shortcut from Edit Mode is **BarCrawl → Test → Combat Playground** with only the saved Night_Greybox scene open.

Assisted starts selected. Double-tap Shift while moving sideways to dash, then try it toward the wall from a meter away. Check both views stay upright. Ctrl still steps. Hold both fists and alternate left and right sweeps at the dummy to see the contact count. Sprint or jump before swinging to test the two moving attacks.

**Superman punch** — Hold one fist, draw up and out toward that shoulder, then jump. You can also draw during the jump. When the playground shows Superman, whip down and slightly inward while keeping the button held. Start about one stride from the dummy. A horizontal aerial swing remains a normal jumping punch. Missing a committed Superman punch carries you forward under the same balance rules as a charged windup. At 85% drunk and above, a miss triggers a forward ragdoll unless fall grace is active. A registered contact consumes the attempt without a miss penalty. The owner resolves each miss once using the original launch direction and the existing replicated fall and balance state. Camera V switches between the local view (cocked knuckles framed at the edge) and full body.

A takeoff grants one forward burst across both hands. The owner drives the rigidbody and wrist. The burst adds up to 3.8 m/s along aim, stops adding at sprint speed plus 1.5 m/s, and cuts upward speed to at most 0.6 m/s. Standard recovery and physical contact checks still apply. Existing movement, fist pose and hit messages carry the outcome with unchanged host and victim authority. No new replicated data or late join replay is needed. The transient jump state clears on landing, fall, teleport or player removal. Combat Playground Check exercises right and left against the fixed dummy and captures Logs/superman-*.png.

**Circular windup** works in the city and all three playground modes. Hold one fist and draw smooth circles with the mouse or right stick, about half the hand's available range. Either direction works. Watch Windup in the playground, then sweep through the target while still holding. Allow room to wind up since touching a target with a live swing uses the boost. Changing hands, raising both fists or grabbing cancels it.

The whole arm winds around the shoulder. The tangent of the hand path controls the angle, so keep circling to keep it moving. The fist goes behind the first-person camera on the backswing. The playground check measures front and rear reach plus vertical travel and saves four side views in Logs/lab-profile0.png through lab-profile3.png. The existing fist position drives remote IK. No additional network state is needed. To test a miss, stand in an open lane and reach 100% windup. Immediately sweep the raised hand in a brisk straight line. A committed miss within the 0.75 s full-charge window carries the owner forward once, even if they lower the fist during follow-through. Continuing the circle, letting charge expire, and connecting with the target should all avoid the penalty. Try Tab at 0%, 60% and 95% drunk. Expect a step, a stagger and a hard ragdoll respectively. The hard fall threshold is 85% and respects fall grace. Below that threshold balance and existing lean determine recovery. Owner movement, lean and fall flags use normal replication and late join snapshots. There is no separate miss RPC or persistent state on disconnect.

The owner measures signed turns of hand travel. Charge starts beyond 210 degrees, tops out at 690 and fades after 0.36 seconds without turning. The loop temporarily adds 24% to the motor response frequency while the arm circles. Full charge raises the throw response frequency by 24% and multiplies impact by 1.38 before normal hit resolution. Reach and per-arm recovery stay fixed. The charge is local and transient. Existing pose and hit messages carry the results with unchanged victim and host authority. Late joiners need no input history and disconnect discards the charge.

Hold RMB, draw right, pause, sweep left. Try stopping halfway and reversing, then repeat against the fixed dummy on the left. Use R to grab the loose props on the right. Keep the same distance and drunkenness when comparing modes.

| Key | Effect |
|---|---|
| 1 / 2 / 3 | Focus the Game view and use the number row, numpad or the buttons under Tab. Manual (gold) uses the standard grip. Momentum (blue) adds weight, shoulder travel and torso twist. Assisted (pink) guides elbow bend and reach through the middle of your drag. All three follow your input continuously. The label shows the current mass. Use Mode defaults for each profile to clear previously saved settings. |
| Tab | Pause and tune the selected mode, then resume. Edits survive mode switches. Save mode stores that profile in local EditorPrefs. Mode defaults clears its saved profile. Drunkenness and display options are session-wide. |
| V / R3 | Switch camera using the usual persistent preference |
| F6 / F7 | Toggle 30% speed or wrist trail |
| F8 | Return to the bag, replace props, stop sparring and clear readings |
| F9 | Start or end a fight with a grumpy NPC. Wait for their first attack, then backstep and hit during recovery. |

Wrist speed is relative to the player. Peak covers the current comparison since reset or mode switch. Contact power is the game's pre-reaction hit value, not a force in newtons. Recovery limits repeated damage per arm while preserving movement.

This is an editor-only loopback solo host. The owner drives both arms. The bag, dummy and tuning are local. Existing host rules govern NPCs and spawned props. A second client ends the test, so no late join or profile replication is supported. Stopping Play Mode discards the arena and unsaved adjustments.

**BarCrawl → Test → Combat Playground Check** runs a separate automated session with factory profiles. Look for three heavy bag contacts, running and airborne swings, a 1.8 m forward dash, side, reverse and diagonal dashes, a sober wall stop, a three-contact chain and `Combat Playground check passed` in Editor.log and inspect Logs/dash-*.png and Logs/lab-*.png. Also check the normal First Person Play Test when changing the arm motors.

**Combat Playground Hit Rate** repeats eight alternating three-punch combinations and six charged swings. Compare contacts and complete chains across runs. On a missed hook, `nearest` gives the smallest sampled wrist distance to the dummy in metres and `live` measures it while the punch could score. The same first hook must miss when played slowly or from a metre farther away.

### City clearances

Run **BarCrawl / Test / City Clearances** in Edit Mode. Inspect `Logs/CityClearances.txt` for spawn capsule collisions, building incursions into bar entrances or the meeting aisle, and rail clearance and reversal checks across eight seeds per theme. The test generates one temporary city at a time without rendering. **Dive Review** also watches a live train stop and reverse on Brooklyn 12345. Inspect `Logs/rail-stop.png` and look for `DiveReview train reversal passed`. Use **Memory Soak Test** after changing generation or cleanup.

**Street Review** runs a solo host in Night_Greybox. Check `Logs/StreetReview.txt` for moving car clearance, crowd and loose prop contacts, and fleet displacement. Check `Logs/street-0-8.png` and `Logs/street-0-28.png` for first and third person, then repeat with prefixes 1 and 2 for the other districts. City Clearances also sweeps doors and alley passages and tests street and park colliders for penetrations deeper than 1.5 cm.

**Build Four Player Check** creates a Windows development build in `Logs/SpawnCheck`. Then run `pwsh -File Production/TestFourPlayers.ps1`. This starts a host and three staggered clients on loopback port 27652. Each process checks four simultaneous slots at join and across three rerolls. Each round must report mask 15 on all four peers. Check the dated peer logs for player IDs, positions and seeds. The test entry point is compiled only with BARCRAWL_SPAWN_CHECK.

The host allocates the lowest available slot and releases it on disconnect. The host confirms the assigned slot on connection, even during a run. The owner waits for the corresponding city seed before teleporting, clears the pending landing speed and snaps the replicated transform. Late joiners use the same approval path. Static scenery and crowd reservations are reconstructed from the layout on each peer. Walkers steer locally. The host waits for the crowd before placing networked props, which replicate to late joiners and remain in the city if a player leaves. A new layout replaces the reservations.

Preview generators own temporary city geometry. Always clear them in a finally block, including after failed renders. If a recovery scene contains an extra root named `City (Brooklyn, seed 24680)`, it can be an old UI preview. Keep the saved Night_Greybox scene separate from recovery copies.

### Street encounters

Run **BarCrawl / Test / Street Encounters** in Night_Greybox. Check the route counts in Editor.log and inspect Logs/encounter-0-Food.png through encounter-2-Rivals.png. Verify each seed reaches the 75% proximity target, offers resolve only once, the rival warning precedes pursuit and earnings stay unchanged. Inspect the Dice and Vending result frames. The three seeds exercise both prizes and a bust plus both can mixes and a knockdown using editor-only rolls. Check the $5 bet and $4 can reject insufficient funds. Require “Encounters review complete” and no Console errors.

Check the Chaos tab under the clock in first and third person. Seed 12346 advances 400 real seconds then adds trouble. Verify the log shows level 5 with two extra stops, the $28 jackpot prompt, double traits and four rivals. Seed 12347 should start quiet again. Check for at least two compassStops per seed. Follow the compass through quota and home in both views and record actual stops seen and time to bank. Crawl Rewards checks closing at 720 seconds and sunrise at 900 seconds on night two.

The host replicates the run start time, chaos and street stops. Late joiners use that same start time with the scene durations and receive current claims. Disconnects never reset the clock or restore a stop. Verify the last call marker at 80% on both clients and check that everyone returning early still ends the run.

For loopback, build **BarCrawl / Test / Build Four Player Check**. Run the resulting Check.exe with -batchmode -nographics -spawnHost -encounters, then start a second instance with -batchmode -nographics -spawnClient -encounters after the host logs “EncounterCheck claimed=True”. Give each a separate -logFile path. Check both pass lines, identical stop positions, late-join availability, range rejection, duplicate requests, matching die faces, shared chaos of at least 43 and disconnect persistence. Add -fighters to both processes to have the guest start a rival fight. Check both logs for stagger=True and the host for disengaged=True after the guest leaves.

### Weapons

For the bat, press 3 near the orange stand. Tap either fist button for a quick swing or hold and drag toward the opposite side. Compare stopping short, touching slowly and whipping through a target. The Weapons test checks that the raised tip stays in each camera view and logs `Weapons drag` for both directions. Expect zero motion on a slow push and opposite horizontal velocities on the two fast passes. Review Logs/bat-draw-0.png and bat-impact-0.png, then the corresponding -1 files for third person. Combat Playground Check also measures a 1.35 m backstep and a sparring partner missing a committed attack.

For a handoff check, build **BarCrawl / Test / Build Four Player Check**. Run Check.exe with `-batchmode -nographics -spawnHost -bat`, then start a second copy with `-batchmode -nographics -spawnClient -bat` when the host prints `BatCheck ready`. Use separate log files. Check both pass lines, the guest seeing the equipped bat on join, the host measuring the guest's strike on a rigidbody and the host recovering one bat on disconnect.

Run **BarCrawl / Test / Weapons** from the saved Night_Greybox scene. Check Logs/weapons-start.png and Logs/weapons-alternate.png for the two pickups. Inspect Logs/weapon-Bat-0.png through weapon-Pistol-1.png in first and third person. Verify the eight wall and open-target logs, re-equipping without refilling, empty trigger, Fireball shared cooldown and reset. Inspect Logs/ammo-box.png, ammo-reload.png and ammo-locker.png. Compare Logs/reload-first-23.png through reload-first-91.png and the corresponding reload-third frames. Check the left hand pulls the old magazine clear, lowers it and seats the brass-topped spare. Verify delayed reload, partial top-up, reserve handoff, home storage, saved 5 + 6 loadout and loss on a failed run using the temporary test profile. Require “Weapons review complete” and no Console errors. In a two-client session race for a pickup, join with a half-empty pistol in play, disconnect the holder, and check only one copy drops. Check shelf ordering and menu 3 while armed, friendly knockback and bystander reactions.

### Crawl rewards

Run **BarCrawl / Test / Crawl Rewards** on saved Night_Greybox. The solo host uses Brooklyn seed 7654 with profile writes disabled. Check Logs/reward-menu-0.png through reward-menu-2.png, reward-run-2.png, reward-home.png and reward-loss.png. Expect three orders earning $50, $100 and $125. Check the dashboard, duplicate rejection, discovery, Water clearing, actual home trigger, $10 next-wallet bonus and second-night $50 loss at simulated sunrise. Editor.log should include 3 m vs 6 m dashes, a Stout rebound near 8 m/s and “Rewards complete bank=275 bonus=5 forfeited=50”. The logged $5 is the personal bonus. Verify Console errors separately. For multiplayer, bank one player early, disconnect them and check the crew keeps secured cash. Disconnect a player outside to check their carried cash disappears.

### Drink checks

Run **BarCrawl / Test / Dive Review** on the saved Night_Greybox scene. Inspect `Logs/drinks-point-0.png` and `drinks-point-1.png` for shelf visibility in both views. The review drives the order and punch inputs together through PlayerInputReader, checks one sale without punching, then checks the four shelf purchases and rejects an off-menu order on the solo host. Inspect Editor.log for shelf selection, cash, water dilution and move errors. Expect `DiveReview completed orders=1`, `DiveReview checked shelf and nine mixes` and `DiveReview complete`. Inspect the mixed build in `Logs/drinks-mix.png`. Movement Play Test also compares sprint speed and jump height at equal sobriety with and without the Wired and Loose mix.

Point at any drink and press LMB or LT. Check [the drink table](../Assets/Docs/GDD.md#6-substances) for recipes, unlocks and multiplayer behavior. Check the four bottles in both camera modes. Compare the four choices at two crawl bars. Inspect Logs/drinks-vendor.png and the move velocities in Editor.log. Inspect Logs/fireball-0.png and Logs/fireball-1.png. In each view, check that a wall stops Fireball and the open target moves, then verify the cooldown rejects another cast. Press F / B after ordering Fireball to shoot. After jumping, press Dodge for Tequila or Stout, tap Jump again for Lager or hold Jump to glide with Champagne. The review also measures Espresso Martini’s second air jump, IPA’s next bounce, Margarita’s slide, Long Island’s horizontal speed and Absinthe’s climb. Check Water removes the move. On a second client, check social bonuses inside and outside five metres, late join with an active mix, player collisions during rolls, and removal of the aura on disconnect.

### Standard checks

| Change | Run under BarCrawl/Test | Inspect |
|---|---|---|
| NPC rules | NPC combat decisions, NPC Weapon Play Test, Street Encounters | Check the decisions pass in Editor.log, armed contact, pickup, a blocked repeat high punch and a three-hit knockdown in Logs/pedestrian_test.txt, then the rival trade and recovery punish in Editor.log. |
| Movement | Movement Play Test | Logs/movement_test.txt, fall, recovery, control |
| Hands or camera | First Person Play Test | Logs/fp_test.txt, fp_idle and fp_third images, clipping and view switch |
| Pedestrians | Pedestrian Play Test | Logs/pedestrian_test.txt, shove, pickup after knockdown |
| Traffic | Traffic Play Test | Logs/traffic_test.txt, errors, collisions and recovery |
| World art | BarCrawl/City/Preview Cities via Capture | Fixed images and 15 seconds from a real player's perspective |

Save work before Play Mode tests. Record times and look for fresh errors. For network changes run a second client, join late, order once, drop and recover a prop, disconnect, then check for duplicate events or divergent state. Compare spawn and ordered bar IDs and positions across both machines. Repeat via Relay for transport changes. A solo host covers only one side.

## Proposed performance targets

Run Midtown 12346 in a development build at 1920×1080 with the same quality, hardware and VSync state. Warm up once and record three 60-second routes. Aim for 60 fps with p95 frame time at or below 16.7 ms. Investigate repeatable regressions over 10%. Record CPU main thread, GPU, batches, triangles, allocations and memory after five rerolls. Compare against that machine's baseline. Do not infer fps from generation time.

## Close a pass

Use [the review template](Review.md). Compare captures without version labels first. Check a different seed, then review gameplay. Keep approved evidence with the milestone. Daily capture folders are ignored to avoid accumulating large binaries. Explicitly stage selected approved images with git add -f, along with source, paired .meta files and project settings as applicable. Inspect staged changes before committing. Keep local checkpoints small. For rollback preserve ongoing work and revert the specific commit on a clean branch.

## First assignment

Polish The Dive arrival from taxi through first order. Use the [art bible](ArtBible.md) and [reference board](../References/index.html). First pass touches doorway silhouette and lighting only. Preserve navigation, interaction, RNG and network behavior. Compare the entrance from both player views. Confirm the regular DIVE sign is a separate location before moving any lamp. Defer additional venues until the entrance passes.

For textured imports, shared slots and interactive prefab setup, see [City prop materials](CityProps.md).
