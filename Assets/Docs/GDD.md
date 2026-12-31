# BarCrawl — Game Design Document

_Working title: Drunken Journey Home · Last updated: 2026-12-28_

This is the **what the game is and why** document. For build order, milestones and status, see [ROADMAP.md](ROADMAP.md).

---

## 1. Pitch

**BarCrawl** is a first/third-person, physics-driven co-op party game for 1–4 players. Each night the crew is dropped into a procedurally generated city with its own theme, and has to hit as many bars as it can before last call. Every alcoholic drink builds traits and makes you harder to steer. Then everyone has to stumble home before sunrise: dodging cops, brawling, and dragging unconscious friends across the finish line. At home, you finish your bedtime routine, get scored, and carry buffs and scars into the next night of the crawl.

Think of the structure of Lethal Company or R.E.P.O. (a new generated map each night, get back before time runs out), but the "loot" is drinks and the hazard is your own legs.

**What's under it (Core Mode):** some of the people in this town aren't people. Once a night the power goes and one of them hunts you. See [The blackout](#the-blackout) and [Next: some of them aren't people](#next-some-of-them-arent-people) in §3.

- **Engine:** Unity 6 (URP), C#
- **Platform target:** PC / Steam
- **Players:** 1–4 online co-op (solo supported)
- **Camera:** first person by default, optional over-the-shoulder view (V / R3, remembered)

---

## 2. Locked decisions

| Decision | Choice | Why / consequence |
|---|---|---|
| Camera | First person by default with a third-person option, separate camera rig | The visible drunk body carries the comedy; the camera stays mild until about half drunk, then goes wild on purpose. `motionScale` and the effect intensity turn it down for anyone who gets motion sick. |
| Players | 1–4 online co-op is the core experience | Every system must answer "who owns this, and how is it synced?" Solo must still work. |
| Health | HP is separate from balance | Balance = short-term staggers and knockdowns. HP = damage over the whole night. |
| Unconscious | HP 0 = unconscious, not dead | Teammates can drag or carry you to the finish. |
| Fail state | Arrest, team wipe or blackout ends the night with a funny **scar** | Never a game over. "Scars tell a story, they don't block progress." |

---

## 3. Game loop

> **Changed (2026-12-29):** the house is the lobby and there is no earnings target any more. What comes next is in [ROADMAP.md](ROADMAP.md), section 2. This section describes what is in the game today.

Nights follow each other without end, and no night can be failed. Each **Night** happens in a new generated city:

0. **The house** — the game starts here, already walking, without a menu. Everybody who plays along is here between nights.
   - The **board** shows three cities. The host picks, everybody sees it, and the map next to it lists that city's bars.
   - The **phone** by the front door opens your house to friends (online by code, or LAN) or takes you to theirs. Either way there's a short fade. Friends come in through the front door. If joining fails or the host disappears, you're back in your own house with everything you had there.
   - **Wardrobe** and **weapon locker** are things you walk up to. The keg pours one drink. The host leaves by the front door and the crew goes along.
1. **Briefing** (not in Core Mode) — the taxi drops the crew at the **meeting bar**, a walk-in bar with a bartender: grab a drink (pregame) while the host gets everyone ready. Its drinks never pay.
2. **Run (the crawl)** — Start Run begins a 15-minute maximum at 22:00. The crew can finish early by getting everyone home. The house and the briefing are untimed.
   - **Hit bars.** Every bar is a real room of its own kind. Walk in, step up to the counter and order from its four drinks and two items (see *Bars* below). Each player starts the night with cash ($45 on the first night, up to $70 from the fifth), so money is a second budget next to your legs. Each player earns a payout for their first alcoholic order at each crawl bar. Water sobers you up a little.
   - **Last call (02:00).** After 12 real minutes, bars close. The clock speeds up and the crew has three real minutes to get home. The HUD progress bar tracks real elapsed time.
   - **Sunrise (05:00).** At 15 minutes the night ends and anyone still outside loses their haul.
   - Drunk movement is the core skill, and it gets harder with every bar: the early bars are easy to reach, the last ones are a stagger. Police, NPCs, hazards and events fire along the way.
3. **The morning after** — everybody is back in the house, and the next night has begun. One card stays up until you put it away: what the crew banked, how you got home, lifetime earnings, the next wallet bonus and a row for every player. The bedtime routine (brush teeth, find bed, set alarm) is still an idea.

### Core Mode

A switch for the host, in the house behind Tab (off by default). **Get as drunk as you dare. Get everyone home.** The same city, drinks and drunk movement with everything that isn't about that left out, to find out whether the short version is the better game. Nothing is deleted; with the switch off the game is unchanged.

| | Full game | Core Mode |
|---|---|---|
| Drinks | 24, with traits, mixes and mixers | A strong one, an easy one, the bar's own special and water. One effect each. |
| House powers | 8 | 8, each poured in one kind of bar |
| Out of the front door | To the taxi and the meeting bar | Into the first bar, all together. The clock starts when the first of you steps outside |
| Finding your way | Compass, and the map lists every bar | No arrow and no list: lights, music, barkeeps, and the bars you have found |
| Things behind the bar | Two from a list per kind | Two that no other kind sells |
| Before the crawl | As much as you like | One drink |
| Fighting | Whips, finishers, moves, slide kick, block, haymaker, bat, pistol | Click to punch, F to shove (nobody blocks a shove), grab and click to throw, dodge |
| Streets | Food, rivals, dice, dealers, mystery cans; crew chaos | Food and rivals; muggers stay |
| Night | 15 minutes (12 + 3) | 12 minutes (9 to last call, 3 to get home). Five bars, 60 m or more apart; home about 150 m from the nearest of them |
| Another drink at the same bar | No | As many as you like. Only the first one pays, the rest just get you drunker |
| After last call | Bars close | Bars close and the lamps go out street by street, the far side of town first, home last |
| Dragged home knocked out | Plain pay, no powers kept | Full pay for how drunk you are, powers kept. The HUD shows what a friend on the ground is worth. |

**The crew's house.** A living room and a garage. Both modes live here; the garage, the shelf and the hats only do something in Core Mode. It is one big room with a place for each thing: a kitchen with the keg and the fridge, chairs round the fire, the city board and the pool table, a dressing corner, the machine's corner, and the front door with the phone. Everybody wakes up there, sets out through the front door and ends up back there, whichever city it was. The host uses the front door to start and the map to pick one of three cities. In the full game the map lists every bar with its special, items and house night; in Core Mode it shows the streets, home, the first bar and the bars the crew has walked into that night. The keg pours the one drink you get before you go. Whoever comes in early can walk around until the others are back.

**Finding your way (Core Mode).** The night starts inside the first bar, with one drink on the house each (shared with the keg). Then the door shuts behind you and nothing on screen says where to go.

- **Every kind of bar has one colour and one tune.** Its glow stands over the rooftops, its music carries about a block and is muffled until you reach the door. A blackout takes both.
- **There is a next lead at every bar's door.** Where no glow would reach, the nearest bar's glow stands taller. Between towers, where that doesn't help either, a lit board on the pavement names the next bar and says roughly where it is.
- **Barkeeps tell you the way by landmarks, and they are always right.** Drunks in the street tell you too, and sometimes they are wrong.
- **Home** has a tall lit sign and a beam of light into the sky. In a blackout the dark closes in on home, so its street is the last to go.
- **Each city card has one rumour**: a kind of bar that is in town for certain, but not where.
- **Between bars** there are sixteen places to search. The better ones are down the alleys, where the muggers wait. Some places have what belongs there: a camera on a park bench, a flare at the petrol station, pipes at the scrapyard.

**What the house is for.** Money that gets home goes to your bank and to the crew's money. The crew's money pays for things in the garage. The first chain:

1. Every city has one big thing to steal: a moose head, a jukebox or a goose (see *Three cities*).
2. Get it through your front door and it stays for good.
3. With any of them home, $50 per player repairs the garage.
4. The garage builds the **plunger gun** ($60 the first time, $30 after that). Q / LB fires a plunger on a rope that yanks props, strangers and friends to you, out cold or not. 14 m range, 2.4 s between shots, and drink spoils the aim like for every weapon.

The strip at the top of the screen and the sign over the workbench always name the next thing to go for.

**What you can lose.** Only what you had on you. Whoever is still out at sunrise wakes up at home without theirs. The trophies, the garage and knowing how to build things stay, also between sessions, saved by the host. The crew's money lasts as long as the host's session, a plunger gun until its owner leaves.

**The statue (The Village).** The founder stands on a plinth in the park. Seven minutes in (on night 1 at last call) he climbs down.

- He moves only while nobody is looking. On your screen he never moves.
- Near him everybody has to blink. Sober that's a flicker every seven seconds, blackout drunk it's almost a second every two or three. Getting drunk pays, and it lets him closer.
- Inside a bar you're safe while the bar is open. He waits outside.
- He catches you from behind: out cold, then he drags you up to 25 m away from home. Watching him from close by, a camera flash or a friend grabbing you makes him let go, and he rests for 15 seconds.
- He can't be hurt. Rummaging makes noise, he hears it, and a lot of it brings him down early.
- 3.2 m/s while the bars are open, 4.6 m/s after last call.

**Finds.** Nine places a night to go through: bins down alleys, lost-property boxes at bars, suitcases by the walls. Hold E for three seconds. About 35% something for your hands, 12% something to wear, 3% the city's rare find, otherwise cash, pocket items or rubbish. Alleys and odd corners have better odds. One place a night always holds something the crew never had. A floored rival drops something one time in four.

You carry one thing in your hands (Q / LB uses it) and one in your pocket (3 / d-pad right swaps). Knocked out you drop both, and whatever you found to wear, for anybody to pick up. Every find helps and annoys:

| The Village | Helps | Annoys |
|---|---|---|
| Flash camera | Freezes the statue for 6 s, staggers strangers | Blinds friends who look into it |
| Dog leash | Pulls a knocked-out friend at nearly full speed, hands free | Clips to a friend who's awake; Q again yanks them |
| Statue's spare head (rare) | The statue ignores you | You see through two holes |
| Beret, pigeon | They look good | On you |

| Midtown | Helps | Annoys |
|---|---|---|
| Taxi whistle | A cab races to wherever you look and bowls over whoever is after you (every 40 s) | It won't brake for friends either |
| Giant foam finger | Slaps a stranger across the street (every 4 s) | Sends a friend about 12 m |
| Taxi sign (rare, worn) | Lights your way home | Rivals notice you from almost twice as far |
| Foam crown, hot dog | They look good | On you |

| Brooklyn | Helps | Annoys |
|---|---|---|
| Air horn | Everyone nearby drops what they're doing (every 12 s) | Tipsy friends stagger, wasted ones fall over |
| Fire extinguisher | A cloud that makes pursuers lose you, and a push backwards (every 5 s) | White-out for a friend who gets it in the face |
| Dog head (rare, worn) | No rival starts a fight with you | You bark, more often the drunker you are, and things hear it |
| Cooking pot, traffic cone | They look good | On you |

Pranks never cost a friend health. A slap can still send somebody into real traffic, and that does hurt. Tools last as long as the host's session: the house has a shelf to leave them on. Hats belong to the crew for good once they're home and hang on the two hat stands.

**Three cities.** Every night the map in the house shows three cards, one city each. The host picks at the map, everybody sees the same cards and going back and forth brings back the same streets. A card shows the city, the kind of night, how dangerous it is, who is out there, tonight's goal, what it pays, the twist and what turns up only there. Finds the crew has never had are black outlines.

| City | The big thing to steal | Getting it home | Once it's home |
|---|---|---|---|
| The Village | Moose head, on a pub wall | Two or three people come after you | Looks great over the fireplace |
| Midtown | Jukebox, on the floor of a bar | It starts playing and can't be stopped, so the street hears you coming | +$10 pocket money for everybody, every night |
| Brooklyn | A live goose, out by one of the special places | It hops away until it's tired and honks in your arms | It bites you awake two seconds sooner after a knockout, and lives in the living room |

Any one of the three opens the garage repair. Each can only be won once.

| Twist | Takes | Gives |
|---|---|---|
| Power cut | No street lights all night | Bars pay $25 more a stop |
| Big storm | Little grip: you slide when you stop or turn | Nothing hears you |
| Everyone's drunk | Nobody in town walks straight | Drinks half price |
| Bin day | More places that make noise when you search them | Twice as many places to search |

The first card of the very first night has no twist.

**Kinds of night.** One threat leads, the others only visit. The three cards always hold both kinds, any city can have either, and no two cards ask for the same thing.

| | Stalker night | Turf night |
|---|---|---|
| Leads | The massive alien and its [blackout](#the-blackout) | Rival crews and muggers |
| Visits | A crew or two, a skin suit or more | From level 3 one skin suit |
| Lights | Go out once, twice at danger 5 | Stay on. From level 2 one night in eight goes dark after all, and the card doesn't say so |
| Pay | The level's | A quarter more |

The statue still belongs to The Village. On a turf night he only climbs down at last call. The Power cut twist is never on a turf night. *Hot night* (many small aliens) and *Nest night* have a place in the code and nothing else yet.

**Danger 1 to 5.** The host sets it at the plate next to the cards. Getting somebody home with money on the highest open level opens the next one for good (saved with the host's house). Going back down is always allowed. Each level pays half as much again as the one below: x1, 1.5, 2.25, 3.4, 5.1. Enemies get different, not just tougher:

| Level | On turf nights | On stalker nights |
|---|---|---|
| 1 | Two pairs of loose brawlers, one mugger | One mugger, one skin suit, the blackout |
| 2 | Crews carry bottles and pipes | One such crew visits |
| 3 | A **bouncer** in two crews: no punch from the front gets through. Shove, kick, throw something, get behind him or hit him right after he swings, and he's open for 2.6 seconds. Muggers in pairs | A bouncer's crew, two skin suits. The big one goes and looks in the kinds of places people have hidden in before |
| 4 | **Two crews at war** on one pavement. Get close and both turn on you | The war visits |
| 5 | A crew whose **boss isn't a person**: floor two of his or hurt him badly and he splits | Three skin suits, and it goes dark twice |

A **mugger** has no sign over his head. He runs at you, one hit and he's off with your cash, and flooring him gets it back. In a war the two in front trade blows for show until you come near: nobody goes down before that.

**The city case.** Every city has a case of ten clues, on a pin board in the living room that fills with the crew's own photos of that town, and with notes where there are none.

| What | Clues |
|---|---|
| Tonight's goal | 3 |
| Somebody got home with money | 2 |
| Any night you see through, also a disaster | 1 |

Goals: steal the city's big thing, bring home a certain find, sit out a blackout in the streets and get home, catch the big one with the flash camera, beat a whole crew, get a sum home between you ($200 a head times tonight's pay). A run the host breaks off, or one where nobody had a drink before going home, is worth nothing. A full case pays once: 150 caps each and $300 for the crew. After that the goal pays 30 caps each. The nest a full case should lead to isn't built, and the game says so.

Guests take the clues home into their own case too. Danger levels stay with the house where they were opened.

**First times.** The first time ever you meet a kind of enemy is 5 caps, the first time you beat it 15, for good, even if nobody gets home. The results card says what the night was worth for the case, which level it opened and what comes next.

**Two kinds of money.** Dollars belong to the night: you spend them at bars, muggers take them. Bottle caps belong to you: nothing ever takes them away. Every $10 that gets home is a cap, a dare is 20, and the first time the crew brings home a new trophy everybody gets 25. The starting wallet no longer grows with what you banked before. Both modes pay caps.

**Secret dares.** When the crawl starts everybody gets one dare only they can read, never the same one twice in a row: get hit by a car, fall over four times, put a friend on the floor, floor two strangers, try the special at one particular bar, drink at four bars, go through four bins, walk home in something you found, be the last one home, get home hammered, carry the trophy yourself, drag a friend home, or stand next to the statue once it's awake. It pays the moment it's done and the crew only then hears what it was. If a friend is acting strangely, that's probably why.

**Last orders.** In the last minute before the bars close every new stop pays double. One more, or start walking?

**Upgrades (both modes).** The machine sells what stays for good. None of it makes you walk straighter. Personal upgrades cost your caps, belong to you and come along to other people's houses:

| Upgrade | Caps per level | What it does |
|---|---|---|
| Deep Pockets | 25, 60, 120 | $10 more in your pocket every night |
| Thick Skin | 35, 80, 150 | 15 more health |
| Quick Riser | 25, 55, 100 | Back on your feet 13% faster |
| First Round | 30, 75 | First drink at a bar each night half price, then free |
| Strong Back | 30, 65 | Drag friends home faster |
| Sock Money | 45 | Muggers only find half your cash |
| Salts in the Lining | 110 | One dose of smelling salts every night |
| Foghorn | 20 | Every drink ends in a burp the whole street hears |
| Prize Fighter | 35 | Whoever you floor goes down in confetti |

House upgrades are paid from the crew's money (saved with the host's house) by anybody at the machine, and work for everybody who is there that night: **Bigger Keg** ($150, 350: one more drink on the house), **House Kitty** ($200, 400, 700: everybody leaves with $5 more), **First-Aid Kit** ($250, 500: wake from a knockout with 15 more health).

**Gear and clothes.** The machine also sells gear, the wardrobe everything that's only for show (*Special pieces*). Try anything on before you pay. You wear one thing in each place. Gear changes how you play and always has a catch:

| Gear | Caps | Good | Bad |
| --- | --- | --- | --- |
| Roller Skates | 40 | Run 25% faster | You need three times as far to stop |
| Bunny Slippers | 60 | Searching is silent, rivals notice you half as far | 8% slower |
| Moon Boots | 90 | Jump twice as high | Every landing shoves your balance |
| Fanny Pack | 40 | $15 more every night | Muggers take all your cash, not 40% |
| Rubber Duck | 70 | Hits hurt 40% less | They push you half again as hard |
| Keg Pack | 150 | Jump again in the air to take off, every 5 seconds | The statue hears it |

The rest is for show: nine hats (15 to 120), five faces (10 to 35), five colours for your own clothes (20, solid gold 150) and three ways to fall over (30 to 75). A hat you found on the street goes over one you bought. Everything in the wardrobe stays free. A good night is worth 30 to 50 caps, so there's something new every night or two and the big things take a few. The prices are first guesses. Your own clothes, hair and colours stay free.

**Photos of the night.** A hidden camera follows everybody and keeps the best picture of each kind of moment: the theft, the escape, the statue right behind you, a car, a knockout, being dragged home, and one of the crew before it all started. Nobody is told. The morning after, the pictures come up one by one in the house with the time and a caption. Anyone can pick the one that goes on the fridge, otherwise the best one does. The fridge holds six, one per night, and stays between sessions on the host's machine.

Planned, not built: hot nights with small aliens, the nest at the end of a case, a copycat, spitters, a street parade as a twist, a finale on night 5, voice chat that fades with distance, combining two of the same tool in the garage, a buddy rope, upgrades for each tool, more rooms and trophies. The bigger change of direction, with the monsters and the trolley, is the next section.

Every kind of bar sells its own things (see *Bars*). The locker keeps its contents but stays shut. The numbers are first guesses and need playtests.

### The blackout

Once a night in Core Mode, in every city, the lights go out and something looks for you. The skin suits' rule ("don't be alone") goes on around it; this is the big moment on top. All numbers are first guesses.

| When | What happens |
|---|---|
| Early on | Small wrong things, funny first. Missing-person posters with the faces of people who are walking about ("STILL OWES ME $20"), and later the same posters say something else ("THAT ISN'T HIS WALK"). Claw marks on the skips. An empty skin by the bins. Somebody who stands too still behind you, and isn't there when you look again. A barkeep's remark. |
| 4¼–6½ min in, a different time each night | **Omens**, 20 s. The lamps dip in slow waves, the music sags, everybody stops and looks up at a roof. Something walks along it and stops to look at you. |
| +20 s | **The cut.** The power dies block by block toward home, a thud for each: lamps, neon, windows, traffic lights, bars, the glow in the sky. The cars have left or stand dark at the kerb. The glows over the bars, their music and the sign over home go too. |
| +30 s | **The last lamp.** One comes back on near you with somebody under it. The skin comes apart. You keep the camera and the controls all the way through. Then that lamp dies as well. |
| 90 s | **The hunt.** |
| After | The power comes back block by block and it runs off into the dark. Back home the TV shows only static. |

It never starts in the first minutes and never runs into last call.

**How dark.** So dark that it's hard to find your way: you make out a few metres round you and vague shapes beyond. No light in the city, no cars on the road, no trains, no cab if you whistle, no compass. You go by memory, by the shapes of buildings and by ear. In a storm there is a flash of lightning about twice a minute, and it shows you more than you may want.

**How it hunts.** It has no idea where you are; it finds out. You can read what it's doing from how it moves.

- **Prowling.** It doesn't come straight for you. It goes round you first, in and out of what you can make out, and you hear where it is: steps, claws, sniffing, louder as it gets closer.
- **Smell.** You leave a trail for about 25 seconds, longer when you're drunk, shorter in the rain. Nose down, it follows it.
- **Hearing.** Sprinting, falling, fights, breaking bottles and shouting (the ping) carry. It stands up, turns its head and goes to look. A bottle thrown the other way saves a friend.
- **Sight.** About 10 metres in front of it, further when you run. Behind its back, at a walk, you can leave.
- **Losing it.** It goes to where it last saw you, listens, then picks up the trail. A sober sprint just about outruns it. A drunk one doesn't.
- **A fair start.** It stares at you for a moment before it runs. Whoever joins in the middle of a hunt is left alone for the first 8 seconds.

Measured with it coming at you from 12 m (a handful of runs each): it notices after about 3 s. Stand still and it has you after 5.6 s, at a walk after 6.9 s. Sober and running nobody was caught, with 15 to 18 m between you after 10 s, and tipsy about 13 m. Properly wasted, everybody was caught, after 5 to 9 s.

**Hiding.** Skips, parked cars, bushes, portable toilets and the tables in bars, up to 40 a city. Press Interact to get in and out; you look out through the gap. When it puts its nose to the lid, hold your breath (Jump). You can't hold it for ever, a drunk hiccups, and it doesn't help if it saw you climb in. Two people don't fit in one place. Bars are no shelter by themselves: it comes in.

**Caught** is the usual knockout: it drags you off, a friend who takes hold of you makes it let go, and alone it drops you after a while. Never a game over.

**Not built:** a torch or phone light.

### Next: some of them aren't people

**Status: partly built.** The statue, the skin suits (don't be alone), the first alien's body and [the blackout](#the-blackout) are in Core Mode. The other monsters, blind start, loot multiplier and front-door defence below are plans. It changes the Core Mode run described above. The full game stays as it is. All numbers are first guesses.

> Some of the people in this town aren't people, and only drunk people can tell.

It should feel like a fun night out that goes wrong, not horror from the first minute. The drinking, the stumbling and the jokes stay. The monsters are what the night turns into.

**The run**

| Time | What happens |
|---|---|
| 0–3 min | You step out blind. The streets are calm, so grab everything. |
| 3–9 min | The first monsters show themselves, mostly to people who are on their own. |
| 9–12 min | Last call. The skins come off and everyone runs for home while the lamps go out behind them. |

**Starting blind.** No compass, bar names or distances. You find your way by looking: bars have neon, home has a sign you can see over the rooftops, and its street goes dark last. The clock is a watch you raise to check. Most of the boxes on screen go.

**Everything is worth something.** From the first second there is something to pick up: bottles, chairs, signs, tools, and the furniture and neon inside the bars. Small things go in your pockets. Big things take both hands, so you can't fight while you carry them. There are no material types to learn. At home each thing goes on one of two piles:

- **The sell pile** pays into the crew's money. (Written when there was a target; to be settled when it's built.)
- **The workbench pile** builds gear.

**Drinking multiplies the loot.** Drinks no longer pay by themselves. What you bring through the door is worth up to triple, depending on how drunk you are when you carry it in. Sober hands are safe, drunk hands are rich. This has to stay the biggest decision of the night, because it's what makes the game ours.

**The skin suits**

- **Sober**, everybody looks normal.
- **Drunk**, you see seams down their backs, eyes that blink sideways and arms that are too long. The friend who sees the truth is the one nobody believes.
- **Blackout drunk**, you also see a few that aren't real. Punch a suspect and you either expose a monster or start a fight with an innocent man.
- **They only change when you're alone.** They follow you between bars. With friends close by they keep pretending. On your own, the skin splits and something 3.5 metres tall unfolds.

Splitting up gets more loot and sets them off. That is the choice the crew keeps making all night.

**Last call.** The music stops. Everyone on the street turns to look at you, and the skins come off. Then it's a sprint home. The front door becomes a real doorway on the street, not a teleport, so you can defend it or run back out for a friend.

**The monsters.** They are aliens, and the skin suits are how they pass for people. Big, grotesque and different from each other. Each has one rule you can say in a sentence, and most of them need a friend to get you out.

| Monster | Rule |
|---|---|
| The skin suits | Don't be alone |
| The Statue (built) | Don't look away |
| The Conga: fused partygoers dancing down the street | Don't touch it. You're stuck dancing until a friend pulls you out |
| The Drain: long arms out of the manholes | Watch your feet. It's a tug of war for whoever it grabs |
| The Cab: a taxi with a mouth | Don't step off the kerb |
| The Bouncer: fills a whole alley | Takes two of you to beat, and guards the chest |

**No two runs alike, even in the same city.** Each night secretly picks two or three monsters, where they live, where the good loot is and which streets are blocked. Nobody is told. The only warnings are things you can see, like an open manhole.

**Splitting up and regrouping**

- Some jobs pull the crew apart, like one player holding a power switch while the others empty a shop across town.
- Heavy loot, rescues and the Bouncer bring everyone back together.

**The chest.** One a night: locked, heavy and guarded. You carry it home and open it together in the living room. It always holds something the crew has never had.

**The trolley.** A shopping trolley holds the crew's haul. The size of the pile shows how the run is going, and it tips over when somebody drunk takes a corner too fast.

**What goes.** Muggers and rival gangs mostly disappear. Ordinary people stay, because any of them could be a monster.

**Who decides.** The host picks the monsters, which people are wearing a skin, and when one of them changes. Each machine draws the seams from its own player's drunkenness, so two friends looking at the same person can see different things.

**Order of work**

1. **The Village only:** the blind start, loot everywhere, the two piles, the drink multiplier, the skin suits, and the sprint at last call to a real front door. The skin suit starts as a prototype that stretches the characters we already have.
2. **Play it.** Is grabbing things while drunk fun by itself? Is the skin suit scary? Only then a proper monster model, which is the biggest unknown: the statue only swaps between fixed poses, and these have to move well. (One alien body was built ahead of this order in December 2026 and does move well, so the unknown is smaller; the questions above still need a playtest.)
3. **After that:** the trolley, the chest and its guard, then the other monsters one at a time.

**Still open**

- Playing solo: you're always alone, so the skin suits need a different trigger.
- How far away a friend can be before you count as alone.
- What the jukebox, the goose, the dares and last orders turn into once drinks stop paying.
- Who can shut the front door, and what happens to anyone still outside.

### Bars

A new bar has to be worth the walk, so no two of the first eight in a city are alike. The seed deals the kinds, names, menus, goods and house nights.

| Kind | House special | What it does | Behind the bar (two of these) |
|---|---|---|---|
| Tiki bar | Volcano Bowl | Eruption: Dodge in the air to slam down and floor everyone near you | Shoes, Sandwich, Dice |
| Old pub | Old Ironside | Thick skin: hits shove you less than half as far, but still hurt | Sandwich, Jacket, Bat |
| Lounge | Velvet Hammer | Hammer hands: punches hit 45% harder | Belt, Dice, Salts, Pistol |
| Nightclub | Disco Fever | Fancy feet: dodge again almost at once, and further | Shoes, Salts, Belt |
| Biker bar | Road Rash | Freight train: a long sprint mows people down | Knuckles, Jacket, Bat, Rounds |
| Arcade | Extra Life | Your next knockout doesn't happen: up with 50 HP, once | Dice, Shoes, Sandwich, Salts |
| Cantina | El Luchador | Flying press: Dodge in the air into somebody | Knuckles, Sandwich, Belt |
| Laboratory | Moon Juice | Low gravity | Salts, Pistol, Rounds, Dice |

A special is only poured in its own kind of bar. It is a **house power**: it stays with you for the rest of the night and stacks with the others, whatever you drink next. Ordinary drinks still swap your one bottle move. With both air powers, Dodge flies you when you're steering and slams you down when you're not; a bottle move on Dodge (Dash, Heavy drop) goes first. Extra Life is used up by the knockout it saves you from.

**House nights.** Four in five bars have something on: *Happy hour* (drinks half price), *Big tipper* (your first drink earns $50 more), *Doubles* (every drink pours its traits twice) or *First one's free*. The blade sign, the welcome at the door and the menu say so, and after your first drink the barkeep tells you what's on at the nearest bar you haven't been to.

**Goods.** One of each per bar for the whole crew, so who gets the jacket is a conversation. Sandwiches and rounds don't run out. They last until the night ends.

| Item | Price | Effect |
|---|---:|---|
| Brass Knuckles | $14 | Punches hit 25% harder |
| Leather Jacket | $14 | 35% less damage |
| Running Shoes | $12 | Faster sprint, better stops and turns |
| Smelling Salts | $10 | Next knockout: up again in about two seconds with full health |
| Money Belt | $8 | Muggers find nothing |
| Loaded Dice | $10 | Bad street rolls get a second throw |
| Late-Night Sandwich | $7 | +60 health now, sober up a bit |
| Box of Rounds | $9 | 12 spare pistol rounds |
| Baseball Bat | $16 | Goes in your hands, and home with you |
| Pistol | $26 | Six rounds |

**What each kind sells in Core Mode.** Nothing is sold in two kinds, so finding a certain bar means something.

| Kind | Sells |
|---|---|
| Biker bar | Brass Knuckles $14. Baseball Bat $16, breaks after 8 solid hits |
| Old pub | Leather Jacket $14. Hot Pie $7, +60 health |
| Nightclub | Running Shoes $12. Glow Sticks $9, six to drop as a trail that lies there all night |
| Tiki bar | Tiki Torch $14 (two of them). A light that needs no power. The alien sees it from further off, and backs away from it once when it's close |
| Cantina | Firecrackers $12, three to throw; whatever is listening goes to look. Wrestling Mask $16, gets you out of one grab |
| Laboratory | Smelling Salts $10. Scent Spray $12, twice 40 seconds without leaving a trail |
| Arcade | Prize Machine $13 (two goes): one tool from any city |
| Lounge | Money Belt $8. The Buyer pays double for the find in your hand: $24 for a tool, $18 for a hat, $50 for a rare one |

Your first drink at each new bar also puts a $12 tip in your wallet, so there is something to spend at the next one.

The host checks range, stock and cash, takes the money and hands over the item. The room, menu and prices come from the seed on every machine. Only what has been sold and what each player carries is replicated, so late joiners find the same empty shelf. A leaving player's items go with them, and sold stock stays sold. A new night or city clears both. Use matching builds.

### Why get drunk

How sloshed you are **when you walk in your front door** decides what the night was worth.

| Level | From | Pay | House powers you wake up with |
|---|---:|---:|---|
| Sober | 0% | as earned | none |
| Buzzed | 25% | +25% | none |
| Drunk | 45% | +50% | the newest one |
| Hammered | 70% | +100% | the newest two |
| Blackout | 90% | +200% | all of them |

You wake up sober with those powers, so a run of messy nights builds a character and one failed night loses it all. Getting that drunk is also what makes the walk dangerous. Water and sandwiches are the other side of the bet: an easier walk for less pay. The panel under the crew's haul shows your level, what it pays and how far the next one is.

The host reads the player's synced sobriety at the home trigger, multiplies that player's unsecured stops, and stores the level (`NetworkPlayer.HomeTier`). Kept powers are derived from the replicated mix and level, so everyone and any late joiner sees the same. They survive a reroll in the briefing and are at stake again once the run starts. A leaving player's are gone. The bonus counts toward the crew target.

### Crew earnings and extraction

- Spend wallet cash on drinks. The first eligible order at a new bar earns $50 to carry, then $75, $100 and another $25 per additional stop. Each player has their own streak. A mixer costs $2 extra and adds $25 to that stop. The meeting bar, Water and Energy Drink never pay.
- Use Tab and click Track Home to navigate back early. Track Bars resumes the crawl. Last call always points home. Crossing home before sunrise banks your haul once and locks further purchases. At sunrise, any earnings still outside are lost.
- There is no target. Nights 1–5 have 6, 7, 8, 9 and 11 bars (Core Mode: always 5). Multiple players can earn at the same bar. The live total includes money still at risk.
- Each $150 you personally bank in the current session adds $5 to future wallets, capped at $60 personal bonus. Core Mode has no such bonus: see *Two kinds of money*. Scars and bedtime tasks remain future work.
- Lifetime earnings and discovered recipes persist on this device. They are records only. Wallet bonuses come from the current host session.

### Street encounters

The host first tries to place a different stop on each leg from the meeting door through the nearest unvisited bars (three fewer than the city has), then on the way home. The first planned street stop offers food, dice or a mystery can. The planner also aims to cover at least three quarters of sampled routes within nine metres. Short or obstructed streets can miss a stop. Players can take detours or skip encounters. Each stop resolves once for the whole crew until the next city. Street purchases use pocket cash and never count toward bar earnings.

| Sign | What happens |
|---|---|
| Green NIGHT BITES | Press E or Y near the cart for a free slice. Recover balance and up to 20 percentage points of sobriety. This can switch off a buzz-dependent effect. |
| Purple SIDE DEAL | Spend $3 with E or Y to replace your current mixer with the displayed Spark Dust or Jellybeans. Keep your drink move and trait levels. You need an existing mix and a different additive. |
| Gold HIGH ROLLER | Bet $5 from your wallet on a single fair die. Rolls 1–3 pay nothing, 4–5 return $8 and 6 returns $14. Payouts include the stake. At Chaos 1 the average net change is zero. Higher jackpots reward staying out. |
| Cyan MYSTERY FIZZ | Pay $4 for an equal chance at Pinball (IPA and Jellybeans), Roman Candle (Fireball and Spark Dust) or a bad can that knocks you down. Good cans apply the normal drink and replace the active move and mixer. |
| Red RIVAL CREW | The pair give a warning within 11 m. Get within 5.5 m in clear sight and they pursue you. Take another street, run or fight. |

### Crew chaos

Every crawl starts at zero. The whole crew shares the meter below the clock. Gain 1 point every ten real seconds, 2 per alcoholic bar order, 3 per bet, mystery can or rival encounter, 4 per hand-cast Fireball and 6 per pistol shot including flaming rounds. Staggering or dropping pedestrians with punches or objects adds 4 more, at most once per player per second. Getting home locks you out of adding trouble. Leaving the session never takes points away.

| Points | Level | Changes to unused stops |
|---|---|---|
| 0 | 1 · Low key | Standard street rules |
| 20 | 2 · Buzzing | Six pays $20 |
| 40 | 3 · Rowdy | Three rivals chase within 7.5 m. A fresh crew can appear on another block. |
| 60 | 4 · Wild | Good mystery cans give two pours of traits with one drink’s intoxication. Bad cans remain a one-in-three risk. |
| 80 | 5 · Mayhem | Six pays $28. Four rivals chase within 9 m. Another crew can appear. |

Level effects stack. Rival warnings start 5.5 m beyond chase range. A quiet night reaches Wild at 04:00. Reaching Mayhem takes trouble.

### Street fights

Ordinary bystanders keep their existing reactions. Grumpy pedestrians and rival crews fight back. Each fighter has two limits. **Poise** is how much pressure they can take before a knockdown. It recovers after 1.8 seconds without a clean hit. **Resolve** lasts across knockdowns within a fight. Break it and the fighter retreats after getting up.

| Fighter | Poise | Resolve | Pursuit |
|---|---|---|---|
| Grumpy pedestrian | 20 | 42 | 10 s / 12 m |
| Friend who steps in | 17 | 30 | 12 s / 14 m |
| Rival | 28 | 64 | 16 s / 17 m |
| Mayhem enforcer, fourth crew member | 38 | 88 | 16 s / 17 m |

A solid punch applies about 7.5 pressure. Punch pressure tops out at 12 before bonuses. Expect about three clean punches for most people, four for a rival and five or six for an enforcer. Weapons and projectiles can apply up to 22.4 before bonuses. At 62% of their poise limit, fighters get rocked. Their head snaps back, their upper body sways and they leave their guard down for a longer stagger. Crossing that threshold can interrupt a committed attack.

A fighter can flinch through light follow-ups and keep punching. Rivals brace briefly after a stagger. Repeat the same swing into a raised guard and they can counter immediately. Change angles or bait them into a miss. A real punch makes a sound as the hand leaves, while a fake is silent. A late sidestep or backstep can beat their aim. A miss ends the combination. Hit during follow-through or the short retreat for 50% more pressure.

**Reading a fight.** Opponents you fight show a plate over their head: HP, stun, the side they guard, and a red ring that closes until their punch lands. Your own HP sits beside the cash. A hit marker and damage number confirm every punch you land, and a red arrow points to whoever hit you.

**Punching and blocking.** Press a fist button and whip your view across your opponent. The faster the whip, the harder the hit, up to about three times a plain click, and its direction decides the swing: across for a hook, down for an overhand, up for an uppercut. A click without a whip is only a poke. Sober, a whipped punch lands about a tenth of a second after the press and steps in to close a short gap. Whip away from someone and you miss. Alternate hands and directions on the same target and the third whipped hit is a finisher. Hold Block to cover your front. It slows you to 60% speed. Every hit drains the guard, and an empty guard breaks and leaves you open. Raise it just before the hit for a perfect block, which staggers the attacker. Drink makes all of this slower and less accurate: at wasted, punches take well over twice as long to land, hit about a fifth softer, sail wide with your sway, and the perfect-block timing gets tighter.

**Moves.** What you are doing when you whip changes the punch. Each one has its own name on screen and carries on a combo.

| Move | How | What it does |
|---|---|---|
| Superman punch | Jump, then press and whip down | Fly onto someone up to about 4 m away. The hardest punch. Miss and you stumble, or land on your face when wasted |
| Dash punch | Dash, then press and whip | A heavy hit that carries the dash into them |
| Counter | Dodge, then press and whip | No wind-up, and you spring straight back in |
| Finisher | Third whipped hit in a row, switching hands | Hook, uppercut or overhand, by the direction of the last whip |
| Slide kick | Sprint, then dodge | Slide in feet first, under any guard. A fresh person stumbles, a worn-down one goes over. Counts toward a combo. Miss when wasted and you stay on the floor |
| Grab and throw | Hold Grab up close with empty hands, then press a fist and whip | They go the way you whipped, and knock over whoever is in the way. A click without a whip only pushes. Works on friends |

Fighters have to be worn down (about two punches for a grumpy local, more for rivals) before a slide or a throw takes them off their feet, and a fresh one shakes off your grip after a second and a half. Ordinary bystanders do go down from one good throw.

No single punch knocks a healthy person down. Drink makes every one weaker, and dashes and dives go where you sway.

**Every weapon gets worse with drink.** You start the night steady. The effect comes on early, at about 40% after two or three drinks and 60% at half drunk. The pistol, bat, fireball, thrown props, haymaker and clinch shove all go where your hand is swaying, up to about 10 degrees or more off your view. The weapon shows the sway, so you can wait for it to cross the target. Shots, swings and reloads take up to 1.7 times as long, and the bat draws slower, swings slower and overshoots.

Three clean strikes can floor a stationary player. Other rivals circle while one attacks, and overlap once there are three. Interrupt the attacker and the next one steps in about half a second later. Fighters can dodge wide swings, including a bat held back too long, and step in on a miss.

**When it goes wrong.** A fight is meant to pull the whole crew in.

- **Charges.** Give a fighter a run-up and they shout, plant their feet for 0.6 seconds and come at you flat out. It costs about 14 HP and puts you on the floor. They can barely steer, so sidestep late: they run past, trip or hit the wall. Kick them low or time a perfect block to stop them.
- **Haymakers.** Now and then a fighter hauls back for the big one: a pink ring, a shout and about a second of warning. It goes straight through a block and floors you for about 15 HP. Hit them first and it never lands. Step out of the way and they stumble past, wide open. A perfect block works too. Hiding behind your arms brings more of them.
- **Friends.** Hit one rival and the crew comes. Start on or floor anyone else and one to three people nearby may step in, more with three or more players or at Rowdy and above. They hit softer and lose their nerve sooner. Three or more against you surround you and don't take turns politely.
- **No breather.** Falling over doesn't end a fight. They stand over you, and if you stay there somebody puts the boot in: a foot goes up for half a second, then about 9 HP, twice at most per fall. **Dodge rolls you away** and gets you up sooner.
- **Hit back.** 60% of what a hit costs (35 HP at most) stays on your health bar in amber for a few seconds. Landing clean punches wins it back. Backing off loses it.
- **Furious.** Beat somebody to half health and they may snap instead of fading: faster, less rest, more haymakers, until the fight ends. Enforcers always do.
- **Nerve.** Put one down and another may run for it: arms up, weaving, usually falling over once. Enforcers never run. Drunk bystanders leave the same way.
- **Pockets.** Get knocked out during the run and whoever is closest goes through your pockets. It takes them 2.4 seconds, so a friend can stop it. After that they have 40% of your cash ($5 to $40) and 40% of the bar earnings you haven't brought home ($150 at most), and run for 38 seconds, falling over now and then. Everyone sees where the thief is. One solid hit or a tackle puts them down and the money goes back to whoever lost it. You never get more than was taken, so fighting never pays.
- **Get them up.** With a friend within 45 m a knockout lasts 10 seconds instead of 6. Hold **E** beside them for 1.4 seconds and they are on their feet, before the pockets are empty if you hurry.
- **Trouble markers.** The crew sees who is outnumbered, out cold or being robbed, and how far away.

### Cities (themes)
Each night is a different generated city, like Lethal Company's moons. A theme (`CityTheme` asset) sets the look and the rules of the layout: building heights and palette, lamp and neon colours, fog, how many parks and back alleys, parked cars, and the bar names. Later, themes also choose hazards, NPCs and bar specialties.

| Theme | Feel |
|---|---|
| **Neon Downtown** | Tall towers, wet asphalt, a neon sign on every door, lots of alleys. |
| **Old Harbour** | Low brick pubs, thick fog, warm lamps. |
| **College Town** | Low houses, more parks (the quad), cool white street lights. |
| _Ideas_ | Ski village (ice), Vegas strip, festival grounds, old town with canals, suburbia. |

**Layout:** a grid of blocks (4×4, roughly 175 m across) inside a ring road, closed in by boundary buildings. Blocks are rows of buildings (some split by a back alley) or a park. Bars are spread across the frontages; home is on the far side from the taxi drop-off. The host picks a seed and a theme. Every client builds the same city from them. The crew starts on the sidewalk facing the meeting bar. The host assigns a free slot to each joining player and releases it on disconnect. Elevated trains turn around at marked stops above the ring road. Their motion follows the shared clock, so late joiners see the current trip without a separate train state.

---

### Places and weather

No two sides of a city are alike. One is a waterfront with a pier. The others are broken up by a petrol station, ball court, scrapyard, churchyard, container yard or food court. Some streets have no cars: a night market, a block party, roadworks, a leafy mews, a beer garden. Streets curve and buildings stand at their own angle and distance from the kerb. Street encounters happen in these places first, with a kind that fits (rivals on the court, dice on the pier, a dealer behind the chapel).

The weather belongs to the night: wet, cold or dry, changing every couple of minutes (drizzle, rain, storm, snow, fog, wind). It is mood only and never changes grip or balance.

## 4. Drunk movement (the core mechanic)

Drunkenness is a single 0–1 value per player (sobriety, inverted). It doesn't take control away; it gives your control **momentum and wobble**.

- **One rule: your lean is momentum you didn't choose.** Your balance is a single lean (`DrunkPhysics`), and it's the only thing that moves you on its own. While you steer, you always go where you steer, but bent: the lean curves your path toward the side you're leaning and speeds you up or slows you (never to a stall). It distorts your movement and never fights it. Stand still and it shuffles you around on the spot. Everything that throws you feeds the lean and nothing else: smooth drunk nudges (stronger the drunker you are), your own momentum (stop hard and you pitch forward, turn hard and you lean out) and hits. No random foot stumbles and no hidden speed changes. Past about half drunk (or on drugs) your view is dragged off course too, and you walk where you look: you see it happen and can pull it back.
- **Push against the lean.** While you're moving, a lean past a small dead zone keeps growing and curves your path harder, so you have to correct it: steer a little against the lean to straighten out and stand back up. Straight against is a full correction, diagonal partial, sideways nothing. Steering with it is fast, but you keep lurching.
- **Standing still.** Let go of the stick and you sway and shuffle around the spot you stopped on. You never wander off into a wall by yourself.
- **Stagger and falls.** On your own you never go down. Staggers (past ~70% lean) and falls (100%) only come from impacts: getting hit, or running into something big at speed. A stagger wears off; fall and you play a fall, lie there, and get back up.
- **Momentum and the run-up.** Running is never the hard part: sprint in a straight line and you keep getting faster (more so the drunker you are), great for fleeing or chasing. The faster you go, the less grip you have, so the challenge is stopping, turning and not letting the sway carry you into a wall, a car or a lamp post at full tilt. Pulling back on the stick stops you faster than letting go. Drunk = lower acceleration and braking overall; turns lag and overshoot.
- **Readable.** Every drunk effect shows on the body before it moves you, and every one can be corrected with the stick.
- **Visuals.** A procedural layer on top of the character animation tilts the whole body from the ankles with the lean (it has to read: it's what moves you), tilts the head back toward level against it, lolls the head on a spring and throws the arms out for balance (the falling side reaches further). Screen effects are mild and steady until about half drunk; there's an accessibility slider for camera motion.
- **Properly wasted.** From 40% everything ramps up to a peak at 100%: two of everything, a smeared edge of view, heavy eyelids and long slow blinks, muffled sound, a gaze that slides away, a head that sinks and a view that rolls with the body. On your feet, long lurches heave you across your path every few seconds, the lean bends your path harder, you grip less, and running into something low trips you. Your heading itself is dragged off course, your view follows your hand late and swings past, and your legs answer the stick later. In blackout a 10 m walk ends about 9 m off line if you do nothing and about 1 m if you fight it. You still never fall over on your own, and the stick still corrects all of it.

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

**Built so far:** 100 HP. Fighters' punches and cars cost HP. Friends knock you over but never cost you HP. At 0 you are out for 6 seconds and wake with 50. Water and energy drinks give back 30, street food 40, and a new night refills it. Being drunk cuts the damage you take by up to 30%.

**Going down with friends around:** the first knockout of a night lasts 10 seconds, and a friend can shake you awake with Interact. From the second one you are out cold for 25 seconds and nobody can wake you. Your friends can wait it out or drag you.

**Dragging:** hold Grab beside a knocked-out friend and walk. You haul them by the nearest wrist or ankle at about half speed, and the weight pulls at your balance, more so when you're drunk. A second friend can take another limb, which is faster. Falling or staggering lets go. As long as somebody drags you, you stay under; once your time is up, Jump gets you back on your feet. Getting dragged through the front door counts as home and pays your earnings, but without the bonus for being drunk and without keeping any house powers.

The rest of this section is the plan.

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

### Current drink rules

At any bar, point at the actual bottle, glass or item on the shelf and press LMB or LT. The prompt forecasts intoxication and the next unlock. E opens the menu with mixers: click, or press 1–4 for the drinks. Alcohol counts once per person per crawl bar. Energy Drink and Water never earn bar credit.

Each vendor offers three drinks and Water. The meeting bar always serves Lager, Fireball Shot and Champagne. A crawl bar pours a strong one, an easy one and its house special, set by its kind (see *Bars* in §3). The most recent ordinary drink gives you one move immediately, even below the mix threshold. Changing drinks replaces the move and keeps your trait points. Water clears the move.

| Move | How to use it | Drinks |
|---|---|---|
| Fireball | Aim and press F / B / Circle instead of a haymaker. A fireball travels up to 18 m, hits the first obstacle, and knocks people or loose props away. Reload takes 2.5 s. | Fireball Shot |
| Hops | Hold Jump to keep bouncing each time you land. | IPA |
| Frozen slide | Dodge on the ground to skate several metres along the direction you chose. | Margarita |
| Long jump | Sprint into a jump to carry extra horizontal speed off the ground. | Long Island |
| Fairy wings | Hold Jump to keep climbing for the first 0.42 seconds of takeoff. | Absinthe |
| Heavy drop | Jump and press Dodge to plummet straight down. A hard landing can throw you off balance. | Stout |
| Double shot | Tap Jump twice more during a jump for two extra kicks upward. | Espresso Martini |
| Air dash | After takeoff, press Dodge (Ctrl / RB) once to burst along movement input or forward from idle. Walls still block you. | Whiskey, Tequila |
| Double jump | Press Jump again in the air for a second takeoff. This does not refresh a spent Superman punch. | Lager, Vodka, Rum, Energy Drink |
| Glide | Hold Jump while descending to slow your fall. Release to drop. | Champagne, Gin |

Each trait has four levels. A primary adds two points and a secondary adds one. Levels stay through the briefing and run. Each point contributes 10% of the full trait when sober, scaling up to 25% at full intoxication. Water reduces intoxication by six percentage points and takes one point from every trait. There is no timer.

| Drink | Price | Intoxication change | Primary | Secondary |
|---|---:|---:|---|---|
| Lager | $5 | +8 | Fearless | Social |
| IPA | $6 | +10 | Rowdy | Fearless |
| Stout | $6 | +12 | Fearless | Wobbly |
| Whiskey | $5 | +15 | Rowdy | Loose |
| Fireball Shot | $6 | +16 | Wired | Fearless |
| Tequila | $4 | +13 | Rowdy | Wired |
| Vodka | $5 | +14 | Loose | Rowdy |
| Rum | $5 | +12 | Loose | Social |
| Gin | $6 | +11 | Social | Loose |
| Champagne | $8 | +10 | Social | Wired |
| Absinthe | $9 | +19 | Wobbly | Wired |
| Margarita | $8 | +15 | Wobbly | Social |
| Espresso Martini | $9 | +18 | Wired | Rowdy |
| Long Island | $11 | +22 | All six +1 | — |
| Energy Drink | $4 | 0 | Wired | — |
| Volcano Bowl | $9 | +20 | Rowdy | Wobbly |
| Old Ironside | $8 | +16 | Fearless | Rowdy |
| Velvet Hammer | $10 | +17 | Loose | Rowdy |
| Disco Fever | $8 | +14 | Social | Loose |
| Road Rash | $8 | +18 | Fearless | Wired |
| Extra Life | $10 | +13 | Wired | Social |
| El Luchador | $9 | +17 | Rowdy | Fearless |
| Moon Juice | $9 | +15 | Wobbly | Loose |
| Water | $2 | −6 | All six −1 | — |

| Trait | Advantage | Impairment |
|---|---|---|
| Rowdy | Punch and throw harder | Missed attacks pull you further forward |
| Loose | Dodge and dash further | Braking takes longer |
| Fearless | Take less knockback | Lose grip on hard turns |
| Wired | Sprint faster | More frequent balance nudges |
| Social | Stronger countersteering for you and nearby friends | Bigger balance nudges for the drinker |
| Wobbly | Roll with incoming punches | Drift further with your lean |

### Mixes

At 40% intoxication or higher, every pair below activates when both traits reach two points. The effects modify existing actions automatically. Lose either requirement and the effect switches off. Crew bonuses include the drinker and allies within five metres. Overlapping copies of a crew bonus use the strongest one.

| Mix | Requirements | Effect |
|---|---|---|
| Bar Fight Turbo | Rowdy + Wired | Alternating punches against the same target build more power |
| Drunken Master | Rowdy + Loose | Circular windups add more power |
| Freight Train | Fearless + Wired | More speed with run-up, stronger running bumps into players and worse braking |
| Human Bowling Ball | Fearless + Wobbly | Longer ground dashes, stronger dashing bumps into players and a slower ragdoll recovery |
| Parkour Disaster | Loose + Wired | 22% faster takeoff and 45% harder landing impulses |
| Hold My Beer | Social + Fearless | Crew takes less knockback |
| Everyone's My Mate | Social + Rowdy | Crew punches harder |
| Boneless | Loose + Wobbly | Less incoming punch force and more lean drift |
| Absolute Liability | Two points in all six | All eight mixes, extra speed and power, much larger balance nudges |

Try Tequila, Espresso Martini and Vodka from sober. At 45% drunk, Rowdy 4, Wired 3 and Loose 2 unlock three mixes. Water brings you back to 39% and disables all three.

### Multiplayer

The owner aims Fireball through PlayerInputReader and requests a cast. The host checks the shooter, drink and cooldown, sweeps a sphere from the body, and resolves the first contact. The host handles pedestrians and prop damage. Player owners apply the hit using normal knockdown rules. Late joiners see the remaining flight and cooldown from the replicated launch and server clock. A shooter leaving removes the projectile. Switching drinks leaves a launched shot in flight and does not skip the cooldown. A fresh build resets both.

The host checks the vendor list and validates the order, takes cash, updates a server-written DrinkMix on the player and sends the drink ID to the owner for sobriety and wobble. The active move travels with DrinkMix. The owner tracks extra jumps, wing time and airborne dodges locally. A fresh takeoff sets new allowances. A fall or teleport cancels them. Joining peers receive the current move and motion without replaying inputs. Disconnect drops both. The owner simulates movement, hands and incoming reactions. Existing pose, velocity, dash phase and direction, sobriety and hit messages carry outcomes. The victim evaluates player bumps from replicated motion. Crew effects use current positions and replicated levels. Late joiners receive existing mixes and start with an empty one. Removing a player drops the mix and its aura. A fresh night or reroll resets the build. All clients need the same game version because the drink IDs and network state changed.

### Fictional mixers

At a crawl bar's counter, press E, then F / B or click Mixer before ordering to cycle Plain, Spark Dust and Jellybeans. A first purchase reveals that pairing. Future menus remember it. The next order replaces the mixer. These are immediate effects with no timer.

| Mixer | Base effect | Special pairings |
|---|---|---|
| Spark Dust | Faster sprint, weaker brakes and turns | Roman Candle brings Fireball reload to 1.3 s. Rocket Dash doubles dash range. Frozen Margarita slides twice as far and is difficult to stop. |
| Jellybeans | Bounce once on landing after a jump | Pinball gives IPA higher hops. Stout forces a strong rebound after its heavy drop. |

Both are drugs, and both cost you control even when you're otherwise sober. They come up over about six seconds, then roll in waves for as long as they're in your mix, stronger the more you've drunk. Either one makes every punch, block and weapon sloppier (as much as a couple of drinks). Water washes them out.

| Drug | What it does to you |
|---|---|
| Spark Dust | Your muscles twitch, your eyes jump to things that aren't there and the view never stops shaking. Hard, washed-out picture, tunnel vision, a pounding heart. |
| Jellybeans | The street rolls like a deck, dragging your heading and your balance from side to side. The colours turn and the picture swims. |

### Future substances and venue specialties

Delayed effects and specialized vendors remain design targets.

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
| Sprint | Left Shift | L3 |
| Short ground dash along movement, forward at rest | Double-tap Left Shift | Double-tap L3 |
| Jump (standing or running jump, by speed) | Space | A / Cross |
| Left punch (press and whip your view). Hold still first to swing the hand yourself | Left mouse | LT / L2 |
| Right punch (press and whip your view). Hold still first to swing the hand yourself | Right mouse | RT / R2 |
| Block (hold). Raise it just before a hit for a perfect block | Q | LB / L1 |
| Focus opponent (toggle with a fist raised) | G | D-pad down |
| Dodge in movement direction, backstep at rest | Left Ctrl | RB / R1 |
| Haymaker or equipped Fireball | F | B / Circle |
| Grab a prop with hands down, either fist button throws it | Hold R | Hold X / Square |
| Clinch a nearby opponent with a fist raised | Hold R | Hold X / Square |
| Drag a knocked-out friend | Hold R and walk | Hold X / Square and walk |
| Grab a person with hands down, then press a fist and whip to throw | Hold R | Hold X / Square |
| Slide kick, while sprinting | Left Ctrl | RB / R1 |
| Shove from the clinch | F | B / Circle |
| Interact (order at a bar / the bartender, close the menu) | E | Y / Triangle |
| Take nearest weapon or drop current one outside menus | 3 | D-pad right |
| Swing bat or fire pistol | Either mouse button | Either trigger |
| Reload pistol | R | X / Square |
| Fireball shot with pistol and Fireball equipped | F | B / Circle |
| Menu items | 1–4 | D-pad left / down / right |
| First / third person | V | R3 |
| Free the cursor (UI) | Tab | Select / View |
| Ping | Middle mouse | D-pad up |
| _Debug: sobriety −/+_ | `[` / `]` | — |

Jump, punch and haymaker are wired (`PlayerCombat`; hits knock the victim's balance and play a hit reaction; a drunk whiff lurches you forward). Ping works. Interact orders drinks. Grab picks up loose props (bottles, planks, pipes, cones, crates, chairs, stools) R.E.P.O.-style: they hang on a springy grip you whip around with the camera; either fist button throws. A hard enough hit knocks the victim down limp; props break.

---

### Current weapons

One shared pistol on a cyan stand and one maple bat on an orange stand appear outside the meeting bar each night. Walk to the desired stand and press 3 or D-pad right. Press again to drop it after recovery. Another player can pick it up with the remaining rounds. The holder gives up fists, prop handling and clinches while equipped. Use the weapon outdoors and aim with the centre dot. Aiming at an order on the shelf reserves the click for shopping.

- Tap LMB / LT to swing the bat from the right, RMB / RT from the left. For more control, hold the button and drag across with the mouse or right stick. On a wide draw the barrel lifts beside your shoulder and comes back down as you swing through the middle. Move up or down to change height. You can stop short, reverse or whip through the middle. Release without a sideways drag for a quick swing. The bat rebounds on the first contact, including walls and teammates. A slow push does no damage. A fast hit near the tip carries more force than one by the grip. Running forward and Rowdy increase knockback. A running miss throws the attacker off balance. The next swing needs at least 0.46 seconds from the start and the bat back at rest.
- The pistol has a six-round magazine, a 32 m range and 0.42 seconds between shots. Solid cover stops rounds. Gunfire alerts nearby pedestrians up to 23 m away. Recoil pushes harder at high intoxication. Shots and swings use the existing balance, ragdoll and prop damage systems.
- With Fireball active, press F / B to spend one pistol round on the travelling fireball instead of an ordinary shot. This uses both cooldowns. Spark Dust shortens the Fireball cooldown to 1.3 seconds. With the bat or an empty pistol, drop it to cast by hand.
- Carry a pistol near a cyan cartridge box outside every other crawl bar to collect six spare rounds, up to 18. Each box is shared and single-use. Press R or X to refill the magazine from reserves in 1.15 seconds. Reloading blocks shots and drops. Being knocked down interrupts it. Both ammunition counts travel with the pistol.
- Reach home before sunrise to store your equipped bat or pistol, even on a zero-earnings run. Use the locker in the house (or its button behind Tab) to cycle between empty hands, a bat and the most recently saved pistol. Starting empty keeps everything safe. A street weapon takes priority over a selection. The chosen weapon leaves storage at run start and must make it home again. Lockers persist on the same host.

### Proposed weapon progression

At the last bar, a teammate goes down outside. You have a pistol, one round and a full haul. Do you fire to buy time, risk drawing another group, or drop the gun to get your friend moving? Test that decision before building a large arsenal.

Compare the bat and pistol alongside the existing throwable bottle.

| Choice | Advantage | Risk on the way home |
|---|---|---|
| Empty hands | Clinch, shove or grab something immediately | Close contact |
| Bottle | Fast throw, easy to replace | Breaks on impact |
| Bat | Sweep several people away from a doorway | A wide swing can clip a friend. A miss pulls you off balance. |
| Pistol | Interrupt a threat across the street | Limited rounds. Gunfire alerts nearby groups and makes the return trip harder. |

**Crawl economy.** Try one carried weapon per player. Find weapons during the night or spend wallet cash that could buy a drink. A weapon carried home becomes a choice for a future loadout. A dropped weapon remains in the street. Missing sunrise loses the carried weapon along with unsecured earnings. Keep the crew payout tied to venue objectives so fighting pedestrians never becomes the best way to earn money.

**Build choices.** Strength helps recover from heavy swings. Handling shortens the time to settle after a shot. Neither removes intoxication. Give upgrades a tradeoff and let a sober rookie contribute. Rowdy already raises throw speed. Try these pairings next.

| Pairing | Benefit | Complication |
|---|---|---|
| Whiskey, Spark Dust and bat | A running swing sends a crowd sprawling | A miss carries you several steps past the target |
| Stout, Jellybeans and bat | A heavy landing clears space around a teammate | The rebound can take you out of rescue range |
| Fireball, Spark Dust and pistol | Add a splash effect to the current Fireball shot | Uses one round, shares the ability cooldown and draws extra attention |

**Controls and authority.** Keep grabbed props distinct from equipped weapons. Route actions through PlayerInputReader. Ordering, throwing, clinching, casting and firing must never consume the same press twice. Keep the owner's aim and swing responsive. The host checks possession, ammunition, recovery, collisions and shared outcomes. Victim owners apply knockback. Replicate current holder, remaining rounds, condition and cooldown to late joiners. Drop carried gear once on disconnect. Commit extraction once at home.

**First playtest.** Compare the same rescue with bare hands, bat and pistol in both views. Check that a wall blocks a shot, an ally can interrupt a swing, and the noise changes the route home. Repeat with a joining client and a disconnect during pickup. If everyone always takes the gun, revisit noise and scarcity before raising enemy health.

## 8. Look and feel

- **Setting:** night-time cities, one theme per night: dark asphalt wet with reflections, street lamps, saturated neon signs, lit apartment windows, fog. Bars must read from down the street (blade signs, coloured light spilling onto the sidewalk).
- **Characters:** stylized and expressive, readable from behind at a distance (currently a Mixamo placeholder; a unique art direction comes after the vertical slice).
- **Tone:** comedic, never cruel. Failure is funny.

---

## 9. Design principles

- **Clip-worthy first.** Every event, animation and physics interaction should be worth watching on a stream.
- **A clip explains itself.** A stranger watching ten seconds on mute should see what somebody wants and what's about to go wrong. Depth comes from the choices players make, not from more rules.
- **Greed is the difficulty slider.** Every extra bar makes you drunker and further from home; that choice should feel rewarding, never like a trap.
- **Scars tell a story, they don't block progress.**
- **Co-op comedy beats solo mastery.** The best moments come from friends failing together: dragging, shoving, catching each other.
- **The home phase is the personality layer.** Invest in animation and audio there.
- **Sway is the rhythm game.** Don't add separate rhythm minigames that break the flow of the run.
