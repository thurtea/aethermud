# Sky and flight design (backlog, no code)

Status: design backlog written 2026-11-27 alongside emotes-20261127. Nothing here is built. Nothing is Accepted.

## What exists today
- `fly` (cmds/mortal/_fly.c) is a racial toggle. It needs the race flag "flight" (daemon/rifts.c), sets the property racial_flying, and prints "You spread your wings and take to the air." It does not change rooms. `fly off` or `fly land` ends it. A metamorphed dragon is told to revert first.
- The Fly spell is separate, and the casting batch keeps it: a caster without wings who types `fly` gets the spell (casting check C14).
- No room knows about the sky. Being "airborne" changes nothing else today.

## Races with the "flight" flag (from daemon/rifts.c)
godling, hawrk-duhk, hawrk-ka, gargoyle, gurgoyle, fire dragon, ice dragon, great horned dragon, thunder lizard dragon, dragon hatchling, common faerie, common pixie, frost pixie, green wood faerie, night-elves faerie, silver bells faerie, lyn-srial, mutant hawk (18 races).
Godling and lyn-srial have the flag but are not described with wings; the fly messages talk about wings for everyone. Needs owner.

## Proposed design (delegated defaults, owner may override)
1. Sky rooms. Each outdoor ground room gets one sky layer above it, made on demand as a virtual room keyed by the ground room path (no file per room). Indoor rooms (the room property "indoors") have no sky layer and refuse `fly up` with "There is no room to fly here."
2. Moving. While airborne, `up` from an outdoor ground room enters its sky room. Compass exits in the sky go to the sky room above the ground exit's target, only if that target is outdoors. `down` lands in the ground room below.
3. Looking. `look` in the sky shows a short sky description plus the ground room's short name. `look down` shows the ground room's long description and the living things there. From the ground, `look up` lists who is flying overhead.
4. Talking. `say` is not heard between sky and ground. `shout` and `yell` reach both. `tell` and telepathy are unchanged.
5. Flight ending. `fly off`, losing the flight flag (metamorph, polymorph), being knocked unconscious or dying, or the Fly spell expiring all end flight. The flier drops into the ground room below. Any falling damage needs an owner rule (see Needs owner).
6. Ranged attacks. Melee is only possible within the same layer. Between sky and ground, only ranged weapons, ranged spells and ranged psionics can target, using the same one-action-per-melee-round rule as casting-20261127.
7. Vehicles. Flying vehicles and power armor with flight use the same sky rooms. Ground vehicles cannot enter them.
8. Up exits. A room that already has a real `up` exit keeps it. The sky layer is reached with `fly up` there instead of `up`.
9. Staff. `teleport` and `locate` stay staff commands and work on sky rooms like any room.

## Sky and ocean as virtual rooms (owner direction, 2026-11-27)

The owner wants the sky and the oceans built as virtual rooms: generated on demand by the master object's compile_object apply, with no file per room. This section records how this lib and the driver handle that today, and the design rules that avoid the known pitfalls. It is a design only. No code has been written.

### How the driver does it (fluffos-2.9-ds2.08)

- When something loads a path whose .c file does not exist (or is a directory), the driver calls load_virtual_object, which calls the master's compile_object(path). The master must return an object. The driver renames that object to the requested path and marks it virtual, so file_name() and base_name() return the requested path and later loads of the same path find the same object.
- If an object with that name already exists, the driver destroys the new one and raises "Virtual object name duplicates an existing object name".
- Cleanup settings in bin/mudos.cfg: "time to clean up : 1200" and "time to reset : 1800" (seconds).

### How this lib does it today (secure/daemon/master.c, compile_object, lines 268 to 315)

