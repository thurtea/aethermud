# Armor System Research: original RiftsMUD vs. current AetherMUD lib

Research date: 2026-11-16. Research only: no source, save, or help file was changed.
Paths are relative to `~/servers/aethermud/nightmare3_fluffos_v2/lib` unless noted.

Evidence labels used throughout:

- **DIRECT**: archived original RiftsMUD material that states a mechanic.
- **SECONDARY**: player recollection or third-party listing about original RiftsMUD.
- **GENERIC**: Palladium Rifts tabletop rules as generally known (not verified against a rulebook in this session, and not proof of what RiftsMUD did).
- **LOCAL**: what the current AetherMUD code does, with file and line.
- **INFERENCE**: my reasoning, not evidence.

---

## 1. Executive findings

1. **No surviving primary source describes original RiftsMUD armor mechanics.** The only archived help page is the 2008 help *index*. None of the help subpages (`wear`, `worn`, `eq`, `items`, `combat`, `death`, `saving_throws`, `starting_equipment`, `weapon`) were ever captured. The player forum (2004-2006) survives only as thread lists. The one possibly relevant thread ("What damage?") was never archived.
2. **The 2008 help index has no `armor` topic.** Equipment was documented under `wear`, `worn`, `remove`, `eq`, `items`, `weapon`, `combat`, `death` (DIRECT, but about structure only, not mechanics).
3. **Secondary evidence supports an "armor before body, then MD or SDC by target type" model.** The local player-memories file says a weapon "ignored armor and dealt MD or SDC directly to the target's body, depending on the target." That implies the normal case was armor first, then body damage typed by the target (SECONDARY).
4. **Nothing at all survives about shirt, pants, ring, necklace, or goggles slots.** Neither direct nor secondary evidence mentions them.
5. **The current lib already implements the core of the hypothesis.** `daemon/rifts_combat.c:739-1136` drains worn armor first. Overflow from the same hit carries to body MDC (MDC beings) or to SDC then HP (SDC beings), and armor at 0 is "destroyed".
6. **The current implementation has real defects that break the hypothesis in practice:**
   - Broken armor is restored to full when it is re-worn and hit again.
   - Broken armor is also restored to full by quit/relog.
   - SDC armor wear is not saved.
   - `eq` and the repair NPC show broken armor as full.
   - Only the first `mdc_armor` item found in inventory absorbs hits.
   - An MDC hit zeroes SDC armor but leaves it worn.
   - The armor talisman's absorb hook is never called.

**Verdict: UNVERIFIED** by primary evidence. It is weakly supported by secondary evidence for the armor-first/overflow part and has no evidence either way for the clothing-slot part. Nothing refutes it.

---

## 2. Original RiftsMUD evidence

### 2.1 Wayback Machine coverage (what exists)

CDX queries run (all collapsed by urlkey, then re-run uncollapsed for the root):

| Domain | Era captures (RiftsMUD content) | Notes |
|---|---|---|
| `riftsmud.org` | 7 URLs, 2007-09-28 to 2008-07-30 | Home, characters, contact, disclaimer, **help index**, telnet. No `page=help&help=...` subpages exist in the index under any host or form. |
| `riftsmud.com` | ~45 URLs, 2001-02 to 2007-02 | Static site: world/area pages, OCC/RCC list page, staff, news, reviews, character bios. Domain expired 2008-10-22; framed to Tonster 2012; unrelated owner 2019+. |
| `ratbert.tonster.com/~riftsmud/` | 2 URLs (2013-01) | Directory listing plus `logs/` containing two **0-byte Apache web logs** (not game logs). |
| `excoboard.com/exco/...boardid=473` | Board index (2006-11-14), forum list pages (2004-10 to 2006-12), 2 bio threads (2007-02) | The original RiftsMUD forum. 2011 thread captures are 302s to excoboard's homepage (content lost). |

Every RiftsMUD-era HTML page I could retrieve (51 attempted, 45 retrieved) was text-searched for `armor|armour|sdc|mdc|damage|shirt|goggle|necklace|wear|ring`. The only hits were:

- the disclaimer's trademark list ("Mega-Damage(TM), S.D.C.(TM)"),
- the Atlantis page ("from weapons, power armor, to slaves"),
- in-character fiction in player bios.

