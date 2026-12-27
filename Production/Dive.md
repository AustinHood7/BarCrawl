# The Dive

This pass is for Brooklyn’s meeting venue, THE DIVE. The regular crawl destination called DIVE and the other meeting venues keep their layouts. The facade, door and taxi stay put. A 4.5 m rear addition leaves space for a pool table and jukebox. The narrowest fallback lots omit those two large pieces. The counter and order point move back together. The central route stays open.

## Opening spawn

Play Solo and new hosted sessions open in the theme with THE DIVE as its meeting bar, with a fresh layout seed. If that theme is absent, the original random selection applies. City rerolls and later nights keep their existing rules. At The Dive, the first player faces the entrance from the sidewalk 2.45 m outside the facade. The other three slots sit alongside. The taxi remains on the ring road.

The host sends the existing night state and assigns slots through the normal connection and teleport paths. Late joiners claim the lowest free slot and disconnects release it. Movement stays owner-controlled. Dive Review captures the actual opening in Logs/dive-spawn.png before changing seeds.

## Crowd

The city generator creates up to ten pedestrian spots. Groups 200 and 201 are the pool and dancing groups. Groups 110 and 111 pair a seated guest with a standing guest at each front table. The seated pose places hips at chair height and reaches the feet toward the floor. Both guests can brace a hand near the tabletop, and drinks rise to the face on staggered cycles. Group 100 faces the bartender. Dancing, gesturing and sipping use local humanoid bone rotations. The pint is cosmetic. Reactions, fights, ragdolls and the walk home take priority. A few single-mesh outfits repeat in exchange for fewer draws. The pool balls, jukebox and sconces are scenic props.

Both peers must use the same build. City generation uses the synchronized seed and no extra layout random draws. The host resolves purchases and crowd reactions through existing systems. Local animation phases and pint poses are cosmetic. Late joiners regenerate the same spots, models and IDs from the existing city state. No new RPC, spawned network object or disconnect cleanup is needed. Room props, lights and patrons belong to the generated hierarchy and are discarded on reroll.

## Fixtures

The Dive keeps the three red Meshy stools and adds metal foot rings. A walnut counter, taps, bottle shelves, lamps, panelling, harbor print and paired entry doors share the city material batches. The leaves stay propped open beyond the 1.8 m path. They and the trim are decorative, with no hinge simulation or new network state. The counter, shelves and stools retain their gameplay collision proxies.

Edit ArtSource/Dive/build.py and run `blender --background --factory-startup --python ArtSource/Dive/build.py` from the repository root with Blender 5.3. This rewrites Dive.blend, the triangle report, twelve Int_Dive FBXs and the 512 px Tex_DiveWalnut texture. Keep the meshes readable and preserve the slot names in report.txt for DiveFinish. The walnut texture uses its own grain even in flat colour mode.

### Wear and storytelling

Keep high-contrast detail in small groups. The ordering position has a scratched heart, an unfinished beer and a used ashtray. The kick plates show shoe marks. Taped gig and pool posters have missing tear-off tabs. Only the pool-side table has cards and bottles. Its top sits 0.775 m above its base. The opposite table and centre aisle stay clear.

These are static, non-interactive details with no per-frame scripts, extra lights, new textures or network messages. Placement uses existing local coordinates and the same lot dimensions on every peer. To rebuild just the five affected FBXs and the source scene, append `-- --wear-only` to the Blender command above.

## Ordering from the shelf

At The Dive counter, center a drink or its price plaque in the camera to highlight it and raise your pointing hand. Left-click or press the left trigger to buy. Grab the mouse with Tab if the briefing cursor is open. The shelf reads the same prices as the other bars.

Aim, highlighting and pointing are local. The host still checks distance, phase and cash via the existing meeting-venue purchase request, then replicates the purchase as before. The shelf is rebuilt with the city, including for late joiners. It holds no shared selection or disconnect state.

## What fills the room

`ArtSource/PaintedWorld/dive.py` builds 38 painted models (`Int_P*`), and `CityGenerator.FillDive` places them. The other two meeting bars use the same function with a shorter layout. Behind the bartender are two bottle shelves, a mirror and a light strip under the four selectable drinks. Wall pieces go through `Hang`, which skips a piece when a sconce, print or earlier piece already holds that stretch of wall. The pool table, jukebox, booths, pinball machine, barrel tables, kegs and crates have simple colliders. Everything else is visual. Placement uses fixed offsets, so all peers and late joiners build the same room, and nothing is synced.

Keep the counter clear in front of the order point, and keep the drinks and price plaques unobstructed. The Traffic Play Test renders fixed views as Logs/dive-0 to dive-5.

## Review

With saved Night_Greybox open in Edit Mode, run **BarCrawl → Test → Dive Review**. This starts a local solo host, loads Brooklyn 12345, checks first- and third-person views, tests the door-to-counter navigation path and orders one beer, then rerolls Brooklyn 7654. Check Editor.log for DiveReview, PathComplete, one completed order and the final completion line. Look at Logs/dive-*.png for sightlines and compare the two dance frames. Inspect dive-door from the sidewalk, dive-approach from inside the entrance and dive-close for counter details. Check dive-league and dive-blues for table and poster clearance. Run the Pedestrian Play Test separately.

The review collects four seconds of unscaled frame deltas per view after settling, plus editor batches and triangles. These are smoke checks. Editor activity, frame pacing and the changing street crowd introduce noise. For release profiling use the longer development build routes in the studio guide. Seven interior lights and a warm threshold light are shadowless and share the city budget. Each furnished front table has a short-range amber light in the same budget. Decorative bulbs use emission. The room is roofed, so patrons skip outdoor shadow casting. Pose updates skip invisible or busy characters.
