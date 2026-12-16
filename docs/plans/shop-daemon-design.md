# Shop daemon design (APPROVED 2026-11-16, v1 built, see Build notes at the end)

Written 2026-11-16. No shop code exists. Based on `phase1-baseline-report.md`.
Rules honored: C89 declarations, `/* */` comments, prototypes before use
(CLAUDE.md #4, #17), no sscanf literal dispatch (#18), spawns in `reset()` (#11).

## Decisions I need from you

1. **Stall object, not an NPC.** Existing vendors are `rifts_npc` NPCs (they can
   be attacked, wander, and carry `rifts_no_flee`). I propose a non-living
   `/std/shop_stall` object cloned by the room's `reset()`. Alternative: reuse
   an NPC for flavor. Recommended: stall object.
2. **Stock model.** Owner-stocked items are stored as **base file path + quantity**,
   never as live objects. Only items that can be re-cloned identically are
   allowed in v1 (see Stock rules). Alternative: serialize item state; rejected
   as too risky for v1.
3. **Owner assignment in v1.** Admin-assigned only (`shopadmin assign <stall> <player>`).
   Players cannot buy or rent a stall yet. This keeps ownership transfer and
   rent out of scope.
4. **Command name.** Owner verbs live under `stall` (e.g. `stall price`), not
   `shop`, because `doc/help/user/shop` already documents the legacy vendor.

## 1. Data model

One saved mapping in `/daemon/save/shops.o`, owned by `/daemon/shop_d.c`.

```
shops : mapping  shop_id -> ([
  "id"        : string      "praxis_stall_1" (also the stall's binding key)
  "name"      : string      shown in list header
  "desc"      : string      one line
  "owner"     : string      lower-case player name, or "" if unowned
  "room"      : string      room path the stall lives in (binding)
  "open"      : int         0 closed, 1 open
  "balance"   : int         escrowed credits, always >= 0
  "stock"     : mapping     item_key -> ([ "file": string, "name": string,
                                           "qty": int, "price": int ])
  "created"   : int         time()
  "log"       : string      path of the per-shop log file
])
```

`item_key` is the lower-case item name chosen at stock time, unique within the
shop. `price` is credits per unit, integer 1 to 1,000,000.

Why a daemon save file and not the player `.o`: player saves are not touched
(constraint), and the `daemon/save/*.o` pattern already exists
(`faction_d`, `estates`).

## 2. Daemon responsibilities (`/daemon/shop_d.c`)

All state-changing functions take the acting player as an explicit argument
and verify authority themselves; they never trust `this_player()` alone
inside deferred calls.

| Function | Does |
|----------|------|
| `create_shop(id, room, name, desc)` | Admin only. Adds record, saves. |
| `query_shop(id)` | Returns a copy of the record (never the live mapping). |
| `assign_owner(id, name, actor)` | Admin only. Logs old and new owner. |
| `set_open(id, flag, actor)` | Owner or staff. |
| `stock_item(id, ob, qty, price, actor)` | Owner or staff. Validates item, removes it from the actor, records file + qty. |
| `unstock_item(id, key, qty, actor)` | Owner or staff. Clones, `move()`s to actor, then decrements. |
| `set_price(id, key, price, actor)` | Owner or staff. |
| `buy(id, key, qty, buyer)` | Core purchase (see Transaction order). |
| `deposit(id, amt, actor)` / `withdraw(id, amt, actor)` | Owner or staff. Moves credits between the actor and `balance`. |
| `shop_log(id, who, action, detail)` | Appends one line, see Audit. |

Selling to the shop (player sells to stall) is **not in v1**; only the owner stocks.

### Transaction order for `buy` (fixes D1/D2/D3 patterns)

1. Re-read shop, stock entry, price at the moment of purchase (no cached values).
2. Reject if closed, buyer is the owner (no self-dealing), qty < 1 or > stock qty.
3. `total = price * qty`; reject on overflow or `total > 1,000,000`.
4. Check `buyer->query_money("credits") >= total` (the `add_money` underflow trap).
5. Clone `qty` items; if any clone fails, destruct the clones and stop.
6. `move()` each to the buyer; **check each result**. On any failure, destruct
   all clones, charge nothing, tell the buyer why (weight, no room).
7. Only now: `buyer->add_money("credits", -total)`, `balance += total`,
   `qty -= n`, save, log. Steps 7 happen with no call_out between them.

## 3. Integration rules

- Credits use `query_money("credits")` / `add_money("credits", n)` only. No new
  currency, no changes to `std/money.c`, `bank.c` or `economy.c`.
- No new fields in player saves. The daemon alone holds shop data.
- Items are cloned from file paths already used by existing vendors
  (`/domains/Praxis/equipment/...`), so they stay valid equipment.
- Commands go in `cmds/mortal/` as `_stall.c` (daemon-style, update-safe), the
  buyer verbs `list` and `buy` are `add_action`s on the stall object so they
  only work in the stall's room. Collision: a room must not hold both a
  `rifts_vendor` NPC and a stall (both claim `buy`/`list`). Place the stall
  in its own room.
- Help: new topics `stall`, `stall owner`, `stall admin`. The legacy `shop`
  topic is left alone.
- `/daemon/shop_d` added to `secure/cfg/preload.cfg`; first load needs
  `./mud.sh restart` (CLAUDE.md "new daemon").

## 4. Stock rules (v1)

An item may be stocked only if all hold:

- `file_name(ob)` has a clone suffix and its base path is under `/domains/*/equipment/`
  (or another allow-listed prefix in the daemon).
- Not worn, wielded or held; not `query_auto_load()`; `ob->get()` is true.
- Not a container holding anything.
- No custom state we cannot rebuild: item has no `trade_offered` and its
  property mapping equals a fresh clone's on the keys `value`, `mass`, `short`
  (checked by comparing to a clone created and destructed during the check).

This stops duplication via stateful items and keeps stock restorable from
file paths after a reboot.

## 5. Security rules

- Authority: owner or a player in the SECURE/ASSIST groups. Checked in the
  daemon, not only in the command.
- Names compared lower-cased; owner set only through `assign_owner`.
- Negative or zero amounts and prices rejected; integers capped.
- Balance cannot go below 0; `withdraw` checks `balance >= amt` first.
- Self-dealing blocked (owner cannot buy; staff buying is logged normally).
- No duplication: stock items are destructed on stocking, cloned on delivery,
  quantity changed in the same call as delivery succeeds. No stale object
  references are stored.
- Unauthorized access: all owner verbs fail with one generic message so the
  stall does not reveal who the owner is to non-owners.
- Stock cap: 20 distinct entries, 99 units each, per shop.
- Saved after every state change; a failed save aborts the action message.

## 6. Audit log

One line per state change in `/log/shops/<id>` (created on first write,
literal path per CLAUDE.md #6), format:

`<ctime> <actor> <action> <detail> bal=<balance>`

Actions: `create`, `assign`, `open`, `close`, `stock`, `unstock`, `price`,
`buy`, `deposit`, `withdraw`, `reject` (for attempts denied by authority).
Closes defect D5 for shop credits only (core `add_money` is not touched).

## 7. First implementation scope

- One stall in Praxis (location to be chosen with you; candidate: a free
  room off Market Street, not `general_store`, which already has Marta).
- One owner, assigned by an admin.
- Regular credits only.
- Owner commands: `stall stock`, `stall unstock`, `stall price`, `stall open`,
  `stall close`, `stall deposit`, `stall withdraw`, `stall log`.
- Buyer commands: `list`, `buy [qty] <item>` (exact name or unique prefix, fixes D4).
- Help files, per-shop audit log.
- Initial stock: 3 to 5 existing items from `/domains/Praxis/equipment/`.

Not in v1: housing, multiple districts, auctions, black market, smuggler
exchange, mercenary bases, player sell-to-shop, rent or purchase of stalls.

## 8. Isolated runtime validation

Before touching Praxis: put the stall in `/realms/thurtea/area/` (or
`domains/Praxis/areas/test_zone.c`) with a test shop id `test_stall`. Verify, using
`pt*` test characters:

1. Stock, price, list, buy, balances on both sides.
2. Underflow, over-weight buy (credits unchanged), buy qty > stock, owner buying own stock.
3. `quit`, relog, `restart`: stock and balance identical.
4. Non-owner attempts every owner verb (all rejected, logged as `reject`).
5. Two buyers racing for the last unit (second gets "sold out").
6. `log/catch` unchanged.

## 9. Manual admin playtest checklist (after code)

| Step | Commands | Expected |
|------|----------|----------|
| Assign | `shopadmin assign test_stall ptcknight` | Owner set, log line |
| Stock | `stall stock <item> 3 100` | Item leaves inventory; `list` shows 3 @ 100 |
| Buy | as buyer `buy <item>` | Charged 100, item received, owner balance 100 |
| Withdraw | `stall withdraw 100` | Owner credits +100, balance 0 |
| Close | `stall close`, buyer `buy` | Refused |
| Persistence | restart, `list` | Same stock and prices |
| Log | `stall log` | One line per action above |

## 10. Open questions

- Which Praxis room for the first stall?
- Is a 1,000,000 credit price/total cap acceptable?
- Should staff buying from a stall be allowed (my default: yes, logged)?
- Should closed shops still show `list` to non-owners (my default: no)?

Wait for approval on the four decisions at the top before any LPC is written.

## Build notes (2026-11-16)

Deviations from the draft above, all made during implementation:

- `stall stock <item> <price>` adds ONE unit per command (repeat for more); no qty argument.
- Audit log is a flat file per shop, `/log/shop_<id>`, not a subdirectory.
- Item names match exact, then unique prefix, then unique substring (so `buy rations` finds "field rations").
- Every state change saves first (via `unguarded`) and rolls back on failure; credits and items change only after the save succeeds.
- Files: `daemon/shop_d.c`, `domains/Praxis/obj/shop_stall.c`, `cmds/mortal/_stall.c`, Staff of Dominion option 11 in `domains/adm/wiz_tools/staff_of_dominion.c`, `doc/help/user/stall`, test room `domains/Praxis/areas/stall_test.c` (temporary exit "alcove" added to `test_zone.c`), `/daemon/shop_d` in `preload.cfg`, `SHOP_D` and `SAVE_SHOPS` in the include files.
- `test_stall` was seeded by hand in `daemon/save/shops.o` (owner ptcknight) because no admin login was available. The Staff of Dominion stall menu (create/assign) is written but UNTESTED in-game (no admin login). The earlier `shopadmin` command was removed in favor of the staff.
