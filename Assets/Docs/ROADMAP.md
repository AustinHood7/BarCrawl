# BarCrawl: Development Roadmap

_Last updated: 2026-12-29. Status comes from reading the code, not from a play session._

What we build next and why. The rules of each system live in [GDD.md](GDD.md), and how the code works is in [CLAUDE.md](../../CLAUDE.md). Milestones M0 to M8 from the December 13 version are replaced by the list below. The old text is in git history.

---

## 1. Where the game stands

**The core mode (a 1–4 player co-op crawl) can be played from start to finish, and the nights repeat.** Movement, bars, fighting and the city are well ahead of the old plan. What is thin is the reason to keep playing: there is nothing to choose or build between nights, and the last two phases are result screens.

### The loop, phase by phase

| Phase | State | What works | What is missing |
|---|---|---|---|
| **Connect** | Works | Host online by code, LAN, solo. Four players at most. Joining mid-run is allowed. | Settings menu, a quit button, Steam invites |
| **Briefing** | Works | New city, host reroll, walk-in meeting bar, wardrobe, weapon locker, target shown | Nothing that blocks the loop |
| **Run: earn** | Works | Bars with their own menus, 24 drinks, traits and mixes, items, rising payouts, house nights | A fixed target that the new structure replaces (see 2) |
| **Run: trouble** | Works | Street encounters, rival crews, chaos meter, brawls, muggings, weapons, traffic | Police |
| **Run: get home** | Partly | Last call at 12 minutes, sunrise at 15, unbanked money lost, friends can help each other up | Dragging or carrying a friend. Anything to do once you are home and others are not |
| **Home** | Placeholder | A result card with a "Go to sleep" button | The bedtime routine |
| **Score** | Placeholder | The same card with a "Next night" button | Awards and scars. Guests see only a summary, not the per-player rows |
| **Next night** | Partly | New city, higher target up to night 5, small wallet bonus | Choosing where to go, a home base, something to save up for |

### Everything around the loop

| Area | State |
|---|---|
| Drunk movement, first and third person | Built, with an automated movement test |
| Combat, weapons, throwing, knockouts | Built. The most developed system in the game |
| Generated cities, special areas, weather, traffic, pedestrians | Built for three New York themes |
| Characters and wardrobe | Built: four painted bodies with shared clothes |
| Multiplayer | Built. Scripted checks exist for up to four copies on one PC. The docs have no record of a full night played by people on separate machines |
| Sound | Generated in code for combat and weather. No audio files, no music |
| Police, scars, bedtime routine, drag and carry, Steam | Not started |

---

## 2. The structure we are building: the tour

_Direction set by Austin on 2026-12-29: travel between nights like Lethal Company's ship, no fixed number of nights, and no losing the run over a quota. Details marked "proposed" are not settled._

**The crew has a party plane (proposed vehicle). Between nights you are aboard. You pick a city, land, crawl, get home and fly on. The tour goes on for as long as you want.**

1. **Aboard.** Walk around the plane together. Pick outfits and weapons, spend money, look at the departure board.
2. **Choose.** The board offers three destinations. Each shows its city, how rough it is, tonight's twists and what it pays. Rougher and further places pay more.
3. **Land and crawl.** The night itself stays as it is: meeting bar, bars, last call, get home by sunrise.
4. **Fly on.** Banked money goes home with you. Everything you bought stays on the plane.

### What we take from the two references

| Game | What we borrow | What we leave out |
|---|---|---|
| **Lethal Company** | A shared vehicle as home base, and a choice of destination with its own risk and reward | A quota deadline that ends the run |
| **Grain Rot** | Going again is one simple step. The twists are shown before you commit. It gets rougher the further you go. Upgrades stay after a bad run | Its chores between runs, which one review found tiresome |

Grain Rot notes come from its press release, a fan wiki and one review, not from playing it.

### Rules (proposed)

- **No quota.** The crew target goes away. Money is the reason to visit one more bar, because it buys things you want.
- **A bad night costs that night.** Unbanked money is lost, as today. The plane, upgrades and banked money are never lost.
- **Distance.** Each night the crew gets home raises the tour's distance: better pay, rougher streets, further destinations. If nobody gets home, distance goes back to the start. This is the only setback.
- **Prices scale with crew size.** Every player earns their own payouts, so four players bring in about four times as much as one.

