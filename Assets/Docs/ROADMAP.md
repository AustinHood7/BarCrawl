# BarCrawl: Development Roadmap

_Last updated: 2026-12-29. Status comes from the code (with the drunk-pass work merged in) and from scripted tests, not from a night played by people._

What we build next and why. The rules of each system live in [GDD.md](GDD.md), and how the code works is in [CLAUDE.md](../../CLAUDE.md). Milestones M0 to M8 from the December 13 version are replaced by the list below. The old text is in git history.

---

## 1. Where the game stands

**The core mode (a 1–4 player co-op crawl) can be played from start to finish, and the nights repeat.** Movement, bars, fighting and the city are well ahead of the old plan. The game now starts in the crew's house, which is also where every night ends. What is still thin is the reason to keep playing: in the full game nothing can be bought or built at home yet. Core Mode, a switch in the house, already has a first version of that: a garage to repair, things to steal, tools, hats and bottle caps.

### The loop, phase by phase

| Phase | State | What works | What is missing |
|---|---|---|---|
| **House** | Works | The game loads into it, solo, without a menu. Phone to invite or join (online by code, LAN), city board, wardrobe, weapon locker, keg, fridge with photos. Joining mid-run is allowed | Settings menu, a quit button, Steam invites. Furniture of your own |
| **Briefing** | Works | Walk-in meeting bar by the taxi. In Core Mode the night starts inside it, and the clock when somebody steps out | Nothing that blocks the loop |
| **Run: earn** | Works | Bars with their own menus, 24 drinks, traits and mixes, items, rising payouts, house nights. No target | More to spend it on: upgrades and clothes are in, furniture isn't |
| **Run: trouble** | Works | Street encounters, rival crews, chaos meter, brawls, muggings, weapons, traffic | Police |
| **Run: get home** | Works | Last call at 12 minutes, sunrise at 15, unbanked money lost, friends help each other up or drag each other home. Whoever is in early waits in the house | Carrying a friend. More to do once you are home and others are not |
| **The morning after** | Works | Everybody is back in the house with one card and a row for every player, on every machine | Awards, scars, the bedtime routine |
| **Next night** | Partly | Three cities on the board, more bars and cash up to night 5, small wallet bonus | Twists and pay per city in the full game (Core Mode has twists), something to save up for |

### Everything around the loop

| Area | State |
|---|---|
| Drunk movement, first and third person | Built, with an automated movement test |
| Combat, weapons, throwing, knockouts | Built. The most developed system in the game |
| Generated cities, special areas, weather, traffic, pedestrians | Built for three New York themes |
| Characters and wardrobe | Built: the Jock is everybody's body for now, two more new bodies walk the streets, four older painted bodies share clothes |
| Multiplayer | Built. Scripted checks exist for up to four copies on one PC. The docs have no record of a full night played by people on separate machines |
| Core Mode | Built: house with garage, stealing, tools and hats, dares, photos, bottle caps, three cities with twists, a hunting statue. Skin suits, and once a night a blackout in which one of them hunts you (hiding places, small hints beforehand). Stalker and turf nights, danger 1 to 5, a goal each night and a case of ten clues per city. No arrows: you find bars and home by light, music and what people tell you, and every kind of bar sells its own things. Next: hot nights with small aliens, then the nest at the end of a case |
| Sound | Generated in code for combat and weather. No audio files. Each kind of bar has its own simple tune |
| Police, scars, bedtime routine, carrying, Steam | Not started |

---

## 2. The structure we are building: your house, then a night out

_Direction set by Austin on 2026-12-29: the game loads into your house, which is the lobby. You customise it, friends join you there, and you leave together for a night out in a city you choose. Everything persistent lives in the house. No fixed number of nights, and no losing the run over a quota. Lines marked "proposed" are not settled._

1. **Load in.** Starting the game puts you in your own house, already walking around. No menu of connection buttons first.
2. **Hang out.** Friends join and walk in through the front door. Change clothes, move furniture, spend money, mess about.
3. **Pick a city.** A board by the front door offers destinations. Each shows its city, how rough it is, tonight's twists and what it pays.
4. **Leave together.** When the crew is at the door, the host starts the night. The night itself stays as it is: meeting bar, bars, last call, get home by sunrise.
5. **Back at the house.** Everyone wakes up there the next morning, with the results, the money and whatever they dragged back.

### What happens where

| In the house (kept) | On a night out (gone by morning) |
|---|---|
| Savings, furniture and decoration, upgrades | Pocket cash and unbanked earnings |
| Wardrobe and unlocked clothes | Drunkenness, traits and mixes |
| Weapon locker | Items bought at bars, weapons that did not make it home |
| Souvenirs, recipes found, lifetime earnings | The city, its bars and its people |
| Settings, inviting friends, choosing a destination | |

### What we take from the two references

| Game | What we borrow | What we leave out |
|---|---|---|
| **Grain Rot** | A home base you rebuild and return to. Leaving is one simple step, with the twists shown before you commit. Upgrades stay after a bad run | Its chores between runs, which one review found tiresome |
| **Lethal Company** | A choice of destination with its own risk and reward | A quota deadline that ends the run |

Grain Rot notes come from its press release, fan wikis and one review, not from playing it. None of them describe its loading or joining flow in detail, so that part follows Austin's description.

### Rules (proposed)

