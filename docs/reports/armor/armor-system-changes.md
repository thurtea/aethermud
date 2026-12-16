# Armor System Changes (2026-11-16)

This is a minimal repair of the existing Rifts armor system, based on `docs/armor-system-research.md` and the owner-approved design decisions. It is not a combat rewrite. The AR rule and the 1:1 MD-to-SDC scaling are unchanged.

**Status:** implemented and tested on the isolated scratch copy (port 1222). The live server is **not** deployed yet. `std/user/autosave.c` changed, so deploying needs a full reboot (`./mud.sh stop && ./mud.sh start`).

Paths are relative to `nightmare3_fluffos_v2/lib`.

---

## 1. Files

### Modified

| File | Change |
|---|---|
| `daemon/rifts_combat.c` | Armor state API, body-armor selection, ruin/repair, temporary protective fields, talisman hook, combat messages. Rewrote the armor parts of `apply_rifts_damage()` and `apply_vehicle_mdc_damage()`. **Removed:** `find_worn_armor()`, `init_armor_hp()`, `destroy_armor()`. |
| `std/user/autosave.c` | Append-only save fields (SDC wear, broken flag). Restores the broken state on load. Re-wear now targets the exact saved object and handles rings (limb choice). Added `rifts_wear_on_any_limb()`. Includes `<daemons.h>`. |
| `cmds/mortal/_eq.c` | Real capacity values plus `(broken)`. Body armor always shows under Armor; helmets go to Head even with `rifts_slot "armor"`. New Eyes / Finger / Shield slots, several items per slot, extra slots listed, long names fitted to the column. |
| `cmds/mortal/_examine.c` | Shows the real condition plus "(ruined: needs repair)". |
| `domains/Praxis/monsters/weapons_vendor.c` (Griz) | Repairs ruined armor. Single MDC/SDC flow using the daemon API. "That's not armor" message. Refunds if the repair fails. |
| `daemon/tattoo_d.c` | Armor tattoos create a temporary field instead of raising MDC/max_MDC. Login cleanup of the old armor-tattoo MDC leak. |
| `daemon/rifts_spells_d.c` | Armor of Ithan, Energy Field and Invincible Armor create temporary fields instead of raising MDC. Their end and Negate Magic remove the field. A second end call is a no-op. |
| `doc/help/user/wear`, `remove`, `eq`, `worn`, `combat` | Updated for the new behavior. |

### Created

| File | Purpose |
|---|---|
| `domains/Praxis/equipment/clothing/shirt.c` | Shirt slot example (15 cr) |
| `domains/Praxis/equipment/clothing/pants.c` | Legs slot example (20 cr) |
| `domains/Praxis/equipment/clothing/ring.c` | Finger slot example (25 cr). `wear ring on left hand` / `right hand` |
| `domains/Praxis/equipment/clothing/necklace.c` | Neck slot example (30 cr) |
| `domains/Praxis/equipment/clothing/goggles.c` | Eyes slot example (25 cr) |
| `doc/help/user/armor`, `attack`, `repair` | New help topics |
| `docs/armor-system-changes.md` | This file |

The clothing items are cosmetic: AC 0, no capacity fields, not body-armor types. They never absorb body hits.

### Deleted

None. No legacy armor files were touched.

---

## 2. Behavioral rules implemented

### Protection order on every hit
(`apply_rifts_damage`, and the same order in `apply_vehicle_mdc_damage`)

1. Existing pre-checks are unchanged:
   - elemental immunity
   - an SDC attack against an MDC being scratches its SDC buffer or bounces
   - auto-parry and auto-dodge
   - damage roll
2. **Protective fields:** tattoo and spell armor. Temporary pools that absorb any damage 1:1, for MDC **and** SDC characters.
3. **Armor talisman** (carried in inventory, not worn): absorbs **mega-damage attacks only**, as its description says.
4. **Body armor:** the absorbing layer.
5. **Body:** MDC beings lose MDC (≤0 unconscious, ≤-20 dead). SDC beings lose SDC, then `rifts_hp` (≤0 unconscious, ≤-10 dead). Unchanged thresholds.

