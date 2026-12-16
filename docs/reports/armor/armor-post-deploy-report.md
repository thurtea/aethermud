# Armor System: Post-Deploy Report

- **Deployment:** 2026-11-16 19:43:07 AST (stop 19:42:48, PID 14337 → 58294, port 1122).
- **Review at:** 2026-11-16 21:43 AST, uptime 1h59m. This is the review done in-session, not after a full 24 hours. Repeat sections 3-4 later for a true 24-hour window.

**Overall verdict: DEPLOYMENT SUCCESSFUL. No armor, save or combat errors. Two minor pre-existing errors are logged, with hotfixes recommended for approval.**

## 1. Files deployed

All 24 were checksum-verified against the tested versions before the stop:

| Group | Files |
|---|---|
| Code (11) | `daemon/rifts_combat.c`, `std/user/autosave.c`, `daemon/tattoo_d.c`, `daemon/rifts_spells_d.c`, `daemon/shop_d.c`, `cmds/mortal/_eq.c`, `cmds/mortal/_examine.c`, `domains/Praxis/monsters/weapons_vendor.c`, `domains/Praxis/monsters/general_vendor.c`, `domains/Praxis/equipment/armor_talisman.c`, `domains/Praxis/equipment/backpack.c` |
| New items (5) | `domains/Praxis/equipment/clothing/{shirt,pants,ring,necklace,goggles}.c` |
| Help (8) | `doc/help/user/{armor,attack,repair,wear,remove,eq,worn,combat}` |

**Backups:**
- Pre-deploy full lib: `~/servers/aethermud/backups/predeploy-armor-20261116-1942/lib.tgz`
- Code originals: `~/servers/aethermud/backups/armor-2026-11-16/`
- Tested new versions: `~/servers/aethermud/backups/armor-2026-11-16-new/`

## 2. Live combat verification

All 11 tests PASS. See `docs/armor-live-combat-verification.md` for exact values and messages. Reboot persistence was verified on the byte-identical test copy only, since no live restart was permitted.

## 3. Log review (19:43 → 21:43)

| Check | Result |
|---|---|
| MUD running, no unexpected restarts | Running continuously since 19:43:07; `log/crashes` has no entry after the planned 19:42:48 stop |
| Compile / update errors | None; `log/errors/` has no file changed since deployment |
| Armor-related combat errors | None from armor code (see the two pre-existing errors below) |
| Save/load errors | None; 6 test characters logged in and out repeatedly, with old-format (5-field) and new (8-field) records, cleanly |
| Duplication / missing objects | None observed; every armor, talisman and clothing item came back once, with consistent values |
| Talisman | Consistent: charge carried across relog exactly (16 → 9 after a 7 absorb); 0 persisted; no errors |
| Vendors / shop | Marta sales and Griz repairs/quotes ran many times with no errors; no stall activity |
| Legacy-MDC cleanup | `log/armor_legacy_mdc` does not exist: **no removals** (matches the pre-deploy scan: 0 eligible characters) |
| Unexpected armor state changes | None: no armor became ruined, repaired, duplicated or full except through the expected combat or repair |

### Errors (exact excerpts from `log/runtime`)

Neither error is caused by the armor change: the code involved is unchanged from before deployment.

```
*Value being indexed is zero.
Object: /daemon/rifts_combat at line 722
'heart_beat' at /domains/Praxis/monsters/coalition_grunt#63 (/std/monster.c) at line 105
'npc_round_active' at /daemon/rifts_combat at line 722
```

- Cause: `rifts_round_data` is created lazily by the first player combat round. An NPC heartbeat calling `npc_round_active()` before then indexes 0.
- The function is byte-identical to the pre-deploy version.
- It occurred once.

```
*Bad argument 3 to message()
Expected: string or array or object Got: 0.
Object: /domains/Praxis/equipment/cp40_laser#168 (/std/weapon.c) at line 141
'equip' at /domains/Praxis/monsters/coalition_dead_boy at line 70
'force_me' at /domains/Praxis/monsters/coalition_dead_boy (/std/living.c) at line 167
'cmd_wield' at /domains/Praxis/equipment/cp40_laser#168 (/std/weapon.c) at line 141
```

