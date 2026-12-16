# Armor System: Live Deployment Checklist

Prepared 2026-11-16. **Nothing in this checklist has been run against the live MUD.** Run it only with the owner's explicit approval.

Paths below are relative to `~/servers/aethermud/nightmare3_fluffos_v2/lib` unless absolute.

Related documents:
- `docs/armor-system-research.md`
- `docs/armor-system-changes.md`

---

## 0. Current state: important

- All changed files are **already on disk in the live lib directory**. They were edited in place and tested on a separate copy (port 1222).
- The live MUD on port 1122 (PID 14337 at the time of writing) started **before** these edits. It is still running the old code from memory. So "deploying" means a backup plus a full restart; no file copying is needed.
- **Mixed-state risk until deployed:**
  - The changed daemons are preloaded, so they stay on old code until restart.
  - NPC and item blueprints (Griz, Marta, talisman, backpack) can be unloaded by `clean_up` (`time to clean up : 1200`) and later recompiled from the *new* files while the daemons are still old.
  - Effects of mixing: new Griz or spell code calling daemon functions that do not exist yet would degrade quietly (for example, spell armor giving no protection, or Griz refusing repairs). It would not crash.
  - No such errors were in the live logs when checked. **Deploy soon, or restore the backups until deployment** (section 6).
- Every file below is byte-identical to the tested version (`cmp` against the test copy, 2026-11-16).

---

## 1. Files that must be present on live

| File | Status | Activation |
|---|---|---|
| `std/user/autosave.c` | modified | **FULL REBOOT REQUIRED.** It is inherited by every player object. `update` does not affect connected or already-loaded players. |
| `daemon/rifts_combat.c` | modified | `update` works (daemon); full reboot covers it |
| `daemon/tattoo_d.c` | modified | `update` works; full reboot covers it |
| `daemon/rifts_spells_d.c` | modified | `update` works; full reboot covers it |
| `daemon/shop_d.c` | modified | `update` works (state reloads from `daemon/save/shops.o`); full reboot covers it |
| `cmds/mortal/_eq.c` | modified | `update` works; full reboot covers it |
| `cmds/mortal/_examine.c` | modified | `update` works; full reboot covers it |
| `domains/Praxis/monsters/weapons_vendor.c` (Griz) | modified | `update` plus re-spawn of the NPC (room reset or reboot) |
| `domains/Praxis/monsters/general_vendor.c` (Marta) | modified | `update` plus re-spawn of the NPC (room reset or reboot) |
| `domains/Praxis/equipment/armor_talisman.c` | modified | `update`; carried copies change on relog or reboot |
| `domains/Praxis/equipment/backpack.c` | modified | `update`; carried copies change on relog or reboot |
| `domains/Praxis/equipment/clothing/{shirt,pants,ring,necklace,goggles}.c` | new | no action (loaded on first use) |
| `doc/help/user/{armor,attack,repair}` | new | no action |
| `doc/help/user/{wear,remove,eq,worn,combat}` | modified | no action |
| `docs/armor-*.md` | new | no action (staff docs) |

Because `std/user/autosave.c` changed, **the only supported deployment is a full reboot** (`./mud.sh stop && ./mud.sh start`). A warmboot or `update` is not enough. Do not mix: partial `update`s on live without the reboot create exactly the mixed state described in section 0.

Verification checksums (sha256, first 16 hex characters) taken from the tested files:

```
5d44fc5e9971ae4a  daemon/rifts_combat.c
153381fe9a8e8723  std/user/autosave.c
e4216d3b38becabf  daemon/tattoo_d.c
db375c4d02eca264  daemon/rifts_spells_d.c
588dd5e5fae89e5a  daemon/shop_d.c
9f2bbb0dbca2c15d  cmds/mortal/_eq.c
92f7ada00951b45d  cmds/mortal/_examine.c
0d0c72a6a95cdc42  domains/Praxis/monsters/weapons_vendor.c
40946f02453bc1f0  domains/Praxis/monsters/general_vendor.c
8dd40b3df045cc07  domains/Praxis/equipment/armor_talisman.c
210159572baf25eb  domains/Praxis/equipment/backpack.c
1f38bf6bcf2396cf  domains/Praxis/equipment/clothing/shirt.c
09af448f96c3102e  domains/Praxis/equipment/clothing/pants.c
253401938bdd6da3  domains/Praxis/equipment/clothing/ring.c
5c5f8ba99dce1eab  domains/Praxis/equipment/clothing/necklace.c
9b9ad8d561220f1d  domains/Praxis/equipment/clothing/goggles.c
```

---

## 2. Safest deployment sequence (exact commands; do not run without approval)

