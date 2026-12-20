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

Assisted starts selected. Double-tap Shift in an open lane to roll, then try it toward the back wall from two meters away. Ctrl still steps. Hold both fists and alternate left and right sweeps at the dummy to see the contact count. Sprint or jump before swinging to test the two moving attacks.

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
| F9 | Bring in or dismiss a grumpy NPC |

Wrist speed is relative to the player. Peak covers the current comparison since reset or mode switch. Contact power is the game's pre-reaction hit value, not a force in newtons. Recovery limits repeated damage per arm while preserving movement.

This is an editor-only loopback solo host. The owner drives both arms. The bag, dummy and tuning are local. Existing host rules govern NPCs and spawned props. A second client ends the test, so no late join or profile replication is supported. Stopping Play Mode discards the arena and unsaved adjustments.

**BarCrawl → Test → Combat Playground Check** runs a separate automated session with factory profiles. Look for three heavy bag contacts, running and airborne swings, a clean roll, wall recovery, a three-contact chain and `Combat Playground check passed` in Editor.log and inspect Logs/lab-*.png. Also check the normal First Person Play Test when changing the arm motors.

### Standard checks

| Change | Run under BarCrawl/Test | Inspect |
|---|---|---|
| NPC rules | NPC combat decisions | Explicit pass in Editor.log |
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
