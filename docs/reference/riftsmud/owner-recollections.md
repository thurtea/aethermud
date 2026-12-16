# Owner recollections

Personal recollections, recorded 2026-11-18 from the owner's instructions and
`source-notes/RiftsMUD Memories.txt`. Unverified. Do not overwrite these with current behavior.

## Interface
- Exits bold green; room descriptions mostly plain.
- Radio green.
- OOC recalled as red-and-white.
- Tells blue.
- ASCII-bordered score and equipment displays; there were several score commands.
- Blue "thirst quenched" and "stoned" status indicators.
- Green power-armor HUD displays, similar to Dead Souls HUDs ("A Glitterboy power armor is standing here.").

## Characters
- Juicers healed rapidly (minutes), dragons more slowly (an hour or two), humans much more slowly. Exact rates unverified.
- Abilities included in a race/OCC were granted automatically when implemented.
- Other learnable abilities could require wizard assistance and consulting lists.
- Great Horned Dragons had MDC rather than ordinary HP/SDC.
- Metamorphosis changed appearance/race shape and allowed human-sized armor.
- Remembered spells/psionics: telepathy, Swimasafish, Windrush.

## World and items
- Splynn ocean rift: Sword of Atlantis.
- Rocky: rechargeable PPE armor talisman, recalled as 100 MD, activated from inventory, with race restrictions.
- Hidden black market reached near Rocky's, then west/north, knocking on a pillar.
- Black market stock recalled to include invisibility armor and net guns.
- Hydra/Windrush encounter, a pushable rock, and a jagged obsidian blade.
- PPE-charged metal hilt producing a temporary flame blade.
- Catacombs: Ghostly Katana of Soul Slaying, recalled as bypassing armor and damaging the appropriate body damage pool (MD or SDC).

## Moxim
- Interaction is `rift <target/destination>`, not payment through conversation.
- The command takes universal credits.
- Moxim speaks an incantation and opens a temporary rift.
- Players enter the rift manually; other players can use the same rift.
- Passing travel tests today does not establish historical fidelity.

## Falconry
- Trading a particular item to a shopkeeper could award a hawk.
- The hawk followed the owner and ate defeated enemies' corpses.
- Spoken commands had skill-dependent success. Recalled percentages are illustrative only, not approved formulas.

## Vehicles
- Owner recollection 2026-11-28: some vehicles required an access code to enter. The first character to
  enter one set a new code; later entrants had to know it. The EX-5 Behemoth worked this way. Not in the
  current lib (no code check in domains/Praxis/vehicles/ex5/, daemon/ex5_d.c or splynn_underground.c).
  Code length, whether the code can be changed or shared, and what a wrong code does are not recalled yet.

## Persistence and housing
- Most inventory persisted.
- Particular rare items/weapons may have intentionally dropped on logout.
- Housing/storage lockers are planned for Splynn, Camelot and possibly elsewhere (plan, see proposed-features.md).

## Historical contributors (attributed personal recollection, not verified authorship or measured completion)
- Owner recalls, from a conversation with their brother (a long-time wizard), that Chris completed roughly 30-35% of the conversion.
- Macgyver reportedly handled difficult OCC/RCC and MDC work.

## 2026-12-07: character creation and OCCs
Owner recollection, recorded word for word:

"With some rare exceptions, the only way to get an OCC was to first pick a race/RCC that could take one. In game there was a way to see the OCCs you qualify for if you meet the stat requirements. The Atlantean race/RCC could become a Sunaj Assassin if they knew the name of the clan Aerihman and picked that clan after making their character and getting in game. Character creation went: name/account name, password, email, starting zone, roll attributes (max 5 times), male or female, race/RCC, alignment. Then you were put into one of 3 starting zones (Splynn, New Camelot or Chi-Town) with the starting equipment, skills, spells, psionics and so on that you needed. Players used tell to ask wizards for the skills they wanted and to request an OCC. The pskills, sskills and skills commands show the skills you can pick from and the ones you have. I want the game master gone from character creation."

Owner decision the same day: no OCC step in character creation; staff assignment through occ.assign stays the way
OCCs are granted; players need to see what they qualify for and ask by tell. Internal note: the clan name above must
never appear in player-facing help or output.

## 2026-12-09: starting areas, the New Camelot garden and the Splynn catacombs
Owner recollection, recorded as given:
- Most starting zones had a low-level leveling zone nearby.
- New Camelot: the garden, with magic bush enemies as minor menaces. The garden had a fountain you could enter if
  you were wearing the right necklace; a hidden base with a bunch of rooms lay under it.
- Splynn: catacombs below the church, full of traps and other dangers, with a secret base in them.

Current lib, read 2026-12-09 (no change made):
- Garden: domains/newcamelot/areas/camelot_garden.c has the magic bushes (level 2, not aggressive, two per reset)
  and a fountain you can drink from. No necklace, no way into the fountain, no base below it.
- Catacombs: domains/Praxis/areas/splynn/catacomb_entrance, _hall, _chamber, _tomb (4 rooms, Ghostly Katana in the
  chamber), reached by a ladder from splynn_back_alley, not from a church. No traps, no secret base. No church room
  in Splynn was found.
- Not recalled yet (needed before building, not to be invented): the necklace's name and where it is found; what
  entering the fountain looks like; the hidden base's rooms, NPCs and purpose; the church's place in Splynn; the trap
  kinds and their effects; the catacomb base's rooms and who holds it.