### What this changes in the code

- `NightManager.MakeNight` already takes any city type, and the briefing can already reroll it. Choosing a destination builds on that.
- `quotaByNight` also sets the number of bars and the starting cash. Both need a new source before the target can go.
- **All three cities today are New York neighbourhoods.** Travel will not feel like travel until there is one that looks and plays differently.
- The host's session holds the wallet bonus today. A tour, its plane and its money need a save file.

---

## 3. What we build next

In order. Each step ends in something to play.

### Step 1: Pick the next city

The smallest version of the tour, with no plane yet.

- [ ] Remove the crew target. Set bars and starting cash from the destination.
- [ ] Replace "Next night" with a board of three destinations: city, danger, one or two twists, pay. The host picks, everyone sees it.
- [ ] Four or five twists built from what exists, such as a storm, more rivals, happy hour everywhere, high chaos from the start, early last call.
- [ ] Distance that rises and resets as described above.
- [ ] Show the per-player results to guests too.

**Done when:** a crew argues about where to go next.

### Step 2: A build friends can play

- [ ] Pause menu: mouse sensitivity, camera motion, volume, leave, quit.
- [ ] A Windows build that hosts and joins by code from separate machines.
- [ ] Play three or more nights with 3–4 people. Write down where people laughed, got lost or got bored.

**Done when:** a crew on separate machines chooses to fly on without being asked to.

### Step 3: The plane

- [ ] A small walk-in plane where the crew waits between nights, with the departure board, wardrobe and weapon locker aboard.
- [ ] A shared crew fund and a first set of upgrades: a few useful, a few just funny.
- [ ] Save the tour on the host.
- [ ] One city outside New York with its own look, bars and hazard.

**Done when:** people want one more night because of something they are saving up for.

### Step 4: Bring everyone home

- [ ] Drag a knocked-out friend. Their weight pulls on your balance. Then carry: faster, and a stagger drops them.
- [ ] A dragged player who crosses the home line counts as home.
- [ ] Rework knockouts so a rescue is worth it. Today you wake by yourself after 6–10 seconds.
- [ ] Something for players who are already home: watch a friend, or go back out to help.
- [ ] Souvenirs and scars from bad nights that show up on your character or in the plane.

**Done when:** the best story from a night is about getting somebody home.

---

## 4. Later

Not ordered. Pick from here after Step 4, or move one up, based on playtest notes.

- **Police.** Crew heat from fights, shots and damage. A cop notices, chases and tackles. Friends can free a cuffed player before the car. An arrest ends that player's night with a scar. The chaos meter is a natural starting point.
- **Steam.** Invites, Steam networking, store page, demo.
- **More continents.** Each with its own look, bars and hazards.
- **Bedtime routine.** The original Home phase. It may fit better as getting to your seat on the plane.
- **Real sound.** Bar music that leaks into the street, footsteps, impacts, crowd, last call.
- **Delayed drinks**, crowd rings around fights, cars hitting pedestrians, proximity voice.

**Hold for now:** new weapons, punches, drinks and street art. These are ahead of the loop that uses them.

---

## 5. Decisions needed

| Question | Suggested answer |
|---|---|
| What happens when nobody gets home? | Distance resets to the start. Plane, upgrades and money stay. |
| Who picks the destination? | The host at first. A crew vote if playtests ask for it. |
| What is the vehicle? | A run-down party plane. It explains new continents, and a crew can walk around in it. |
| Does a knockout still wear off by itself? | Yes when alone. With a friend nearby, stay down until helped, dragged or a long timer runs out. |
| Is police needed for the first public version? | No. Rivals, muggers and traffic already make the way home dangerous. |

## 6. Decisions already made

- First person by default, third person optional.
- 1–4 player online co-op is the core. Solo must work.
- HP is separate from balance.
- Failure costs the night, never the tour. No quota that ends a run.
- The tour has no fixed length. The crew chooses where to go next.
- A new generated city each night. Last call at 02:00, sunrise at 05:00, 15 real minutes at most.
- Owners simulate their own player. The host owns shared outcomes. Every new system must say who owns it and how late joiners catch up.