- Player loading under DIR_USERS is handled first. Then the master picks a server: /realms/<who>/ goes to that realm's virtual/server, /domains/<dom>/ goes to /domains/<dom>/virtual/server, and estates go to the estates server.
- Finding, not changed: line 305 tests `file_size(tmp+",c") < 0`, with a comma instead of a dot. That file never exists, so the plain virtual/server branch is never used. Only the dotted fallback works: a path "<where>.<which>" is served by /domains/<dom>/virtual/<which>_server.c (or the realm equivalent), which is called with compile_object(<where>).
- Finding, not changed: if a dotted path is outside both /realms and /domains, tmp is left over from the earlier branch, or unset, before the `file_size(tmp+".c")` test. A sky or ocean design must keep every virtual path under /domains/<dom>/ so this branch is never reached.
- std/virtual.c gives a server a compile_object that clones the server's own file and calls set_virtual(path). std/virtual/compile.c does new() and then virtual_setup(last path component). Working examples: domains/Examples/virtual/exaA_server.c and exaB_server.c, with domains/Examples/virtual/README and explanation.t.
- The existing ocean rooms are ordinary files: domains/Praxis/areas/splynn/ocean/ocean_rift_floor.c, ocean_rift_deep.c and domains/Praxis/areas/splynn/ocean_rift.c. They stay as they are and become the fixed edges of the virtual ocean.

### Proposed design (delegated default 2026-11-27, owner may override)

- Paths: one dotted name per cell, for example /domains/Praxis/sky/x12y7z3.sky and /domains/Praxis/ocean/x4y9d2.ocean. These are served by /domains/Praxis/virtual/sky_server.c and /domains/Praxis/virtual/ocean_server.c, which use the dotted branch that works today, so master.c does not need to change. Fixing line 305 is a separate owner decision.
- Each server parses the coordinates, checks them against the map bounds from a daemon (sky_d / ocean_d), and builds the room. Exits to neighbouring cells are virtual paths too. The edges and the ground below point at real room files.
- All lasting state (weather, things dropped in the sky or sea, who is flying where) lives in the daemon, never in the room object, because rooms are cleaned up when idle.

### Pitfalls and the rule for each

1. A missing path must never cause recursive compile attempts. file_size returns -1 for a missing file and -2 for a directory. Both are non-zero, so `if(!file_size(x))` and `if(file_size(x))` are both wrong. Rule: test `file_size(x+".c") > 0` before any call_other to a server or a backing room, and return 0 when it fails. A server never loads a path inside its own virtual space from inside compile_object (no call_other or load_object on a neighbour cell). It only stores neighbour path strings as exits, so loading one cell can never trigger a chain of compiles. Out-of-bounds coordinates return 0, which the driver reports as a normal "no such object" failure.
2. A player logs out in a virtual room. std/user.c valid_start_room (line 1799) needs `file_size(path+".c") > 0`, so a virtual room is never saved as a start room. Today the player would come back at their old primary start or ROOM_START (/domains/Praxis/square). Rule: each virtual room names a real "ground return" room (the room directly below, or the nearest coast or dock), and the logout path uses it explicitly. On login the player arrives there, not mid-air or mid-sea.
3. A virtual room whose backing room is gone. A cell may point at a real room (ground below, a dock, an ocean edge) that was renamed or removed. Rule: check it with `file_size(path+".c") > 0` and load it inside catch(). If that fails, use a fixed fallback room per server (a real file) and log one line. Never error out of compile_object.
4. Cleanup of unused virtual rooms. std/clean_up.c destroys a room with no environment and no users in its inventory after the idle time (1200 s). That is the wanted behaviour, because cells are cheap to rebuild. Rule: no state is kept only in a room. Items left in an empty cell either fall to the ground return room when the cell is cleaned up (the sky) or are recorded in the daemon (the ocean), per the Needs owner line below.
5. Duplicate names. Two loads of the same path share one object, so a server must never clone a second copy for a path that is already loaded. Rule: rely on the driver's virtual load, and never new() a cell path by hand.

## Needs owner
- Falling damage when flight ends in the air: no source value, so none is proposed.
- Flight speed, altitude bands and any SDC or MDC cost of flight: no source values.
- Whether godling and lyn-srial use the wing messages.
- Whether weather or night blocks flight for any race.
- Whether NPCs fly, and which ones.
- Whether to fix master.c line 305 (",c" instead of ".c") so the plain virtual/server branch works. The design above does not need it.
- What happens to items left in an empty sky cell (fall to the ground below, or vanish) and in an empty ocean cell (sink to the floor room, or be kept by the ocean daemon).
- Map bounds and cell size for the sky and each ocean.