None describe mechanics.

### 2.2 Help index (strongest structural evidence)

`http://web.archive.org/web/20080730054645/http://www.riftsmud.org:80/index.php?page=help` (2008-07-30), DIRECT. These help topics existed:

> `attack`, `autododge`, `autoparry`, `combat`, `death`, `dodge`, `eq`, `items`, `parry`, `remove`, `saving_throws`, `starting_equipment`, `unwield`, `weapon`, `wear`, `wield`, `worn` (excerpt of 219 links)

There is **no** `armor`, `armour`, `repair`, `ring`, `clothing`, or `slots` topic. The local `RiftsMUD Memories.txt` reproduces the same list (lines 244-282), so the two sources agree.

### 2.3 Third-party listing

TopMudSites, `http://web.archive.org/web/20210705143206/http://www.topmudsites.com/forums/muddisplay.php?mudid=splynncryth` (2021-07-05), SECONDARY:

> "Codebase Lp MUD - custom lib" ... "Year Created 1996" ... "Features ... Equip saves on exit"

This confirms only that equipment persisted across logout.

### 2.4 Player recollection (local file)

`../RiftsMUD Memories.txt`, SECONDARY (the file itself says "Recollections are subjective and may need verification"):

- Line 16-17: "an equipment command showing worn or equipped items."
- Line 32-34: "Great Horned Dragons had MDC only, not HP plus SDC ... and could fit into human-sized armor."
- Line 45-47: "a 100-MD rechargeable PPE armor talisman. It could be activated from inventory without wearing it."
- Line 50-51: "Predator-style armor that made the wearer invisible."
- Line 62-64: "The Ghostly Katana of Soul Slaying ... ignored armor and dealt MD or SDC directly to the target's body, depending on the target."
- Line 91-92: "Macgyver reportedly handled most of the difficult work, including OCC/RCC conversions and MDC."

### 2.5 Reddit and forums

- Reddit r/MUD "Looking for old RiftsMUD logs", archived at `http://web.archive.org/web/20250118225209/https://www.reddit.com/r/MUD/comments/1desztp/looking_for_old_riftsmud_logs/`, SECONDARY. It says the game used a "pretty heavily customized LPC", and no logs were found. There is no armor content.
- Palladium forum threads ("RiftsMUD is back", "Riftsmud", "Rifts Mud is back", "Rifts on the Web"): live pages return 403 or a maintenance page, and Wayback has no snapshots. Not read.
- `site:groups.google.com`, `site:mudconnect.com` and `site:topmudsites.com` searches found nothing beyond the listing above.
- GitHub `grav1tyzero/RiftsMUD` (2024) is a **fork of DarkeLIB**, not original RiftsMUD code. Its README: "Going from DarkeLIB to Riftsmud." **Not evidence** of original mechanics.

### 2.6 Forum threads that might have answered this (all lost)

From `forum.php?forumid=2156` and `2159` captures (2006-03-14):

- "What damage?" (thread 433612)
- "death after death" (78281)
- "What items would you like to see added to the game?" (3645)
- "Saving clips and pack/bag contents" (78670)
- "Cybernetics Clinic" (310110)

None have a usable capture.

---

## 3. Current local implementation (LOCAL)

### 3.1 Damage path (attack to death)