### Body armor selection
- Only armor whose type is `body armour`, `armour` or `jacket` absorbs general body hits.
- Helmets (`head armour`, `helmet`), shields, clothing and accessories never do. MDC helmets are reserved for a future called-shot system.
- If several worn, unbroken body-armor pieces carry the right flag (`mdc_armor` for MD, else `sdc_armor`), **the one with the highest maximum capacity absorbs first** (the outer layer, e.g. a suit over a jacket). Ties keep inventory order.
- Ruined pieces are skipped. A worn ruined suit lets a working jacket underneath take the hit.
- An SDC character wearing an unbroken MDC suit is hit by an SDC weapon: it bounces (unchanged). Fields are not drained by that bounced hit.

### Absorption
- The armor absorbs `min(damage, current)`.
- The rest of **that same hit** carries through to the body: MDC for MDC beings, SDC then HP for SDC beings, 1:1.
- **SDC armor + SDC weapon:** the AR rule is unchanged. `d20 < AR` is a glancing blow and nothing takes damage.
- **SDC armor + MDC weapon:** the armor is ruined outright (it stays worn) and the full hit reaches the body. Previously it was zeroed, stayed "worn", and refilled on the next hit.

### Ruined (broken) state
- The armor stays **worn** (no longer dropped to the floor).
- Capacity is set to 0 and the `armor_broken` property is set to 1.
- It is renamed `ruined <name>` with short `a ruined <short>`, and gains the ids `ruined armor` and `ruined <name>`.
- The original name and short are kept in `armor_orig_name` / `armor_orig_short`.
- It absorbs nothing. It never refills on hit, remove, re-wear, drop, get, save, quit, relog or reboot.
- `armor_current()` treats "0 and not broken" as never-initialized (full). Only "broken" means empty. This removes the old 0 = full ambiguity.

### Temporary protective fields
- Stored in the static `armor_fields` property (not saved), as key → `({ remaining, expire_time, label })`.
- Keys used:
  - `tattoo:<location>` (e.g. armor of ithan, shadow armor, turtle tattoos)
  - `spell:ithan` (30), `spell:energy_field` (100), `spell:invincible` (200)
- A field ends when:
  - its owner's timer expires (the existing call_outs), or
  - Negate Magic removes it, or
  - its expire time passes (absorb skips expired entries even if a call_out was lost), or
  - the player logs out (static property).
- Fields never change MDC/SDC/HP stats.
- **Migration:** on login, `tattoo_d` undoes any leftover from the old tattoo code (`tattoo_field_<loc>` > 0 meant the bonus was still added to MDC/max_MDC). It subtracts that bonus, sets the env to 0 and clears the stale active entry.

### Public daemon API (`RIFTS_COMBAT_D`)
- `is_body_armor`, `armor_is_broken`, `armor_unit`, `armor_max`, `armor_current`
- `label_ruined`, `break_armor`, `repair_armor`
- `add_armor_field`, `remove_armor_field`, `query_armor_fields_total`

---

## 3. Save format (append-only)

`__KeptItems` record, in `std/user/autosave.c`:

| Index | Field | Status | Default when missing |
|---|---|---|---|
| 0 | file | existing | n/a |
| 1 | worn | existing | n/a |
| 2 | wielded | existing | n/a |
| 3 | current_armor_mdc | existing | 0 (= unset, i.e. full) |
| 4 | contents | existing | n/a |
| **5** | **current_armor_sdc** | **new** | 0 (= unset, i.e. full) |
| **6** | **armor_broken** | **new** | 0 (= not broken) |

- Old 5-element records load unchanged and their items are **not** broken. This was tested with a pre-existing save.
- No field was renamed, reordered or removed.
- On load:
  - a value > 0 at index 3 or 5 restores capacity;
  - index 6 = 1 calls `break_armor()`, which restores the ruined labels with no message.

