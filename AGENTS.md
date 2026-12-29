# BarCrawl working agreement

Start with [production](Production/README.md), then consult [architecture](CLAUDE.md) and the relevant [game rules](Assets/Docs/GDD.md). The roadmap holds current status and build order. Code and serialized settings establish what runs today. Flag conflicts with intended design. Default view is first person, V / R3 switches and persists. Review both.

1. Inspect git status and identify unrelated edits. State one player-visible outcome and how to check it. For risky work establish a recoverable baseline first. Preserve the user's work. Keep commits focused and local unless asked to publish.
2. For visual work open [the board](References/index.html) and [art bible](Production/ArtBible.md). Pick a reference, camera, seed, silhouette and value target. Capture before. Change one visual variable at a time. Check the same camera and a second seed or angle. Keep the strongest result.
3. Use Assets/Scenes/Night_Greybox.unity. Run ./Production/Check.ps1 in PowerShell 7 before live editor work. Verify the project and .blend before editing. Never replace an unsaved scene. Use Assets/Editor/MenuTrigger.cs if Unity MCP is unavailable. Avoid overlapping menu jobs.
4. Route player input through PlayerInputReader. Owners simulate their movement. The host owns shared outcomes. Document authority, replication, late join and disconnect behavior for changed state. Keep the seeded city RNG call order stable. Derive cosmetic choices independently from stable lot IDs. Keep merged kit meshes readable and preserve material slot names.
5. Run the relevant checks in Production/README.md. Inspect output, screenshots and Console. For visual work report a before/after pair, strongest remaining defect and any untested behavior. A menu trigger or compile alone does not prove gameplay. Update docs when decisions change.

Use high reasoning for design, networking and review. Keep routine edits small. No need to spend a full art pass on documentation or isolated code fixes. New assets need source, rights, scale, pivot, collision, materials and import notes in Production/Assets.csv.
