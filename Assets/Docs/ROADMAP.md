# BarCrawl: Development Roadmap

_Last updated: 2026-12-29. Status comes from reading the code, not from a play session._

What we build next and why. The rules of each system live in [GDD.md](GDD.md), and how the code works is in [CLAUDE.md](../../CLAUDE.md). Milestones M0 to M8 from the December 13 version are replaced by the list below. The old text is in git history.

---

## 1. Where the game stands

**The core mode (a 1–4 player co-op crawl) can be played from start to finish, and the nights repeat.** Movement, bars, fighting and the city are well ahead of the old plan. What is thin is the reason to keep playing: missing the target costs almost nothing, nights get harder in one way only, and the last two phases are result screens.

### The loop, phase by phase

| Phase | State | What works | What is missing |
|---|---|---|---|
| **Connect** | Works | Host online by code, LAN, solo. Four players at most. Joining mid-run is allowed. | Settings menu, a quit button, Steam invites |
| **Briefing** | Works | New city, host reroll, walk-in meeting bar, wardrobe, weapon locker, target shown | Nothing that blocks the loop |
| **Run: earn** | Works | Bars with their own menus, 24 drinks, traits and mixes, items, rising payouts, house nights | Target ignores crew size (see 2) |
| **Run: trouble** | Works | Street encounters, rival crews, chaos meter, brawls, muggings, weapons, traffic | Police |
| **Run: get home** | Partly | Last call at 12 minutes, sunrise at 15, unbanked money lost, friends can help each other up | Dragging or carrying a friend. Anything to do once you are home and others are not |
| **Home** | Placeholder | A result card with a "Go to sleep" button | The bedtime routine |
| **Score** | Placeholder | The same card with a "Next night" button | Awards and scars. Guests see only a summary, not the per-player rows |
| **Next night** | Partly | New city, higher target up to night 5, small wallet bonus | A crawl with an ending, consequences, new threats per night |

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

## 2. Problems in the loop today

1. **The target does not scale with crew size.** Every player has their own payout streak, but the target is what one player earns from the planned stops. More players make it much easier:

   | Bars each player needs (plain drinks) | Night 1 | Night 2 | Night 3 | Night 4 | Night 5+ |
   |---|---:|---:|---:|---:|---:|
   | Target | $225 | $350 | $500 | $675 | $1,100 |
   | 1 player | 3 | 4 | 5 | 6 | 8 |
   | 2 players | 2 | 3 | 4 | 4 | 6 |
   | 3 players | 2 | 2 | 3 | 3 | 5 |
   | 4 players | 2 | 2 | 2 | 3 | 4 |

   This assumes everyone gets home. Mixers and Big Tipper nights lower it further.
2. **Missing the target barely matters.** The next night starts anyway. The crew only loses a $5 wallet bonus.
3. **Nights escalate through one number.** The night number sets the bar count, which sets the target and starting cash. It stops rising at night 5. Rivals and chaos start from zero every night.
4. **A crawl has no ending.** Nights repeat until the host leaves, and the night number is not saved.
5. **Getting home early leaves you with nothing to do** until the rest of the crew is back.

---

## 3. What we build next

In order. Each step ends in something to play.

### Step 1: A build friends can play

Find out if a full night is fun before adding systems.

- [ ] Scale the target with crew size.
- [ ] Show the per-player results to guests too.
- [ ] Pause menu: mouse sensitivity, camera motion, volume, leave, quit.
- [ ] Make a Windows build that hosts and joins by code from separate machines.
- [ ] Play three nights with 3–4 people. Write down where people laughed, got lost or got bored.

**Done when:** a crew on separate machines finishes three nights in a row and we have notes from it.

### Step 2: Nights that matter

- [ ] Make a crawl five nights long, with a final result.
- [ ] Decide what a missed target costs (see 5) and build it.
- [ ] First three scars, each visible and felt the next night: black eye, lost shoe, carried home.
- [ ] Give each night something new besides a higher target, such as earlier rivals or a rougher starting chaos level.
- [ ] Awards on the results card.

**Done when:** a crew talks about night 2 while playing night 4.

### Step 3: Bring everyone home

This is the co-op heart of the pitch, and half of it (knockouts, helping up, ragdolls) exists.

- [ ] Drag a knocked-out friend. Their weight pulls on your balance.
- [ ] Carry: faster, and a stagger drops them.
- [ ] A dragged player who crosses the home line counts as home, with a scar.
- [ ] Rework knockouts so a rescue is worth it. Today you wake by yourself after 6–10 seconds.
- [ ] Something for players who are already home: watch a friend, or go back out to help.

**Done when:** the best story from a night is about getting somebody home.

### Step 4: Finish the night

- [ ] Replace the Home card with two short bedtime tasks that use the sway (keys in the door, find the bed).
- [ ] Real sound: bar music that leaks into the street, footsteps, impacts, crowd, last call.

**Done when:** the walk from the front door to bed gets a laugh, and the game is playable with eyes off the HUD.

---

## 4. Later

Not ordered. Pick from here after Step 4, based on playtest notes.

- **Police.** Crew heat from fights, shots and damage. A cop notices, chases and tackles. Friends can free a cuffed player before the car. An arrest ends that player's night with a scar. The chaos meter is a natural starting point.
- **Steam.** Invites, Steam networking, store page, demo.
- **More cities.** Themes with their own hazards.
- **Longer-term progress.** Unlocks bought with lifetime earnings, saved crawls.
- **Delayed drinks**, crowd rings around fights, cars hitting pedestrians, proximity voice.

**Hold for now:** new weapons, punches, drinks and street art. These are ahead of the loop that uses them.

---

## 5. Decisions needed

| Question | Suggested answer |
|---|---|
| What does a missed target cost? | A scar for everyone plus a debt added to the next target. Two misses in a row end the crawl early with a result screen. This keeps "never a game over". |
| How should the target scale? | Multiply by crew size, then lower it slightly for larger crews. Tune in the first playtest. |
| Does a knockout still wear off by itself? | Yes when alone. With a friend nearby, stay down until helped, dragged or a long timer runs out. |
| Is police needed for the first public version? | No. Rivals, muggers and traffic already make the way home dangerous. |
| One shared flat or separate homes? | One shared flat. Everyone sees the comedy. |

## 6. Decisions already made

- First person by default, third person optional.
- 1–4 player online co-op is the core. Solo must work.
- HP is separate from balance.
- Failure ends a night with a scar, never a game over.
- A new generated city each night. Last call at 02:00, sunrise at 05:00, 15 real minutes at most.
- Owners simulate their own player. The host owns shared outcomes. Every new system must say who owns it and how late joiners catch up.