---

## 4. Combat messages added

To the wearer:
- `Your <armor> absorbs N MDC. (cur/max)` (or `SDC`)
- `Your <armor> is ruined and no longer protects you.`
- `N MDC gets through to you.` / `N damage gets through to you.` (only when armor was involved)
- `The mega-damage blast tears through your <armor>.` (MD hit on SDC armor)
- `Your <field> absorbs N damage. (N left)` / `Your <field> is exhausted.`
- The talisman's own message: `The talisman absorbs N MDC. N MDC remaining.`

To observers:
- `<Name>'s armor is ruined!`

---

## 5. Repair (Griz, `repair <armor>`)

- **Price:** MDC 100 credits per missing point (minimum 200). SDC 10 per missing point (minimum 50). These are the existing rates; a ruined piece is missing its whole capacity.
- **Examples:** ruined Sunaj armor (40 MDC) costs 4000; ruined environmental armor (90) costs 9000; ruined leather jacket (30 SDC) costs 300; a jacket at 20/30 costs 100.
- Full, unbroken armor: "No work needed", no charge.
- Not armor (e.g. a knife): "That's not armor. I only fix armor."
- Armor with no capacity field (e.g. a shirt): "I can't repair that. It's not MDC or SDC rated armor."
- Repair restores capacity to max, clears `armor_broken`, and restores the original name, short and ids.
- If the daemon refuses the repair, the credits are refunded.
- Griz spawns in Praxis Monument Square (per his file header).

---

## 6. Test matrix (isolated copy, port 1222)

Characters used:
- fresh `ptarmsdc` (human Vagabond, SDC)
- fresh `ptarmmdc` (Atlantean Nomad, MDC; later Sunaj)
- `ptsunaja` (an old-format save)

Hits were applied through a scratch-only harness (`domains/adm/armortest/`, **not in the live lib**). It uses a fixed-damage weapon with the defender's auto-parry off. AR was set to 0 on test pieces except in the AR test.

| # | Case | Result |
|---|---|---|
| 1 | SDC, no armor, 10 SDC | PASS: SDC 100→90 |
| 2 | SDC, clothing only (shirt/pants/ring/necklace/goggles) | PASS: all worn, SDC 90→80, clothing untouched |
| 3 | SDC, leather jacket 30 | PASS: "absorbs 10 SDC (20/30)", body untouched |
| 4 | SDC, depleted mid-hit (25 vs 20 left), then 10 | PASS: absorbs 20, ruined message, "5 damage gets through", next hit straight to body |
| 4b | AR rule unchanged (AR 21) | PASS: "glances off your armor", nothing changed |
| 4c | MD hit on SDC armor | PASS: jacket ruined, stays worn, 5 to body |
| 5 | MDC, no armor, 10 MD | PASS: MDC 300→290 |
| 5b | MDC, SDC weapon | PASS: unchanged behavior (SDC buffer scratched) |
| 6 | MDC, environmental 90, 20 MD | PASS: "absorbs 20 MDC (70/90)" |
| 7 | MDC, depleted mid-hit (80 vs 70), then 10 | PASS: absorbs 70, ruined, "10 MDC gets through", next hit to body |
| 8 | All clothing + body armor | PASS: only the jacket absorbs; eq shows Armor, Eyes, Neck, Shirt, Legs, Finger |
| 8b | MDC helmet only | PASS: helmet absorbs nothing, shows under Head |
| 9 | Ruined armor removed, picked up, re-worn | PASS: stays 0/30 BROKEN, hit goes to body |
| 10 | Ruined armor across save, quit, reconnect, **full reboot** | PASS: stays ruined and worn (after the reequip fix, see note) |
| 11 | Griz repairs ruined jacket | PASS: 300 cr, "no longer ruined", absorbs again |
| 12 | Repair partial / full / non-armor / no-capacity / unknown | PASS: 100 cr / "No work needed" (no charge) / "That's not armor" / "can't repair" / "don't see that" |
| 13a | Tattoo armor, SDC char (+30) | PASS: field absorbs 10 of 10, stats unchanged; expiry removes field |
| 13b | Tattoo armor, MDC char (+20), quit mid-field | PASS: absorbs 15; after relog fields 0, MDC/max unchanged |
| 14a | Armor of Ithan, SDC char, 40 SDC hit | PASS: field 30 + "exhausted", jacket 10; end message, no stat change |
| 14b | Energy Field, MDC char, 20 MD | PASS: field 100→80, MDC unchanged; ends cleanly |
| 15 | Talisman in inventory | PASS: absorbs 30 MD (100→70); an SDC-weapon hit does not drain it |
| 16 | Sunaj armor wear / break / repair / absorb | PASS: 50 MD ruins it (+10 through); repair 4000 cr; then absorbs (30/40) |
| 16b | `clan aerihman` still grants Sunaj armor | PASS: granted unbroken 40/40 |
| 17 | Old-format save loads | PASS: environmental armor 90/90 worn, not broken |
| 18 | Compile, in-game `update`, full reboot | PASS: all objects load; `update` OK for the 5 changed daemons/commands; 4 full reboots; no errors in `log/runtime` or `log/errors` |
| extra | Damaged (not ruined) MDC armor across reboot | PASS: Sunaj 30/40 kept |
| extra | Ring re-worn after relog | PASS (after fix) |
| extra | Vehicle weapon path | PASS: "absorbs 15 MDC (15/40)" |
| extra | Old tattoo-field MDC leak cleanup | PASS: MDC 220/330 → 190/300 on login |

