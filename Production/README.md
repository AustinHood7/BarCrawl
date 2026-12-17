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
