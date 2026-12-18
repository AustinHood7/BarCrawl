# BarCrawl — Game Design Document

_Working title: Drunken Journey Home · Last updated: 2026-12-13_

This is the **what the game is and why** document. For build order, milestones and status, see [ROADMAP.md](ROADMAP.md).

---

## 1. Pitch

**BarCrawl** is a first/third-person, physics-driven co-op party game for 1–4 players. Each night the crew is dropped into a procedurally generated city with its own theme, and has to hit as many bars as it can before last call. Every drink makes you drunker and harder to steer. Then everyone has to stumble home before sunrise: dodging cops, brawling, and dragging unconscious friends across the finish line. At home, you finish your bedtime routine, get scored, and carry buffs and scars into the next night of the crawl.

Think of the structure of Lethal Company or R.E.P.O. (a new generated map each night, a quota that rises, get back before time runs out), but the "loot" is drinks and the hazard is your own legs.

- **Engine:** Unity 6 (URP), C#
- **Platform target:** PC / Steam
- **Players:** 1–4 online co-op (solo supported)
- **Camera:** first person by default, optional over-the-shoulder view (V / R3, remembered)

---

## 2. Locked decisions

| Decision | Choice | Why / consequence |
|---|---|---|
| Camera | First person by default with a third-person option, separate camera rig | The visible drunk body carries the comedy; the camera stays mild so nobody gets motion sick. |
| Players | 1–4 online co-op is the core experience | Every system must answer "who owns this, and how is it synced?" Solo must still work. |
| Health | HP is separate from balance | Balance = short-term staggers and knockdowns. HP = damage over the whole night. |
| Unconscious | HP 0 = unconscious, not dead | Teammates can drag or carry you to the finish. |
| Fail state | Arrest, team wipe or blackout ends the night with a funny **scar** | Never a game over. "Scars tell a story, they don't block progress." |

---

## 3. Game loop

Each **Crawl** = several nights that escalate in difficulty and reward. Each **Night** happens in a new generated city and has 4 phases:

1. **Briefing** — tonight's city (theme), its bars and the **bar quota**. The taxi drops the crew at the **meeting bar**, a walk-in bar with a bartender: grab a drink (pregame) while the host gets everyone ready. Its drinks never count for the quota.
2. **Run (the crawl)** — the clock starts at 22:00.
   - **Hit bars.** Stand in a bar's doorway and order from the menu (Beer $5, Shot $4, Cocktail $9, Water $2). Each player starts the night with cash (base + more for a bigger quota), so money is a second budget next to your legs. Each player can have one alcoholic drink per bar; a bar counts towards the crew's quota once anyone has drunk there. Water sobers you up a little.
   - **Last call (02:00).** Bars close. Now it's about getting home.
   - **Sunrise (05:00).** Anyone not home by then "watched the sunrise" (scar) and the night ends.
   - Drunk movement is the core skill, and it gets harder with every bar: the early bars are easy to reach, the last ones are a stagger. Police, NPCs, hazards and events fire along the way.
3. **Home** — finish the nightly routine (brush teeth, find bed, set alarm). Harder when more intoxicated, worth more.
4. **Score** — bars hit vs quota, drinks per player, who made it home; carry-forwards generated, next city previewed.

### Bar quota
- Every night has a minimum number of bars for the crew (currently 3, 4, 5, 6, 8 over nights 1–5). There are always a few more bars in town than the quota, so the crew chooses which to skip.
- Missing the quota gives the crew a scar ("Lightweight") and the crawl goes on: **never a game over**. Extra bars add score.
- The tension is greed vs. getting home: one more bar means you're drunker and further from home when last call hits.

Carry-forwards persist within a crawl as **buffs** (helpful) and **scars** (comedic consequences that add flavor, not walls).

### Cities (themes)
Each night is a different generated city, like Lethal Company's moons. A theme (`CityTheme` asset) sets the look and the rules of the layout: building heights and palette, lamp and neon colours, fog, how many parks and back alleys, parked cars, and the bar names. Later, themes also choose hazards, NPCs and bar specialties.