1. `std/living/combat.c:304-306`: `damage += physical/2 - protection - sight_adjustment()`. `protection` = limb AC from **all** worn items + defense skill/15 + magic protection (`combat.c:668-677`).
2. `std/living/combat.c:324-333`: if either side is a Rifts race and `damage > 0`, it calls `RIFTS_COMBAT_D->apply_rifts_damage()`. If AC drove damage to 0 or below, **nothing happens** (no Rifts call).
3. `daemon/rifts_combat.c:739` `apply_rifts_damage()`:
   - `755-775`: elemental immunities.
   - `810-842`: an MDC defender hit by an SDC attacker without an MDC weapon loses SDC buffer only, otherwise "bounces off".
   - `847-876`: auto-dodge / auto-parry.
   - `879-882`: **damage is replaced** by the weapon's dice roll when the weapon has `damage_num/damage_sides`, which discards the NM3 AC reduction from step 1.
   - **MDC defender** `888-946`: the first worn `mdc_armor` absorbs, and overflow from the same hit goes to body `MDC`. Body MDC ≤ 0 means unconscious; ≤ -20 means dead. **Worn SDC armor is ignored** for MDC beings.
   - **SDC defender wearing MDC armor** `950-1022`: an SDC weapon bounces off entirely. An MDC weapon drains armor MDC, then overflow goes to SDC then `rifts_hp`, **1 MD = 1 SDC** (no ×100).
   - **SDC defender wearing SDC armor** `1024-1075`: if `d20 < AR` it is a "glancing blow" (**no damage to anyone**). Otherwise the armor SDC absorbs, then overflow goes to SDC then HP.
   - **MDC weapon vs SDC armor** `1076-1093`: armor `current_armor_sdc` is set to 0 **but it stays worn**, with no message, and full damage goes to SDC then HP.
   - **No armor** `1094-1117`: damage goes to SDC, then HP.
   - Death: HP ≤ 0 means unconscious; ≤ -10 means `die()` (`1122-1134`).
4. Vehicle weapons: `apply_vehicle_mdc_damage()` `1144-1272`, the same armor-first logic without parry.

### 3.2 Armor objects and state

- Properties used: `mdc_armor`/`sdc_armor` (flag), `armor_mdc`/`armor_sdc` (max), `current_armor_mdc`/`current_armor_sdc` (current), `armor_ar`, `rifts_slot` (display only). Examples: `domains/Praxis/equipment/dead_boy_armor.c`, `leather_jacket.c`, `sunaj_assassin_armor.c`.
- `find_worn_armor()` `rifts_combat.c:227-241` returns the **first** worn item with the flag, in inventory order. There is no slot or layer priority. `domains/NGR/equipment/triax_helmet.c:20-27` is type `head armour` with `mdc_armor` 40, so a helmet can soak body hits instead of the suit.
- `init_armor_hp()` `rifts_combat.c:244-252` sets current = max whenever current is **0**. Because 0 also means "broken", **broken armor is refilled to full the next time it is hit while worn**.
- `destroy_armor()` `rifts_combat.c:256-273` unwears the armor, renames it "ruined X" (name/short only, not saved), and drops it in the room. It **remains wearable**.

### 3.3 Persistence

- `std/user/autosave.c:61` saves only `current_armor_mdc` per item. **`current_armor_sdc` is not saved**, so SDC armor damage resets on relog.
- `std/user/autosave.c:80` restores the value only `if(list[i][3] > 0)`. A broken (0) MDC armor reloads from its file at **full** MDC with its original name.

### 3.4 Display and repair

- `cmds/mortal/_eq.c:43,49` display `current <= 0` as max, so broken armor shows as full.
- `cmds/mortal/_eq.c:69` slot order is Head, Neck, Shirt, Back, Belt, Legs, Hands, Feet, plus Armor at the top. Types mapped to "Finger" (ring), "Shield", or anything unlisted are **not shown**. One item per slot name is shown (`_eq.c:94`).
- An existing repair path: `domains/Praxis/monsters/weapons_vendor.c:83-150`, `repair <armor>`, 100 cr/MDC, 10 cr/SDC. Lines `112` and `142` treat `current <= 0` as full, so broken armor **cannot be repaired** ("already at full").

### 3.5 Wear slots and layering

- `std/living/body.c:372-388` `equip_armour_to_limb()` and `390-430` `type_ok()`:
  - One item **per type per limb**.
  - `body armour` and `armour` are mutually exclusive.
  - `ring` is limited by fingers.
  - Any other type string coexists.
- So clothing types (`pants`, `shirt`, `necklace`, `goggles`) can already be worn with body armor. `std/armour.c:115-116`: `body armour` on a `whole_body` race maps to that limb.
- `secure/include/balance.h:3-16` known types: helmet, visor, body armour, armour, cloak, shield, glove, ring, belt, pants, boot, sock.
- Actual items in the world: 17 `body armour`, 3 `ring`, 3 `boot`, 2 `armour`, 2 `shield`, 1 each visor/helmet/head armour/jacket/backpack. **No shirt, goggles, or necklace items exist**; `faction_amulet.c` uses `rifts_slot "neck"`.
- Clothing/accessory protection today: only NM3 `set_ac()` limb AC (step 3.1.1), which is discarded for dice-rolled weapons.

