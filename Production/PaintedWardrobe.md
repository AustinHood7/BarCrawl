# Painted wardrobe

Press **C** during a city briefing or on the results screen. **Face / Full outfit** changes framing. The arrows apply immediately. **Done** or C closes the wardrobe. A hat hides hair additions. Changing the hair removes the hat. Returning every slot to Original or None restores the source look.

## Current collection

Frat21, Denim and Bomber use the same choices with separate fittings. The bartender retains his uniform. The quiff and top knot change the crown over existing side hair. The dock beanie and bucket hat replace that crown. Wire frames, shades, a bandana and a chain have separate meshes. Shirt fabric, top and bottom dyes, hair and iris tints use the painted UV atlas. Clothing and faces remain part of each underlying rig. Different jackets, body shapes and eye geometry would require additional modeling.

## Adding parts

1. Keep source rigs in the same bind pose. The gear is defined in metres by `Assets/Editor/PaintedKitBuilder.cs`. Add the choices in identical order on all supported bases. Index zero means no added geometry. Keep existing indices stable for saved looks.
2. From Edit Mode run **BarCrawl → Art → Bake painted wardrobe** with the three source prefabs available. This regenerates region maps and the kits in Assets/Resources/PaintedKit. The builder converts rest-pose vertices into bone-local coordinates. The Frat21 kit records sparse vertex changes to tuck its cap under alternate crowns. Its source mesh must remain readable and retain the same vertex order until rebaked.
3. Run **BarCrawl → Art → Wardrobe portraits**. Compare Logs/ward-*-plain.png, styled, turn, wire, sun, knit, quiff and bun shots. Check the collar, hairline and temples in the animated wardrobe too. Play Solo and look at raised fists before and after switching V. Run the pedestrian test for ragdolls.
4. Keep socket renderers in place before the camera and crowd collect them. Switch meshes and property blocks on those renderers. The first-person arm copies inherit the body's material block.

## Save and replication

PlayerAppearance appends eyes after the original 12 slots. Old saves use the painted eyes. New saves contain 13 values. The owner changes the same saved network variable as the existing wardrobe. Remote watchers and late joiners apply the current values. No gear has a separate network lifetime. Disconnecting removes the avatar and attached parts. Use matching game builds for the new wire format.

Crowd clothing is local and deterministic from the existing per-person spawn seed. It uses a private random stream and does not advance the layout generator. No extra host messages or state are required. The kits are visual only and keep the existing collision, IK and ragdoll ownership.
