# Coding wizard

Position creator, who tag [Coding-Wiz] (`setrole <you> coding`). No broad creator command path: no standalone
update, eval or qcs on the command line.

## Tools
- Staff of Creation, held in inventory (granted on promotion). The builder verbs work only while you hold it:
  `create room <dir> <file>`, `create npc|weapon|armor <file>`, `modify here|<file> <property> <value>`,
  `add exit <direction> <path>`, `add <npcfile> to here`, `delete <object>`, `about <file|here>`, `more <file|here>`;
  also `clone <path>` and `purge <id>`. The older form `build <verb> ...` still works.
- `review`: the apprentice coding queue (list, read, mark implemented).
- File tools: ed, cat, ls, cd, pwd, more; workroom.
- AetherMUD Studio's Area Editor: copy an area into a review project and export it for testing.

## Where you build
Inside your realm: /realms/<you>/area/room/, npc/, weap/, armor/; or a domain a domain wizard assigned to you.

## Rules (CLAUDE.md section 7)
- Rooms: ROOM (rooms.h); NPCs and objects in reset() with present() guards, never in create(), never in set_long().
- NPCs: /std/rifts_npc; Mega-Damage creatures set mdc_creature plus MDC and max_MDC.
- Weapons /std/weapon, armor /std/armour; containers set_max_encumbrance(n).
- No ambient messages in rooms; set_smell and set_listen text only on smell and listen.
- Stats come from an existing item or the owner's table, and an admin approves them. You do not promote staff or grant
  player skills.

## Read in game
help coding, help staff; www/qcs.html for the verbs.