### 3.6 Non-worn protection

- **Tattoo armor** (`daemon/tattoo_d.c` `_do_armor`) and the **Armor of Ithan** spell (`daemon/rifts_spells_d.c:1750-1759`) add to the body `MDC`/`max_MDC` stats. They work for MDC beings, but the SDC-defender path never reads body MDC, so they are **ineffective for SDC characters**.
- **Armor talisman** (`domains/Praxis/equipment/armor_talisman.c:31-44`) defines `absorb_damage()`, but **nothing calls it** (no hits under `daemon/` or `std/`).
- **Natural armor**: "Natural AR 8/9/10/12" exists only as description text in `daemon/rifts.c:1130,1148,1165,1218`. **No mechanic.**
- **Cyborg armor**: `built_in_mdc` is set to 80 for borgs (`daemon/rifts_start_d.c:339`). It is used only as an exemption flag at `rifts_combat.c:811`, **not as a damage pool**.

---

## 4. Hypothesis assessment

| Claim | Status | Basis |
|---|---|---|
| Players could wear shirt, pants, ring, necklace, goggles | **Unverified** | No archived or secondary mention. Local engine supports arbitrary types; no such items exist locally. |
| A separate outer armor layer | **Unverified (plausible)** | Help had `wear`/`worn`/`eq`, contents lost. Local engine treats `body armour` as a distinct exclusive type. |
| Outer armor absorbs damage first | **Weakly supported** | SECONDARY: the katana "ignored armor and dealt ... directly to the target's body" implies armor normally intercepted. |
| When armor breaks, the remainder goes to MDC, or SDC then HP | **Weakly supported** | SECONDARY: "MD or SDC directly to the target's body, depending on the target". GENERIC Rifts agrees. Same-hit carry-through is not evidenced either way. |
| Rings/necklaces/goggles were cosmetic or minor | **Unknown** | No evidence. The one remembered protective trinket (talisman) worked **from inventory, unworn**. |

---

## 5. Differences between evidence and current code

1. Secondary evidence implies armor gets bypassed only by special weapons. Locally, a re-worn "ruined" armor or a relog **fully restores protection**, which contradicts any reasonable reading of "breaks".
2. The talisman is remembered as absorbing MD from inventory. Locally, its hook is dead code.
3. Dragons "could fit into human-sized armor" (SECONDARY). Locally, wear is allowed for `whole_body` races (`armour.c:115-116`) and armor protects MDC beings, which is consistent.
4. GENERIC Rifts (not RiftsMUD evidence): a strike at or below AR hits armor and damages it; above AR hits the body. Locally, `d20 < AR` means **no damage to anyone**. MD to an SDC body is ×100 in the tabletop rules; locally it is 1:1.

---

## 6. Proposed target behavior

The most conservative option uses only the local code plus the owner's recollection, keeping today's formulas:

1. Worn **body armor** (`body armour` / `armour` type, or `rifts_slot "armor"`) is the only primary absorbing layer. Head pieces with `mdc_armor` do not soak body hits unless the owner decides otherwise.
2. Absorption order is unchanged:
   - Body armor capacity first.
   - Same-hit remainder goes to the body: MDC for MDC beings, SDC then HP for SDC beings.
3. At capacity 0 the armor is **broken**: it is unworn (as now), it stays broken (no refill on hit, re-wear, or relog), and it can be worn but absorbs nothing. Only a repair path restores it.
4. Broken state is distinguished from "uninitialized" by a separate property (for example `armor_broken`), not by 0.
5. `eq` shows real values and "(broken)". The existing Griz repair path can repair broken armor.
6. Clothing and accessories keep their NM3 AC behavior and are never treated as the absorbing layer.
7. Combat messages say:
   - absorbs: "Your X absorbs N MDC."
   - damaged: "(cur/max)".
   - broken: "Your X is broken!"
   - carry-through: "N damage gets through to you."
8. Formula changes are **out of scope** without owner approval: the AR glancing rule, MD to SDC ×100, natural AR, borg built-in MDC, and talisman wiring.

## 7. Open questions for the owner