| Theme | Feel |
|---|---|
| **Neon Downtown** | Tall towers, wet asphalt, a neon sign on every door, lots of alleys. |
| **Old Harbour** | Low brick pubs, thick fog, warm lamps. |
| **College Town** | Low houses, more parks (the quad), cool white street lights. |
| _Ideas_ | Ski village (ice), Vegas strip, festival grounds, old town with canals, suburbia. |

**Layout:** a grid of blocks (4×4, roughly 175 m across) inside a ring road, closed in by boundary buildings. Blocks are rows of buildings (some split by a back alley) or a park. Bars are spread across the frontages; home is on the far side from the taxi drop-off. The host picks a seed and a theme; every client builds the same city from them.

---

## 4. Drunk movement (the core mechanic)

Drunkenness is a single 0–1 value per player (sobriety, inverted). It doesn't take control away; it gives your control **momentum and wobble**.

- **One rule: your lean is momentum you didn't choose.** Your balance is a single lean (`DrunkPhysics`), and it's the only thing that moves you on its own. While you steer, you always go where you steer, but bent: the lean curves your path toward the side you're leaning and speeds you up or slows you (never to a stall). It distorts your movement and never fights it. Stand still and it shuffles you around on the spot. Everything that throws you feeds the lean and nothing else: smooth drunk nudges (stronger the drunker you are), your own momentum (stop hard and you pitch forward, turn hard and you lean out) and hits. No random foot stumbles, no rotated steering, no hidden speed changes.
- **Push against the lean.** While you're moving, a lean past a small dead zone keeps growing and curves your path harder, so you have to correct it: steer a little against the lean to straighten out and stand back up. Straight against is a full correction, diagonal partial, sideways nothing. Steering with it is fast, but you keep lurching.
- **Standing still.** Let go of the stick and you sway and shuffle around the spot you stopped on. You never wander off into a wall by yourself.
- **Stagger and falls.** On your own you never go down. Staggers (past ~70% lean) and falls (100%) only come from impacts: getting hit, or running into something big at speed. A stagger wears off; fall and you play a fall, lie there, and get back up.
- **Momentum and the run-up.** Running is never the hard part: sprint in a straight line and you keep getting faster (more so the drunker you are), great for fleeing or chasing. The faster you go, the less grip you have, so the challenge is stopping, turning and not letting the sway carry you into a wall, a car or a lamp post at full tilt. Pulling back on the stick stops you faster than letting go. Drunk = lower acceleration and braking overall; turns lag and overshoot.
- **Readable.** Every drunk effect shows on the body before it moves you, and every one can be corrected with the stick.
- **Visuals.** A procedural layer on top of the character animation tilts the whole body from the ankles with the lean (it has to read: it's what moves you), tilts the head back toward level against it, lolls the head on a spring and throws the arms out for balance (the falling side reaches further). Screen effects (vignette, colour fringing, motion blur) are mild and steady; there's an accessibility slider for camera motion.

Hits, shoves, collisions and hard landings all push the balance model, which is how combat and hazards plug into movement.

---

## 5. Health, balance and going down

| | **Balance** (`DrunkPhysics`) | **HP** (`Health`) |
|---|---|---|
| Timescale | Seconds | Whole night |
| Damaged by | Shoves, hits, sharp turns, collisions, slippery ground | Punches, falls from height, cars, bottles, dog bites |
| Recovers | Constantly, by itself | Only via items/events: kebab, water, bench rest, teammate help |
| At zero | Stagger → knockdown (get back up) | **Unconscious** (stays down) |
| Drunk modifier | Drunker = wobblier, knocked over more easily | Drunker = takes *less* damage ("liquid courage") but heals less |

- A knockdown deals a small HP hit; falling from height deals more. Hits on a downed player deal bonus damage, so protect your friends.

### Unconscious and team carry
- **Going down:** full ragdoll; the camera spectates a teammate; you can groan/ping for help.
- **Drag:** a teammate drags you by a limb or collar. Slow, and your weight pulls on *their* balance, so drunk friends dragging drunk friends is the comedy.
- **Carry:** faster than dragging but a big balance hit; a stagger drops you. Two players can carry one together.
- **Revive:** optional short channel (splash water, slap) for a little HP.
- **Reaching home unconscious counts**, with a score penalty and a "Carried Home" scar.
- **Threats to the downed:** cops arrest, muggers loot, dogs drag you off. Teammates can interrupt.
- **Team wipe:** everyone down → the night ends ("Woke up in a bush").
- **Solo:** you wake after ~10 s at an embarrassing spot with low HP and a scar; a second time ends the night.

---

## 6. Substances

Each substance sets a distinct drunk-movement profile (a `SubstanceProfile` feeding `DrunkPhysics`). With the bar-crawl loop, substances come from the bars: each bar has a specialty (a pub pours beer, a cocktail lounge spirits, and so on), so the order you crawl in shapes how you move. For now every drink just lowers sobriety by a fixed amount.

- **Beer** — slow, durable, mild sway. Beginner-friendly.
- **Spirits** — fast intoxication peak, deep crash, erratic bursts.
- **Stimulants** — high speed, overconfident movement, fragile.
- **Depressants** — slow physics, wide sway, extended duration.
- **Mixed** — emergent, unpredictable effects, high score multiplier.
- **Edibles** — delayed onset; peaks mid-run, not at the start.

What you drink is the game's stealth difficulty slider. Every mix must have a viable path home — just a different one.

---

## 7. Controls

Defined in `Assets/Input/BarCrawlControls.inputactions` (rebindable; keyboard/mouse and gamepad).

| Action | Keyboard & mouse | Gamepad |
|---|---|---|
| Move | WASD / arrows | Left stick |
| Look | Mouse | Right stick |
| Sprint | Left Shift | L3 or LB |
| Jump (standing or running jump, by speed) | Space | A / Cross |
| Left fist (hold and drag to swing) | Left mouse | LT / L2 |
| Right fist (hold and drag to swing) | Right mouse | RT / R2 |
| Focus opponent (toggle with a fist raised) | G | D-pad down |
| Dodge in movement direction, backstep at rest | Left Ctrl | RB / R1 |
| Haymaker (slow, heavy punch) | F | B / Circle |
| Grab a prop with hands down, either fist button throws it | Hold R | Hold X / Square |
| Clinch a nearby opponent with a fist raised | Hold R | Hold X / Square |
| Shove from the clinch | F | B / Circle |
| Interact (order at a bar / the bartender, close the menu) | E | Y / Triangle |
| Menu items | 1–4 | D-pad left / down / right |
| First / third person | V | R3 |
| Free the cursor (UI) | Tab | Select / View |
| Ping | Middle mouse or Q | D-pad up |
| _Debug: sobriety −/+_ | `[` / `]` | — |

Jump, punch and haymaker are wired (`PlayerCombat`; hits knock the victim's balance and play a hit reaction; a drunk whiff lurches you forward). Ping works. Interact orders drinks. Grab picks up loose props (bottles, planks, pipes, cones, crates, chairs, stools) R.E.P.O.-style: they hang on a springy grip you whip around with the camera; either fist button throws. A hard enough hit knocks the victim down limp; props break.

---

## 8. Look and feel

- **Setting:** night-time cities, one theme per night: dark asphalt wet with reflections, street lamps, saturated neon signs, lit apartment windows, fog. Bars must read from down the street (blade signs, coloured light spilling onto the sidewalk).
- **Characters:** stylized and expressive, readable from behind at a distance (currently a Mixamo placeholder; a unique art direction comes after the vertical slice).
- **Tone:** comedic, never cruel. Failure is funny.

---

## 9. Design principles

- **Clip-worthy first.** Every event, animation and physics interaction should be worth watching on a stream.
- **Greed is the difficulty slider.** Every extra bar makes you drunker and further from home; that choice should feel rewarding, never like a trap.
- **Scars tell a story, they don't block progress.**
- **Co-op comedy beats solo mastery.** The best moments come from friends failing together: dragging, shoving, catching each other.
- **The home phase is the personality layer.** Invest in animation and audio there.
- **Sway is the rhythm game.** Don't add separate rhythm minigames that break the flow of the run.
