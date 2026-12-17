# BarCrawl production audit · 17 December 2026

Direct the first 15 seconds at The Dive. Keep the stylized characters, chunky shapes and neon. Concentrate detail where players stop and look. The streets already communicate different places. The three meeting rooms communicate the same place.

![Three themes from Unity](20261217-034157-574/views.jpg)

Read each row as spawn, a separate regular bar, then the meeting bar interior. The middle column shows a different venue from the other two. These temporary 60° editor cameras are useful for composition. Confirm color, animation, motion and prompts during play. The bartender pose here alone cannot establish a runtime bug.

## Evidence and limits

Unity 6000.2.8f1, URP 17.2, Night_Greybox, Blender 5.3.1, Ryzen 9 9900X, RTX 4070 Ti SUPER, about 31 GiB usable RAM. No evidence here for spending on hardware.

I ran BarCrawl/Test/NPC combat decisions through Assets/Editor/MenuTrigger.cs and verified the pass message in Editor.log. I ran BarCrawl/City/Preview Cities and repeated it through Capture.ps1. The dated folder contains 24 images, a contact sheet, input hashes, revision status and the report. First fresh run below. These timings measure generation only.

| Theme | Seed | Buildings | Bars | Objects | Time |
|---|---:|---:|---:|---:|---:|
| Brooklyn | 12345 | 236 | 7 | 1977 | 394 ms |
| Midtown | 12346 | 336 | 7 | 3593 | 679 ms |
| The Village | 12347 | 273 | 7 | 1853 | 435 ms |

Historical pedestrian logs show recovery of physics and pickup. Traffic reported zero errors. Movement and first-person scripts reached completion. The memory probe still says running host-tour. Those logs cannot establish current gameplay quality or rule out a memory leak.

Scope covered project structure, selected implementation paths, configuration and renders. No clean build, independent client session, frame profile, live sound review or full playthrough. Old city captures were copied to Logs/AuditOriginal before refreshing Logs.

## 1. Protect the game

At intake Git showed 460 untracked files, 18 modifications and 9 deletions. Only 8 of 55 runtime scripts were tracked. HEAD contains SampleScene while working build settings reference the untracked Night_Greybox. All 14 ArtSource files were untracked. A clean clone cannot reproduce the current game. Input hashes cannot recover missing files.

Review the scene replacement, Assets with paired .meta files, Packages including the lock, ProjectSettings and authored Blender/Python sources together. Inspect the five recovery scenes, .blend1 backups, screenshots, empty and host separately. Preserve recovery copies. Check third-party redistribution terms before sharing. Make a private checkpoint and verify Solo in a clean checkout. Avoid blanket staging or cleanup. Save a small checkpoint after each accepted pass. The Unity MCP manifest follows main, so retain the resolved lock and test updates separately.

## 2. Give the assistant a reliable brief

CLAUDE.md contains valuable ownership, input and testing instructions. No project AGENTS.md was present. Reference that guide from a short Codex entry point after reconciling the roadmap. The roadmap locks third person and lists networking as undecided. ThirdPersonCamera.cs defaults to first person and remembers V. ConnectionMenu.cs already uses Relay sessions. Separate current behavior from design goals. Check both views.

Reusable task brief

> Read CLAUDE.md and the relevant GDD section. Record Git state. Define the player-visible goal and who owns each changed state. Capture a baseline. Change one variable. Run the matching BarCrawl menu test and examine its output. Compare the same route before and after, including a negative case. Preserve unrelated work. Report screenshots, measurements and untested cases. Stop expanding scope once acceptance criteria pass.

## 3. Direct the opening scene

Start in Assets/Scripts/World/CityGenerator.cs at BarFront (862) and MeetingBar (950). The room already uses merged Blender furniture, simple collision and patron markers. Front tables depend on room width. More tables alone will miss the view down the middle. CombatFX.cs was the only runtime script I found directly referencing AudioSource or AudioClip. Verify actual ambience before adding systems.