1. Your recollection lists **shirt, pants, ring, necklace, goggles**. Should I create those item types and slots? No such items exist today. Should they give NM3 AC, no protection, or Rifts AR/SDC?
2. When armor breaks, should it **drop to the floor** (current), **stay in inventory**, or **stay worn but inert**?
3. Is the existing **Griz repair** the intended repair path for broken armor? Should broken armor be repairable at all?
4. Should **helmets with MDC** (Triax helmet) absorb body hits, be ignored, or act as a second layer?
5. Should the **AR rule** follow tabletop Rifts (AR blocks body hits but the armor takes damage), or keep the current "glancing blow, no damage"?
6. Should an MDC weapon hitting an SDC body do **×100** (tabletop, nearly always lethal) or keep 1:1?
7. Should **tattoo/spell armor fields** protect SDC characters (they currently do nothing for them)?
8. Should the **armor talisman** be wired in as an inventory absorber (matches the recollection)?

## 8. Implementation plan (minimal, if approved)

Single-daemon change plus small display and repair fixes, with no `/std` changes:

1. `daemon/rifts_combat.c`:
   - Add `armor_is_broken(ob)` and `set_armor_broken(ob)` using an `armor_broken` property.
   - `find_worn_armor()` skips broken armor and prefers `body armour`/`armour`/`rifts_slot "armor"` over others.
   - `init_armor_hp()` never refills broken armor.
   - `destroy_armor()` sets `armor_broken`.
   - The MDC-vs-SDC-armor branch breaks and unwears the armor properly.
   - Add absorb/damaged/carry-through messages.
2. `cmds/mortal/_eq.c`: show the true current value and "(broken)". Add the missing slots (Finger, Shield, Eyes).
3. `domains/Praxis/monsters/weapons_vendor.c`: price broken armor as fully missing and clear `armor_broken` on repair.
4. Persistence: **needs a decision.** `std/user/autosave.c` must save `current_armor_sdc` and the broken flag. That changes the `__KeptItems` tuple, which is a save-format change, so I will ask first. A compatible variant appends a 6th element and keeps reading old 5-element records.
5. Help: create `armor`; update `wear`, `remove`, `eq`, `worn`, `combat`; `attack` is missing (create it). `saving_throws` is unaffected.
6. Test on the isolated port-1222 copy against the full requested matrix.

## 9. Save-compatibility and rollback risks

- Changing `autosave.c` is a `/std` change (full reboot required) and alters `__KeptItems` records. **Risk:** old saves must still load. Mitigation: append fields and keep `sizeof(list[i]) >= 5` handling.
- Existing players carrying "ruined" armor would keep it at full capacity until it breaks again. There is no retroactive damage.
- Adding `armor_broken` is additive. Rollback = restore the previous `rifts_combat.c`, `_eq.c` and vendor files. Saved items carry an inert extra property.
- Back up `lib/` (or the touched files plus `secure/save/users`) before deploying. Test only on the scratch copy.

## 10. Source appendix