**Bugs found during testing and fixed:**
- Re-wear on login used `wear <first id>`. With two identical items (a ruined and a spare jacket) it put on the wrong one, and rings never re-wore (they need a limb). The fix uses a temporary unique id per item and tries each limb choice.
- The SDC-armor save field (index 5) was confirmed to restore partial wear (15/30).

---

## 7. Known limitations

1. **Shield and helmet:** the knight shield (`sdc_armor`) and the Triax helmet (`mdc_armor`) no longer absorb body hits, by design. They are reserved for future parry or called-shot work.
2. **Old spell-armor leaks:** a player who logged out under the *old* code while Armor of Ithan, Energy Field or Invincible Armor was active may still have inflated MDC. Nothing saved marks it, so it cannot be detected; tattoo leaks are detected and fixed.
3. **Talisman charge** is not saved, so it is back at 100 after relog. This is pre-existing (the item is rebuilt from its file). It needs a future decision because relogging recharges it for free.
4. **Ruined state persists only through the player save path** (inventory, including containers two levels deep). Ruined armor dropped on the floor, put into the store/retrieve pocket, a shop stall or a mailbox goes back to normal when that object is recreated.
5. Armor that was ruined *before* this change was already refilled by the old code and stays full. There is no retroactive damage.
6. Fields absorb any damage type 1:1, consistent with the retained 1:1 scaling. Several fields drain in key order.
7. The NM3 limb-AC pre-subtraction in `std/living/combat.c:304-306` is unchanged. Clothing has AC 0, so it has no effect.
8. Clothing examples are not sold in any shop yet. Staff can clone them from `domains/Praxis/equipment/clothing/`.
9. `help combat`'s DEATH section ("0 = die") still differs from code (0 = unconscious, -10 HP / -20 MDC = death). This is pre-existing and outside this change.
10. Re-wear of a second identical ring tries limbs in order and may need a manual `wear ring on <hand>`.

---

## 8. Rollback

Originals of all 12 modified files are saved in `~/servers/aethermud/backups/armor-2026-11-16/` (same relative paths).