```bash
# 1. Go to the project root and confirm the server state
cd ~/servers/aethermud
./mud.sh status                     # must show "Connections: 0"
# If anyone is connected, announce and wait. Do not stop with players on.

# 2. Verify the files on disk are the tested versions
cd nightmare3_fluffos_v2/lib
sha256sum daemon/rifts_combat.c std/user/autosave.c daemon/tattoo_d.c \
  daemon/rifts_spells_d.c daemon/shop_d.c cmds/mortal/_eq.c \
  cmds/mortal/_examine.c domains/Praxis/monsters/weapons_vendor.c \
  domains/Praxis/monsters/general_vendor.c \
  domains/Praxis/equipment/armor_talisman.c \
  domains/Praxis/equipment/backpack.c | cut -c1-16
# compare with the list in section 1
cd ~/servers/aethermud

# 3. Stop the live MUD (never use kill)
./mud.sh stop
./mud.sh status                     # must show it stopped

# 4. Back up the whole lib, including player saves and daemon saves
TS=$(date +%Y%m%d-%H%M)
mkdir -p ~/servers/aethermud/backups/predeploy-armor-$TS
tar -czf ~/servers/aethermud/backups/predeploy-armor-$TS/lib.tgz \
    -C ~/servers/aethermud/nightmare3_fluffos_v2 lib
tar -tzf ~/servers/aethermud/backups/predeploy-armor-$TS/lib.tgz \
    | grep -c 'secure/save/users/'   # sanity: player saves are in the archive

# 5. (No copy step: the changed files are already in the live lib.)

# 6. Start the MUD
./mud.sh start
./mud.sh status

# 7. Watch startup and runtime logs
tail -n 60 nightmare3_fluffos_v2/lib/log/runtime   # expect "Accepting connections on port 1122"
ls -la nightmare3_fluffos_v2/lib/log/errors/       # no new or updated files after the start time
tail -f nightmare3_fluffos_v2/lib/log/runtime      # leave running during the smoke test
```

## 3. Live smoke test (admin or test character)

Use an admin plus a `pt*` test character (password in `tools/playtest_create_chars.py`):

1. Log in the test character. Expect no errors, equipment re-worn, and `eq` showing the Armor / Eyes / Finger / Shield rows.
2. Check `help armor`, `help repair`, and `help combat` (it should mention "-10 HP" / "-20 MDC").
3. At Marta (Praxis general store): `list` shows shirt/pants/ring/necklace/goggles. `buy shirt`, `wear shirt`, `eq`.
4. At Griz (Monument Square): say `repair`, which lists prices. Then `repair <full armor>` should say "No work needed" with no charge.
5. As admin: `eval return "/daemon/rifts_combat"->armor_current(present("jacket", find_player("<tester>")))` returns a number with no error.
6. Quit and reconnect the test character. Check that equipment and the talisman charge (if carried) are unchanged.
7. Check `log/armor_legacy_mdc`. A read-only scan of all 16 live saves on 2026-11-16 found **no** character with MDC above max, so it should stay empty.
8. Confirm no new files in `log/errors/` and no new runtime errors.

If any step fails, follow section 4.

---

## 4. Rollback

The originals of every modified file (pre-armor versions, 16 files) are in:

```
~/servers/aethermud/backups/armor-2026-11-16/
  cmds/mortal/_eq.c                 cmds/mortal/_examine.c
  daemon/rifts_combat.c             daemon/rifts_spells_d.c
  daemon/shop_d.c                   daemon/tattoo_d.c
  doc/help/user/{combat,eq,remove,wear,worn}
  domains/Praxis/equipment/armor_talisman.c
  domains/Praxis/equipment/backpack.c
  domains/Praxis/monsters/general_vendor.c
  domains/Praxis/monsters/weapons_vendor.c
  std/user/autosave.c
```

```bash
cd ~/servers/aethermud
./mud.sh status                      # confirm 0 connections
./mud.sh stop
B=~/servers/aethermud/backups/armor-2026-11-16
L=~/servers/aethermud/nightmare3_fluffos_v2/lib
( cd $B && find . -type f ) | while read f; do cp -p "$B/$f" "$L/$f"; done
# optional: remove the new files
rm -f $L/doc/help/user/armor $L/doc/help/user/attack $L/doc/help/user/repair
rm -rf $L/domains/Praxis/equipment/clothing
./mud.sh start
tail -n 60 $L/log/runtime
```

If the problem is in player data (not code), restore the whole lib from the pre-deploy archive instead:

```bash
./mud.sh stop
cd ~/servers/aethermud/nightmare3_fluffos_v2
mv lib lib.failed-$(date +%Y%m%d-%H%M)
tar -xzf ~/servers/aethermud/backups/predeploy-armor-<TS>/lib.tgz
cd ~/servers/aethermud && ./mud.sh start
```

**Save compatibility after a code-only rollback:**
- The old loader reads record fields 0-4 and ignores fields 5-7, so saves written by the new code load cleanly.
- Ruined armor and talisman charge revert to the old behavior (full on reload).
- Player MDC is unaffected: fields never touched stats, and the legacy cleanup only ever lowered MDC to max_MDC, logged per character.

---

## 5. Post-deploy watch items

- `log/armor_legacy_mdc`: each line is one character's cleanup (name, MDC, max, removed, result).
- Player reports of items not re-worn after login (multi-limb or duplicate items).
- `log/shop_test_stall` and other stall logs for "Damaged or ruined armor cannot be stocked" refusals. These are expected.

## 6. If deployment is delayed

To remove the mixed-state risk without deploying, restore the 16 originals (section 4, file copy only, **no restart needed**). The running MUD keeps the old code in memory, and the disk will match it again.

The tested new versions of every file (code, help and docs, 27 files) are kept in `~/servers/aethermud/backups/armor-2026-11-16-new/` with the same relative paths. To re-apply before deploying, copy them back with the same loop as in section 4 using that directory, verify the checksums in section 1, then run section 2.

The other option is to deploy at the next quiet window.
