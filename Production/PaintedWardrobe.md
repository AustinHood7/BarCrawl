# Painted wardrobe

Press **C** during a city briefing or on the results screen. **Face / Full outfit** changes framing. The arrows save immediately. **Done** or C closes the wardrobe. Hats use the cropped scalp. Changing the hair removes the hat. The first entry of every row returns that feature to its native state.

## Character lab

In Edit Mode choose **BarCrawl → Art → Character lab**. Stop Play Mode to return to the previous scene. All controls operate on a local preview. No player saves, network state, late join or disconnect logic are involved. Denim, Bomber and Regular need their corresponding NPC prefabs in Assets/Resources/NPC.

Garment indices are relative to the selected model. Use the named selectors to compare a specific cut. Pause and scrub a pose, then change lighting or framing and orbit around the seam. **Ragdoll** applies a sideways shove using the game physics and an invisible floor. **Stand up** rebuilds the pose. Shuffle starts at seed 12345.

For the nape check use Frat21, Bouncer, Square jaw, Quiff and Denim shirt. Choose Drunk Walk, pause at 32%, select Face and orbit roughly 65 degrees left. Inspect behind both ears and the collar again from the opposite side. Repeat with Denim, Bomber and Regular.

## Current collection

The default player body and most of the crowd are now the new cast (Jock, Curls, Varsity; see `ArtSource/NewCast/SOURCES.txt`). They wear what they were sculpted in and are not part of this collection yet: on them the wardrobe shows skin, hair, top and bottom colour only. Everything below applies to Frat21, Denim, Bomber and Regular, and to the new bodies once they are refitted.

Frat21, Denim, Bomber and Regular retain their own skeletons, hands and default heads. Each can wear all four shirts, legwear sets and shoes independently. Shirt fabric and dyes are separate from the shirt cut. Each head offers all nine cuts. The four original styles are the backward cap, waves, high fade and receding. The additional styles are quiff, knot, buzz, mohawk and curls. The backward cap is part of its hairstyle. Wire frames, shades, a bandana and a chain are bone attachments. The bartender retains his uniform.

The stocky, wiry and bouncer builds are Blender shape keys on the upper and lower body meshes. Square, hollow and crooked face shapes act on Skin and Original. These variations reuse the original limb lengths and animations. The wardrobe does not change the player's underlying avatar. The pieces meet at fitted openings. The shirt includes the arms to the wrists, legwear includes the exposed legs to the ankles, and shoes include the feet. There is no separate undressed body.

## Facial details

Facial hair, stubble and marks are independent. Choose Original, moustache, goatee or short beard. Stubble adds shadow or rough growth. The marks selector offers freckles, a cheek scar, a black eye or blemishes. These cosmetic choices do not track damage. Original preserves any facial hair in the source paint. Hair dye also colours the beard.

PaintedKitBuilder bakes the FaceRegions maps from each source rig in its rest pose. The shader uses the map to position the details on the skin and follow the facial shape keys. Rebuild paint maps after changing the source UVs. Wardrobe portraits writes detail0 through detail4 and angle0 through angle4 for inspection. Use the lab's Face view with Drunk Walk to inspect the collar and hairline in motion.

## The Regular

In Character lab choose Regular to see his mechanic shirt, patched jeans and work boots. On the previous bodies the new garments are option 3 and receding hair is option 8. Existing saved indices keep their meaning. The player still starts as Frat21.

The three approved concept views and textured Meshy GLB are in ArtSource/Regular. Run rig.py in background Blender from the project root to regenerate Regular.blend and the source FBX before tailoring. This overwrites the rig. Keep the Unity Humanoid settings and run BarCrawl / Art / Build Regular before baking the wardrobe. Height including hair is approximately 1.815 m.

A separate hash of each pedestrian seed picks Regular below 0.2. Two thirds of his outfit rolls keep his signature clothes and hair. No new replicated fields or network objects are needed.

## Editing in Blender 5.3

1. Open the corresponding `ArtSource/Wardrobe/*Fits.blend`. Only the native set is visible initially. Toggle the alternatives in the Outliner. Keep Skin enabled. Show one hair mesh (Original, Borrowed plus a donor number, Crop, Knot, Hawk, Quiff or Curls), one Top, one Bottom and one Shoes mesh. Suffixes 0, 1, 2 and 3 designate the rugby, denim, varsity and mechanic outfits across all files.
2. Work on the Basis and check the other keys at weight 1 individually. Keep the cut boundaries, armature rest pose, vertex groups, object names and key order. Set all non-Basis keys back to zero before saving. The scene retains the source's normalized units. Unity import scales are 1, 1.7758445, 1.9868671 and 1 respectively. The final dimensions are in metres.
3. Run `blender -b --factory-startup --python-exit-code 1 --python ArtSource/Wardrobe/export_fits.py -- --verify-only`. Check Logs/verify-fits.txt. Omit the final `-- --verify-only` to export all four files including hidden options. This does not write to the Blender scenes.
4. Only to recreate the procedural sources from scratch, run `ArtSource/Wardrobe/tailor.py` using the same Blender background flags. **This replaces all four Fits files and FBXs**, including manual sculpt edits. It reads the original Frat21 and NightPeople Blender files plus Regular.blend. The latter are local source dependencies. The fitted scenes can be re-exported independently. Preserve custom edits before regenerating.

## Unity

Retain the FBX metadata in Assets/Resources/Fitted. Import readable meshes with blend shapes, no materials or animation. The bone array must match the original prefab. PaintedOutfit shares mesh assets, uses five skinned renderers per dressed character and sets the same torso shape on both garments. FirstPersonBody extracts only the hands and sleeves and rebuilds when the shirt changes. Profile large crowds before raising population limits.

The original painted UVs are retained. UVs two tiles to the right mark exposed skin on a transferred garment for colour balancing. Negative U on hair selects a faceted pigment. The three Borrowed meshes per head combine a fitted crop and the donor's painted locks. Their Blender material preview omits the Unity shader's UV-based colour corrections. **BarCrawl → Art → Bake painted wardrobe** rebuilds paint masks and accessories from the original prefabs. It does not export Blender clothing. **BarCrawl → Art → Wardrobe portraits** renders the native and changed sets plus profile and back views under Logs. Inspect the collar, hairline, wrists, waistband and ankles. Run the pedestrian and first-person tests, then change shirts in Solo and toggle V with raised fists.

## Save and replication

The 18-slot PlayerAppearance format appends beard, stubble and marks to the 15-slot layout. Old 12-, 13- and 15-slot saves load with missing options set to zero. The player owner writes the replicated appearance. Remote players and late joiners apply its current value. Disconnect removes the avatar and its parts. Use matching builds for the wire format.

Crowd appearance is local and deterministic from the existing per-person spawn seed with a private random stream. It does not advance the city layout generator. The changes are visual only. Existing movement, collision, IK, ragdoll and host authority remain unchanged.