1. `cd ~/servers/aethermud/nightmare3_fluffos_v2/lib`
2. `cp -p ~/servers/aethermud/backups/armor-2026-11-16/<path> <path>` for each file:
   - `daemon/rifts_combat.c`
   - `std/user/autosave.c`
   - `cmds/mortal/_eq.c`
   - `cmds/mortal/_examine.c`
   - `domains/Praxis/monsters/weapons_vendor.c`
   - `daemon/tattoo_d.c`
   - `daemon/rifts_spells_d.c`
   - `doc/help/user/wear`, `remove`, `eq`, `worn`, `combat`
3. Optionally remove the new files:
   - `doc/help/user/armor`, `attack`, `repair`
   - `domains/Praxis/equipment/clothing/`
4. Full reboot: `cd ~/servers/aethermud && ./mud.sh stop && ./mud.sh start`. The autosave change is under `/std`.

**Save safety after rollback:** the old loader reads indices 0-4 and ignores indices 5-6, so 7-element records load fine. Under the old code, ruined armor comes back at full capacity, as it used to. Players' MDC is unaffected because fields never touched stats.

---

# Round 2 (2026-11-16, later): persistence, talisman, legacy MDC, help, clothing

This round supersedes Known limitations 2, 3, 4, 8 and 9 above. Deployment: see `docs/armor-deployment-checklist.md`. Originals of the 4 files first touched in this round were added to `~/servers/aethermud/backups/armor-2026-11-16/` (16 originals in total). The tested new versions are in `~/servers/aethermud/backups/armor-2026-11-16-new/`.

## R2.1 Files

| File | Change |
|---|---|
| `daemon/rifts_combat.c` | Added `armor_is_pristine()` and `cleanup_legacy_mdc()`, plus a prototype for `query_armor_fields_total()`. |
| `std/user/autosave.c` | Record field **[7] object state**: `query_save_state()` of any object that defines it is saved, and `restore_save_state()` is called on load. |
| `domains/Praxis/equipment/armor_talisman.c` | `query_save_state()` / `restore_save_state()` (charge, capped at 100). |
| `daemon/shop_d.c` | Stall stocking refuses damaged or ruined armor ("Damaged or ruined armor cannot be stocked. Repair it first.") and any object whose saved state differs from a fresh one (e.g. a drained talisman). |
| `daemon/tattoo_d.c` | Login hook calls `cleanup_legacy_mdc()`. |
| `domains/Praxis/monsters/general_vendor.c` (Marta) | Sells shirt 30, pants 40, ring 50, necklace 60, goggles 50 credits. |
| `domains/Praxis/equipment/backpack.c` | **Pre-existing bug fixed:** added `release_objects()`. Without it `Object::move()` returned 0 (= MOVE_OK) without moving, so nothing could ever be taken out of a backpack. |
| `doc/help/user/combat` | Rewritten: SDC/HP/MDC, protection order, ruined armor and repair, unconscious at 0, death at -10 HP / -20 MDC, and the actual lives system. |
| `doc/help/user/armor`, `repair` | Talisman persistence and recharge, stall rule, ruined-everywhere wording. |

## R2.2 Persistence mechanism (exact)

**Armor state lives on the armor object** in properties:
- `current_armor_mdc` / `current_armor_sdc`
- `armor_broken`
- `armor_orig_name` / `armor_orig_short`

So every in-memory transfer keeps it: drop, get, give, another character picking it up, putting it in or taking it out of a container.

Paths that **write objects to disk**:
- **Player save** (`__KeptItems`, inventory and containers up to 2 levels deep): fields [3] MDC, [5] SDC, [6] broken, [7] object state. All are append-only. Older records default safely.
- **Shop stalls** store only `file + qty` and rebuild from the file. Instead of making stall stock stateful, only *pristine* items may be stocked. A ruined or damaged item can never come back new through a stall.

Paths with **no disk persistence at all** (engine behavior, unchanged):
- Room floors: nothing on a floor survives a reboot. The item is gone, not refilled.
- The dimensional pocket bag is excluded from saves (`rifts_keep_item`), so its contents do not survive logout. This is a pre-existing limitation for all items, not only armor.
- Mail carries no items in this lib.