- **No quota.** The crew target goes away. Money is the reason to visit one more bar, because it buys things for your house.
- **You visit the host's house.** Every player has their own. Guests bring their own look, and the money they bank goes to their own savings.
- **A bad night costs that night.** Unbanked money is lost, as today. Nothing in the house is ever lost.
- **Streak.** Each night in a row that somebody gets home raises the pay and the danger, and opens further cities. If nobody gets home, the streak starts over. This is the only setback.
- **The finish line in the city** becomes the ride back to the house, so it makes sense on any continent.

### What this changes in the code

- **Loading (done).** The game starts a solo session in the house by itself. The city is still generated when the session starts and again whenever the host picks another one, not when the crew leaves: that keeps the map on the wall live, and a built game stands in the house about two seconds after it starts.
- **Inviting (done).** Going online or joining restarts the session behind a short fade, so the game stays playable without internet. The crew's money, shelf and night come along.
- **Phases (done).** `NightPhase.House` is new. Home lasts four seconds, then the next night begins by itself.
- **Saving.** Looks, lockers, recipes and lifetime earnings are already saved in PlayerPrefs under separate keys. **Done:** one save file with a checksum and a backup (`SaveFile`) holds savings, upgrades, clothes, looks, lockers, recipes and the host's house. Furniture you place yourself is still to come.
- **Quota (done).** Bars in town and starting cash have their own lists per night now (`barsByNight`, `cashByNight`, `coreCashByNight`), with the numbers the quota used to give.
- **Models.** The bars already have a painted sofa, TV, rug, booths and lamps that can furnish a first house. The kitchen, dressing corner and shop corner are built (`home.py`). A bed is missing.
- **Cities.** All three are New York neighbourhoods. Travel will not feel like travel until one looks and plays differently.

---

## 3. What we build next

In order. Each step ends in something to play.

### Step 1: Wake up in your house

- [x] The game loads straight into a small furnished house, solo, with the player walking.
- [x] Invite and join from inside the house, on the phone by the front door. Friends arrive at the front door. _LAN is tested with two copies. Online by code uses the same steps but hasn't been tried between two machines._
- [x] Wardrobe and weapon locker become things you walk up to.
- [x] A board with the three existing cities. The host picks, everyone sees it, and the crew leaves.
- [x] Remove the crew target, and what missing it cost in Core Mode.
- [x] After the night, everyone is back in the house with the results, guests included.

**Done when:** a crew goes house, city, house, city without seeing a menu. _Two copies of the game do (`WakeCheck`). People haven't yet._

### Step 2: A build friends can play

- [ ] Destination twists and pay, using what exists: a storm, more rivals, happy hour everywhere, high chaos from the start, early last call.
- [ ] Pause menu: mouse sensitivity, camera motion, volume, leave, quit.
- [ ] A Windows build that hosts and joins from separate machines.
- [ ] Play three or more nights with 3–4 people. Write down where people laughed, got lost or got bored.

**Done when:** a crew argues about where to go next, then goes out again without being asked to.

### Step 3: Make the house yours

- [ ] A save file for savings, furniture and upgrades.
- [ ] Buy furniture and place it by hand, using the grab physics.
- [ ] A first set of upgrades: a few useful, a few just funny.
- [ ] Souvenirs: things you carry home from a night stay in the house.
- [ ] The streak.
- [ ] One city outside New York with its own look, bars and hazard.

**Done when:** people want one more night because of something they are saving up for.

### Step 4: Bring everyone home

- [x] Drag a knocked-out friend. Their weight pulls on your balance.
- [ ] Carry them: faster, and a stagger drops them.
- [x] A dragged player who crosses the finish line counts as home.
- [ ] Rework knockouts so a rescue is worth it. Today you wake by yourself after 6–10 seconds.
- [ ] Something for players who are already home: watch a friend, or go back out to help.
- [ ] Scars from bad nights that show on your character the next morning.

**Done when:** the best story from a night is about getting somebody home.

---

## 4. Later

Not ordered. Pick from here after Step 4, or move one up, based on playtest notes.

- **Police.** Crew heat from fights, shots and damage. A cop notices, chases and tackles. Friends can free a cuffed player before the car. An arrest ends that player's night with a scar. The chaos meter is a natural starting point.
- **Steam.** Invites, Steam networking, store page, demo.
- **More continents.** Each with its own look, bars and hazards.
- **Bedtime routine.** The original Home phase. With a house, it could be the stumble from the front door to your bed.
- **Real sound.** Bar music that leaks into the street, footsteps, impacts, crowd, last call.
- **Delayed drinks**, crowd rings around fights, cars hitting pedestrians, proximity voice.

**Hold for now:** new weapons, punches, drinks and street art. These are ahead of the loop that uses them.

---

## 5. Decisions needed

| Question | Suggested answer |
|---|---|
| What happens when nobody gets home? | The streak starts over. The house and savings stay. |
| Who picks the destination? | The host at first. A crew vote if playtests ask for it. |
| Whose house and whose money? | The host's house. Everyone keeps their own savings for their own house. |
| Does a knockout still wear off by itself? | Yes when alone. With a friend nearby, stay down until helped, dragged or a long timer runs out. |
| Is police needed for the first public version? | No. Rivals, muggers and traffic already make the way home dangerous. |

## 6. Decisions already made

- First person by default, third person optional.
- 1–4 player online co-op is the core. Solo must work.
- HP is separate from balance.
- Failure costs the night, never what you have built up. No quota that ends a run.
- The house is the lobby and the home of everything persistent.
- No fixed number of nights. The crew chooses where to go next.
- A new generated city each night. Last call at 02:00, sunrise at 05:00, 15 real minutes at most.
- Owners simulate their own player. The host owns shared outcomes. Every new system must say who owns it and how late joiners catch up.