| Pass | Change | Proposed acceptance test |
|---|---|---|
| Approach | Move the lamp out of the DIVE lettering at the regular bar. Give the meeting entrance a warm edge, door frame and distinctive threshold. | A new player points to the entrance within three seconds from the taxi. Check neighboring lots and alternate seeds. |
| Interior | Keep the center clear for a stumbling group. Give Brooklyn a crooked pool league board, worn rail and clustered flyers. Offset the pendant obscuring the menu. | Recognize the room without its name or neon hue. Read the price list from the order point. |
| Motion and audio | Verify bartender idle and gaze in play. Have a patron turn toward a dropped bottle. Blend street noise into muffled music at the doorway. | Record a 15-second walk-in. Recognize the reaction muted and the doorway with eyes closed. No double cue on a client. |
| Variation | Once Brooklyn works, give Midtown a mirrored cocktail shelf and The Village a tiny performance corner. | Blind-test shuffled interiors. Two friends can enter, fall, recover and leave without snagging. |

Approve reference images at gameplay height before detailed modeling. Retain the current stylization. The brick, concrete, plaster and wood floor texture pairs are enough for this experiment.

## 4. Protect co-op and measure performance

CityGenerator depends on fixed System.Random call order across machines. A decorative draw can shift every subsequent choice. Use an independent stable per-lot seed for nonblocking cosmetics. Compare ordered bar IDs, positions, spawn points, collision and pickup IDs before and after. Add a second process that joins, orders once, drops and reclaims a prop, knocks down a pedestrian and disconnects. Verify one outcome per event on both machines. The existing solo host pedestrian test cannot prove replication. Test LAN and Relay separately.

Keep styling independent of layout. CityGenerator spans 1,804 lines, PlayerCombat 1,061 and PedestrianBody 937. Avoid combining broad refactors with visual work. Preserve owner movement and host authority for shared outcomes.

Use Midtown as the first stress case given the object count. Run a 60-second route in a standalone development build at fixed resolution and quality. Warm once, repeat three times. Record median and p95 frame time, main and GPU time, batches, active lights, allocations and memory after rerolls. A provisional 60 fps target allows 16.7 ms per frame. Investigate regressions above 10% across repeated runs. Inspect camera and URP settings before testing 4x MSAA and SMAA independently. Object count alone predicts neither batches nor frame rate.

## 5. Tool decisions

- Local Codex configuration says gpt-6.3-astra with low reasoning. This default cannot establish effort on prior tasks. Try higher effort for diagnosis, network design and review. Keep routine imports cheap. Compare independent proposals on the same baseline and time allowance. Judge blind on readability, identity, comedy and regressions. Record time and usage per accepted result. One pair gives directional evidence only.
- Unity MCP is installed and configured on loopback 8080. No listener or Unity tools were available here. Blender status failed on 9876 despite Blender being open. For direct work start the Unity bridge and connect the Blender add-on, then verify the intended project and scene with read-only calls. Blender's window said Unsaved. Preserve it before loading project files. Generator availability remains unknown. The file bridge already supports trusted local menu requests, one at a time.
- Start with ArtSource/street_props.py, existing Blender files and CityPropImporter. Compare one jukebox made with this kit against a generated mesh only if modeling is slow. Compare cleanup time, in-game silhouette, pivot, scale, collision, materials, rights and runtime cost. Preserve source, export settings and provenance. Defer paid automation until a trial shows value.

## Research

[OpenAI's procedural space game](https://developers.openai.com/blog/how-to-build-games-with-astra) used chosen concept views and Blender geometry, then inspected frame intervals and renderer counters through a difficult transition. Apply both to the taxi-to-counter journey. This is a vendor demonstration in Three.js.

[The Hunting Experiment postmortem](https://ccynzfgm.itch.io/the-hunting-experiment/devlog/1781840/directing-ai-to-build-my-first-game-the-hunting-experiment-postmortem) describes Unreal editor control, scripted tests, human replay and rollback. The author automated concept-to-model generation, rigging and audio separately. Adopt replay and checkpointing first. This is a developer self-report.

[Spjut's CVPR workshop study](https://openaccess.thecvf.com/content/CVPR2025W/CV2/papers/Spjut_A_Generative_AI_Game_Jam_Case_Study_from_October_2024_CVPRW_2025_paper.pdf) documents one developer using multiple assistants to make Plunderwater in Godot over a few days. These examples show feasible workflows. None isolates reasoning effort or token count as the cause of visual quality.

## Repeat the capture

With Night_Greybox open in Unity Edit Mode and no menu request pending, run `./Audit/Capture.ps1` from the repository root in PowerShell. Each run refreshes Logs city previews and archives three themes in a new dated folder. Use -Existing only for already rendered files. Keep the approved contact sheet and report with each milestone. Archive large iteration folders separately. Update the script's lists when themes or views change. Compare columns, then verify from the real player camera.
