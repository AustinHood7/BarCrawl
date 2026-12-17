# City prop materials

Open **BarCrawl → City → Prop Library** in Unity. The checked-in Library.asset is deliberately empty. Unlisted keys use the current procedural material system. Each key replaces every occurrence of that kit item across themes. A key does not introduce new spawn locations.

## First hand-painted stool

1. Import the FBX and maps under Assets/Art/CityProps/Stool/. Keep the original source outside Assets. Use meters, a floor pivot, identity root rotation and the existing stool footprint. For a replacement with multiple meshes, put the parts under one prefab root.
2. Select the painted base color texture. Choose **Assets → BarCrawl → Create Hand-Painted Material**. This creates a unique matte URP/Lit .mat beside it. Assign the material to the prefab mesh, or use a slot binding below. Already textured URP prefabs need no conversion.
3. In the library add a Props element with key **Interior/Int_Stool** and assign the prefab. Leave the other fields empty. Rebuild with **BarCrawl → City → Preview Cities**. Compare the meeting views. Remove the entry to restore the original stool.
4. To keep the old geometry, leave Prefab empty and add an Overrides element for Leather. Assign a painted .mat and add Chrome to Procedural Slots for the metal base. Check the source UVs before applying a new texture.
5. Record the source and export settings in Production/Assets.csv. Commit prefab, meshes, maps, materials, library and paired .meta files together.

## Resolution and batching

Keys are case-sensitive Resources paths relative to CityProps with no extension. Examples include Interior/Int_Taps, Building/Awning, Street/Crate and Car. Use unique keys. First matching entry wins. A slot is the original Unity material name, stripped of the runtime instance suffix. For **registered** models each slot resolves in this order.

1. Procedural Slots uses the existing city callback. Keep Glass procedural for the building window shader, Paint and TailLight for themed car paint and braking, and signal lamp slots for switching.
2. Overrides maps that prop's slot to a shared .mat.
3. Shared at the top of the library maps slots across registered props. Use distinctive names to avoid collisions.
4. Otherwise the original material and texture references survive.

Static kit pieces merge by placement space and material reference. Reuse one .mat across meshes. Unique material copies add batches. The merged kit uses the existing facade renderer settings including disabled shadow casting. Select Individual for custom renderer settings, LOD, transparency sorting, moving pieces or interactions. Components such as colliders, rigidbodies, behaviours, skinned renderers or unreadable meshes already force separate instances. Keep authored collider meshes simple. Enable Owns Collision on replacements with solid prefab colliders to suppress generated prop collision. Leave it off for trigger-only additions.

Interactive prefabs retain their hierarchy and scripts. This does not grant network authority. Generated scenery runs locally on every peer. Shared pickups must still use the host's PropSpawner and GrabbableProp. Interior/Int_Stool, Street/Crate, Street/TrafficCone and Street/CafeChair may also serve as pickup visuals. Do not add another NetworkObject or physics root inside those visuals. Keep layout decisions independent of decoration.

## Import and verification

New FBXs in Assets/Art/CityProps default to readable for mesh combination. Normal maps ending in _N or _Normal import as normals. _Mask, _Metallic, _Roughness, _AO and _ORM default to linear. These are first-import defaults. Wire optional maps into a compatible shader yourself, including converting roughness to smoothness where applicable. No automatic ORM repacking. The legacy CityProps/Textures tiling settings do not apply here.

Run **BarCrawl → Test → City Prop Materials** in Edit Mode. It swaps in-memory rules temporarily, generates Brooklyn twice and restores the library in a finally block. Inspect the explicit pass log. Check Audit/Capture.ps1 and run Traffic Play Test for gameplay regressions. Test a remote client separately for gameplay changes.

## Before spending generation credits

1. Open Night_Greybox in Edit Mode and Blender. Run ./Production/Check.ps1 from PowerShell 7 at the project root. Verify the intended project and Blender file.
2. Run BarCrawl → Test → Asset Pipeline Preflight. Look for a fresh "Asset pipeline preflight passed" in Unity Console. This runs the material tests first, then imports a copy of the existing stool FBX and a PNG, makes a painted material and prefab, and checks the generated Brooklyn mesh and UVs. Temporary library assignments are restored and the scratch folder is removed.
3. After the first external export, check that specific model in Blender and Unity for scale, pivot, UV seams, texture mapping, collision and performance. Inspect a fresh meeting screenshot and test pickup/drop on host and client before producing a batch. The local fixture cannot test a service export.