| # | Source | Timestamp | Quote / finding | Type |
|---|---|---|---|---|
| 1 | http://web.archive.org/web/20080730054645/http://www.riftsmud.org:80/index.php?page=help | 2008-07-30 | Help topics include `wear`, `worn`, `remove`, `eq`, `items`, `weapon`, `combat`, `attack`, `death`, `saving_throws`; no `armor` | DIRECT (structure) |
| 2 | CDX `url=riftsmud.org&matchType=domain` | queried 2026-11-16 | Only 7 URLs ever captured; no help subpages | DIRECT (absence) |
| 3 | http://web.archive.org/web/20010412044439/http://riftsmud.com:80/disclaimer.htm | 2001-04-12 | "Mega-Damage(TM), S.D.C.(TM), I.S.P.(TM), P.P.E.(TM)" | DIRECT (terminology only) |
| 4 | http://web.archive.org/web/20010311155839/http://riftsmud.com:80/atlantis.htm | 2001-03-11 | "from weapons, power armor, to slaves" | DIRECT (flavor) |
| 5 | http://web.archive.org/web/20050403225246/http://riftsmud.com:80/ | 2005-04-03 | "The lib is custom coded by the owner, Splynncryth"; forum link `excoboard.com/exco/index.php?boardid=473` | DIRECT (provenance) |
| 6 | http://web.archive.org/web/20061114020849/http://excoboard.com/exco/index.php?boardid=473 | 2006-11-14 | Forum structure (Mud Status 85 posts, General Q&A 383, Bugs, Code) | DIRECT (structure) |
| 7 | http://web.archive.org/web/20060314163037/http://excoboard.com/exco/forum.php?forumid=2159 | 2006-03-14 | Thread title "What damage?" (433612); thread itself not archived (2011 capture redirects to the excoboard homepage) | DIRECT (title only) |
| 8 | http://web.archive.org/web/20060314162834/http://excoboard.com/exco/forum.php?forumid=2156 | 2006-03-14 | Titles: "death after death", "Saving clips and pack/bag contents", "What items would you like to see added to the game?" | DIRECT (titles only) |
| 9 | http://web.archive.org/web/20130121040621/http://ratbert.tonster.com/~riftsmud/riftsmud.org/logs/ | 2013-01-21 | `access.log` and `error.log`, both 0 bytes | DIRECT (dead end) |
| 10 | http://web.archive.org/web/20210705143206/http://www.topmudsites.com/forums/muddisplay.php?mudid=splynncryth | 2021-07-05 | "Codebase Lp MUD - custom lib", "Equip saves on exit" | SECONDARY |
| 11 | http://web.archive.org/web/20250118225209/https://www.reddit.com/r/MUD/comments/1desztp/looking_for_old_riftsmud_logs/ | 2025-01-18 | "it was a pretty heavily customized LPC" | SECONDARY |
| 12 | https://github.com/grav1tyzero/RiftsMUD | created 2024-07-10 | "Going from DarkeLIB to Riftsmud" (not original code) | NOT EVIDENCE |
| 13 | `../RiftsMUD Memories.txt:62-64` | n/a | "ignored armor and dealt MD or SDC directly to the target's body, depending on the target" | SECONDARY |
| 14 | `../RiftsMUD Memories.txt:45-47` | n/a | talisman "could be activated from inventory without wearing it" | SECONDARY |
| 15 | `../RiftsMUD Memories.txt:32-34` | n/a | dragons "MDC only" and "could fit into human-sized armor" | SECONDARY |
| 16 | `daemon/rifts_combat.c:888-946` | n/a | MDC defender: armor first, overflow to body MDC | LOCAL |
| 17 | `daemon/rifts_combat.c:1024-1117` | n/a | SDC defender: AR glance, armor SDC, overflow SDC then HP | LOCAL |
| 18 | `daemon/rifts_combat.c:244-252` | n/a | `init_armor_hp` refills when current is 0 | LOCAL (defect) |
| 19 | `daemon/rifts_combat.c:256-273` | n/a | broken armor unworn, renamed, dropped; still wearable | LOCAL |
| 20 | `daemon/rifts_combat.c:1076-1093` | n/a | MDC hit zeroes SDC armor; stays worn | LOCAL (defect) |
| 21 | `daemon/rifts_combat.c:879-882` | n/a | dice damage overrides NM3 AC reduction | LOCAL |
| 22 | `std/living/combat.c:304-306, 324-333` | n/a | NM3 limb AC subtracts before the Rifts path; ≤0 skips it | LOCAL |
| 23 | `std/user/autosave.c:61, 80` | n/a | only MDC current saved; 0 not restored | LOCAL (defect) |
| 24 | `cmds/mortal/_eq.c:43, 49, 69, 94` | n/a | broken shows as full; Finger/Shield not displayed | LOCAL (defect) |
| 25 | `domains/Praxis/monsters/weapons_vendor.c:112, 142` | n/a | repair treats 0 as full | LOCAL (defect) |
| 26 | `std/living/body.c:390-430` | n/a | per-limb type rules; body armour vs armour exclusive | LOCAL |
| 27 | `domains/Praxis/equipment/armor_talisman.c:31-44` | n/a | `absorb_damage()` defined, never called | LOCAL (dead code) |
| 28 | `daemon/rifts.c:1130,1148,1165,1218` | n/a | "Natural AR" is description text only | LOCAL |

Raw Wayback captures used for this report are in the session scratchpad (`wb/`), which is temporary and may be cleared.