- It occurred twice (cp40_laser#168, #296).
- Cause: NPC `equip()` runs from `call_out("equip", 0)` in `create()`, before the NPC is placed in a room, so `environment(player)` is 0. Wield aborts after attaching the weapon but before marking it wielded.
- Files unchanged by the armor work. This is the likely reason the test-zone grunts fight unarmed.

Timestamps: `log/runtime` does not stamp entries. Both errors appeared between 19:43 and the file's last write at 21:34 (no such lines at startup).

## 4. Player-facing issues

- **None from the armor system.**
- **Pre-existing:** the test-zone grunts fight unarmed instead of with their CP-40 rifles.

## 5. Recommended hotfixes

1. **`daemon/rifts_combat.c` `npc_round_active()`:** APPROVED and applied on disk 2026-11-16 at 22:50 AST. See section 6. **It is not yet active in the running live MUD.**
2. **NPC wield on spawn** (`coalition_grunt.c`, `coalition_dead_boy.c`):
   - either defer `equip()` until the NPC is in a room (e.g. `call_out("equip", 1)`, or equip from the room's `reset()` after the move),
   - or guard `std/weapon.c:139-141` with `if(environment(player))`. That is a `/std` change, so it needs a reboot. The NPC-file option is preferred.
3. **Later (queued earlier, not urgent):**
   - vendors pay full half-price for ruined armor
   - `rifts_lives` not saved
   - floor and dimensional-pocket items do not persist
   - the 2-level container save depth

## 6. Hotfix 1: null combat-round data in `npc_round_active()`

- **Approved:** by the owner, 2026-11-16.
- **Applied on disk:** 2026-11-16, about 22:50 AST.
- **Reason:** `rifts_round_data` is created lazily by the first player combat round (line 603). Before that, an NPC heartbeat calling `npc_round_active()` (from `std/monster.c:105`) indexed 0 ("Value being indexed is zero", line 722). An error inside heart_beat can stop that NPC's heartbeat.

### Exact change

One line added; nothing else in the file changed.

```
     if(!player || !objectp(player) || !(int)player->is_player()) return 0;
+    if(!rifts_round_data) return 0;
     data = rifts_round_data[player];
```

| | sha256 (first 16) |
|---|---|
| Before (deployed armor version) | `5d44fc5e9971ae4a` |
| After | `ac4469b8bd139cb3` |

- `rifts_round_data` is still not initialized globally; the lazy creation at line 603 is unchanged.
- No round data means no active round, so the function returns 0. That matches the existing `if(!data) return 0;` result for a player with no entry.
- Original saved at `~/servers/aethermud/backups/hotfix-npc-round-20261116/rifts_combat.c.orig`.

### Verification (isolated test copy, port 1222, byte-identical file)

| Step | Result |
|---|---|
| Reproduced before the fix | Fresh boot: a direct call raised "Value being indexed is zero ... line 722". So did the grunt's own heart_beat (`coalition_grunt#22 (/std/monster.c) at line 105`), matching the live trace exactly |
| `update /daemon/rifts_combat` | "/daemon/rifts_combat: updated and loaded." No compile errors, no runtime errors |
| Same reproduction after the fix | `npc_round_active()` returned 0 with no round data. The grunt then fought for 20+ seconds through its heartbeat: **no error** |
| Player attacks NPC | "You hit Coalition grunt.", "You scratch Coalition grunt." |
| NPC attacks player | "Coalition grunt scratches you.", "hits you ineffectively", "glances off your armor" |
| Armor absorbs before SDC/HP | Jacket "absorbs 2 SDC (28/30)", "absorbs 4 (24/30)", "absorbs 3 (21/30)"; body SDC/HP unchanged |
| Absorb order | MD hit absorbed by the talisman first ("The talisman absorbs 100 MDC"); jacket untouched |
| SDC armor ruined | 25 SDC hit: "absorbs 21 SDC (0/30)", "is ruined and no longer protects you", "4 damage gets through to you" (SDC 15 to 11) |
| MDC armor ruined | Sunaj armor 5/40: "absorbs 5 MDC (0/40)", ruined; the next 200 MD hit went to body MDC (300 to 100) |
| Runtime log after update | Empty: no new errors |

### Live status

- **The patched file is on the live disk, but the running live MUD has not loaded it.**
  - Activation needs an in-game `update /daemon/rifts_combat` by a live admin (thurtea or splynncryth). That is update-safe, with no reboot needed. The only side effect is that in-progress combat round timers reset.
  - The fix also loads automatically at the next normal reboot.
  - There is no admin access on live in this session, so the update could not be run, and no reboot was done (none is required).
  - `rifts_combat` is preloaded and never cleaned up, so it will not pick up the file on its own.
- **Live MUD:** still running, PID 58294, uptime 3h11m, 0 connections.
- **Recurrence:** the live `log/runtime` still shows 1 occurrence total (unchanged since 21:34). Live recurrence after activation cannot be checked until the update or a reboot. On the test copy it did not recur.

## 7. NPC weapon-wield investigation (no fix applied yet)

Investigated on the test copy (byte-identical files). There are two separate problems:

1. **The `message()` error comes from the blueprint, not a spawned NPC.**
   - The trace shows `coalition_dead_boy` with no `#N`. The first `new()` loads the blueprint, which runs `create()` and its `call_out("equip", 0)`. The blueprint never enters a room.
   - Spawned clones are placed in the same execution (`new(...)->move(room)`), so they are already in their room when `equip()` runs.
   - Every spawned Dead Boy wielded its CP-40 (`query_wielded()` returns `cp40_laser#13`, `#17`).
   - Minimal fix: `if(!environment()) return;` at the top of `equip()`. This changes no combat behavior.
2. **Grunts are unarmed because they cannot carry their gear.**
   - Grunt max encumbrance is 800, set by NM3 strength 4 at 200 per point. The CP-40 has mass 1100 and the grunt armor 2000, so both `move()` calls return 1 (MOVE_NOT_ALLOWED) and the items are left in limbo.
   - Grunt inventory is empty, and `equip()` has nothing to wield.
   - The same limit means Dead Boys (cap 1200) carry the rifle and clip (1200) but **never receive their 2500-mass Dead Boy armor**.
   - Fixing this (for example with `set_max_encumbrance()` before the items are moved) would arm aggressive grunts in the newbie test zone with a mega-damage CP-40 and give Dead Boys extra armor. That is a **combat balance change**, so it needs an owner decision and is not applied.

## 8. Hotfix: Dead Boy `equip()` environment guard (2026-11-17 14:20 AST)

**Approved scope:** only the logging fix from section 7, item 1. Nothing about combat balance, carry capacity, weapons, armor, or the armor system was changed.

- **File:** `domains/Praxis/monsters/coalition_dead_boy.c`
- **Backup:** `~/servers/aethermud/backups/deadboy-equip-guard-20261117-1420/coalition_dead_boy.c`
  - Original sha256: `d0507686…cefa46`
  - New sha256: `4f8f6f68…adf59`
- **Change:** one line added.

```diff
 void equip() {
+    if(!environment()) return;
     force_me("wear dead boy armor");
     force_me("wield rifle in right hand");
 }
```

- **Reason:** the blueprint (master copy) runs `create()`, which schedules `call_out("equip", 0)`. The blueprint is never placed in a room, so `cmd_wield` calls `message()` with a 0 environment, which logs `Bad argument 3 to message()`. Clones are already in a room when `equip()` runs, so the guard does not affect them.

### Verification on the test copy (port 1222)

| Check | Result |
|---|---|
| Negative control: original file + `update` | Reproduced `Bad argument 3 to message()` at `equip` line 70 |
| Fixed file + `update` | `updated and loaded`, runtime log empty |
| `equip()` called directly on the blueprint | Returns cleanly, no error |
| Spawned Dead Boys | All 3 clones at the checkpoint wield their CP-40 (`query_wielded()` is non-empty); a fresh clone printed "CS soldier wields a CP-40 pulse laser rifle." |
| Player vs grunt (test_zone, 20 s) | Grunt attacks land ("scratches you"); damage reaches the player |
| Player vs Dead Boy (checkpoint, 25 s) | "CS soldier hits you"; MD damage reaches body MDC (68 to 59; the test character's worn armor was a leftover ruined suit) |
| Intact MDC armor, 15 MD hit | "Your sunaj assassin armor absorbs 15 MDC. (25/40)"; body MDC unchanged (44/300) |
| Intact SDC jacket, 12 SDC hit | "attack glances off your armor" (A.R. check); SDC/HP unchanged |
| Runtime log across all of the above | No new errors |

Note: on the test copy only, test characters `ptarmsdc` and `ptarmmdc` had their leftover ruined armor removed and now wear intact spares.

### Live status

- The patched file is on the live disk. The live MUD was **not** updated or rebooted, because this session has no admin access on live.
  - The live Dead Boy blueprint already ran its old `create()`. Any future load of the blueprint compiles the fixed file, after a clean-up, a reboot, or `update /domains/Praxis/monsters/coalition_dead_boy`. So the error path is closed without further action.
  - An optional admin `update` of that file is safe and only reloads the blueprint. Existing clones are unaffected.
- **Live MUD health:** PID 58294, up 18h44m at 14:27, port 1122 listening.
- **Recurrence:** the live `log/runtime` holds 2 occurrences total (cp40_laser#168 and #296), both from before the fix. No new entries since 2026-11-16 21:34, and no new files under `log/errors` or `log/catch`.
- **Still pending (unchanged):** the `npc_round_active` null guard (section 6) is not active until `update /daemon/rifts_combat` or a reboot.

### Intentionally unchanged

Grunt and Dead Boy carry weight and arming are **intentionally unchanged** pending a balance decision:
- Grunts stay unarmed (cap 800 < CP-40 1100 / armor 2000).
- Dead Boys keep the CP-40 but still never receive their 2500-mass armor.
- No carry-capacity, weapon, armor, stat, or aggression change was made.
