# Apprentice: coding track

Position apprentice, who tag [Apprentice]. Made by an admin with `makewiz`. You get a workroom, the ambassador file
tools, the cre channel, a reference book in your workroom and the apprentice kit. Your realm folders already exist:
/realms/<you>/area/room/, npc/, weap/, armor/.

## Your task
`kit`, option 1, choose `coding`. Option 2 shows the brief:
"Build one room and one NPC under /realms/<you>/area/ using ed/cat/ls, then submit paths for domain review and coding
check."
Draft the submission (the file paths) with option 3, submit with option 4, follow it with option 5.

## Rules your files must follow (CLAUDE.md, help coding)
- Rooms inherit ROOM (rooms.h). Clone NPCs and objects in reset() with present() guards, never in create(), and never
  describe them in set_long(); they show below the exits.
- NPCs inherit /std/rifts_npc. A Mega-Damage creature sets the property mdc_creature and the MDC and max_MDC stats.
- Containers use set_max_encumbrance(n).
- C89 style: locals at the start of a block, /* */ comments, a prototype for a function used before it is defined.
- Stats come from an existing item or the owner's table; never invent them.

## What happens to it
A domain wizard reviews it (`dominate` option 10); a coding wizard checks it in the coding queue (`review`). When it is
marked ready, an admin runs `setrole <you> coding`.

## Not yet
The building verbs (create, modify, add, delete; they need the coding role and the Staff of Creation), update, eval,
the domain tools and admin commands. You write files with ed only.

## Read in game
help apprentice, help kit, help coding, help staff.