## R2.3 Talisman

- The charge is saved via field [7] as `([ "talisman_mdc": n ])`. A mapping is used so an empty talisman (0) restores as empty.
- At 0 it absorbs nothing.
- Recharging is unchanged and by design: `activate talisman` by the bearer, 20 PPE to 100. It is limited by PPE, not unlimited.
- Griz does not recharge talismans, which is consistent with the item design and documented in `help repair`.
- It cannot be laundered through a stall.

## R2.4 Legacy spell-shield MDC

- **Identification:** after this change no code raises MDC above max_MDC without raising max_MDC too. This was audited: heals cap at max; bionics, advancement and admin tools set both; metamorph does not touch max_MDC. So, at login with no field active, **only MDC above max_MDC** is reliably residue.
- Residue that was already worn down below max is indistinguishable and is left alone.
- Racial, cybernetic and permanent MDC live under max_MDC and are never touched.
- **Action:** once per character (env `legacy_mdc_checked`), MDC above max is clamped to max and a line is written to `/log/armor_legacy_mdc`: time, name, original MDC, max, removed amount, resulting MDC.
- **Live scan (read-only, 2026-11-16):** 16 live saves; **0** characters have MDC above max_MDC and **0** have leftover tattoo-field markers. On the current live data the cleanup is expected to change nothing.

## R2.5 Test matrix (isolated copy, port 1222; 3 more full reboots)

| # | Test | Result |
|---|---|---|
| 1 | Ruined armor dropped on the floor | PASS for its life: stays ruined while it exists. After reboot the floor item is gone (engine has no floor persistence); it is never refilled. |
| 2 | Ruined armor in a carried container (backpack), reboot | PASS: still ruined in the pack after 2 reboots; can be taken out and worn, absorbs nothing (after the backpack fix). |
| 3 | Shop stall | PASS: ruined refused, damaged (10/30) refused, drained talisman refused, pristine goggles accepted; stock persisted through reboot and was bought. |
| 4 | Ruined armor picked up by another character | PASS: stays 0/30 BROKEN. |
| 5 | Repaired armor through the same transitions | PASS: repaired 30/30 jacket dropped, picked up by another, packed, rebooted twice: still 30/30, not broken, absorbs. |
| 6 | Talisman charge through save, quit, reconnect, reboot | PASS: 70 after reconnect; 0 after two reboots; recharge to 100 by design. |
| 7 | Talisman with 0 charge | PASS: no absorption, the hit goes to armor or body. |
| 8 | Legacy MDC | PASS: +30 above max removed and logged once; at-max and below-max (50/80) characters untouched; not re-run on later logins. |
| 9 | Clothing bought from Marta | PASS: 230 credits total; worn, removed, re-worn; still worn after relog and 2 reboots (ring on right hand). |
| 10 | Sunaj end to end (fresh Atlantean) | PASS: clan aerihman grants the kit; wear; 15 MD absorbed; ruin with 15 through; repair 4000 cr; absorbs again; 28/40 kept through reboot. |
| 11 | Help pages combat/armor/repair/wear/remove/eq/worn/attack | PASS: all render and contain the key facts. |
| 12 | Compile, in-game `update`, full reboot | PASS: all changed objects load; `update` of backpack OK; reboots clean; 0 runtime errors, no `log/errors` files. |

## R2.6 Remaining limitations

1. Floor items and dimensional-pocket contents do not survive reboot or logout (engine; all item types).
2. Rifts lives (`rifts_lives`) are a static property and are recomputed from level on every login. This is pre-existing and noted in passing; not changed.
3. Vendors buy ruined armor at half its normal value (`rifts_vendor` sell offer ignores condition). Not an exploit loop, but noted.
4. Items in carried containers deeper than 2 levels are not saved (existing depth limit).
