# Phase 1 baseline: systems the shop daemon depends on

Written 2026-11-16. Scope: source reading plus current logs and save files.
No automated login was used, nothing was changed in the lib, no shop code written.
Lib root below is `nightmare3_fluffos_v2/lib/`.

Boot under test: driver started 2026-11-16 ~14:43, clean ("Initializations
complete", port 1122). `log/catch` has not been written since 2026-11-13 09:59,
so this boot produced **zero** new catch errors.

## 1. Verified from source and current logs

| System | Finding | Where |
|--------|---------|-------|
| Credits storage | One `money` mapping per living, keyed by currency (`"credits"`). API: `query_money(type)`, `add_money(type, +/-n)`. `set_money` is a no-op on players. | `std/money.c` |
| Credits persistence | Saved inside the player `.o` (e.g. `"credits":900` in `ptauditone`). | `secure/save/users/*/` |
| Underflow | `add_money` has no balance check. If `money[type] < 1` after the add, the key is deleted. Spending more than you hold silently zeroes you. **Every caller must check funds first.** | `std/money.c:18-24` |
| Credit audit | `add_money` logs only gold-equivalent amounts >= 700 gold; for `credits` it hits `default: return`. **No credit transaction is logged anywhere.** | `std/money.c:25-34` |
| `credits` command | Read-only: prints `query_money("credits")`. | `cmds/mortal/_credits.c` |
| Bank | `/secure/daemon/bank.c` is the per-player account store, `valid_access` requires `this_player()` name == account name; `credits` is in `HARD_CURRENCIES`. Writes to `log/bank`. | `secure/daemon/bank.c`, `secure/include/money.h` |
| Economy daemon | Only tracks currency inflation rates. Unrelated to shops. | `daemon/economy.c` |
| Item move | `ob->move(dest)` returns `MOVE_OK` or a failure code (e.g. `MOVE_NO_ROOM`). Weight/containers enforced inside `move`. | `give`, `rifts_vendor` |
| Give | Items: checks `ob->get()`, living target, ghost, uses `move` result. Money: syntax is `give <n> <type> coins to <who>`, so `give 50 credits to x` does not match. | `cmds/mortal/_give.c` |
| Item persistence (players) | Only `query_auto_load()` items or `rifts_keep_item` items are saved, as `({file, args})`. Other items vanish on logout. | `std/user/autosave.c` |
| Daemon persistence | Pattern: inherit DAEMON, `save_object(SAVE_X)` / `restore_object` in `create()`; files in `daemon/save/`. | `daemon/estates.c`, `daemon/faction_d.c` |
| Vendors | `std/rifts_vendor.c` (228 lines) is the Rifts vendor mixin: `__shop_items` = key -> `({file, price, name})`, infinite stock, credits only, `list`/`buy`/`sell`/`value`. 12 NPCs use it (Praxis, Chi-Town, NGR, Lone Star, Tolkeen, wizard lounge). Legacy `/std/vendor.c` (450 lines, `buy/sell/show/list/value/cost`) is the Nightmare original. | `std/` |
| Trade | `trade <player>` / `offer` / `confirm` / `cancel`, 60 s timeout, state in `/cmds/mortal/_trade` daemon, items flagged `trade_offered`, `query_auto_load` items refused. | `cmds/mortal/_trade.c` |
| Help | `doc/help/user/shop` exists and documents the **legacy** vendor commands (`cost`, `show`, `value #`). `doc/help/user/trade` exists. | `doc/help/user/` |
| Test characters | 15 `pt*` characters (level 1, 100-1400 credits) from the July playtests plus `splynncryth` (level 20) and `thurtea` (level 15, 0 credits). | `secure/save/users/` |

## 2. Verified from prior scripted evidence

Source: `TO-DELETE/tomorrow.md`, `report.md` section 8, `tools/section8_verify4.py` (44 PASS / 0 FAIL on 2026-07-08).
These were true in July; the lib was not re-tested today.

- Chargen to live world, `eq`, `score`.
- Bank: show id -> ATM card, deposit 50 -> balance 50, withdraw 10 -> 40, close account returns credits.
- `exchange` direction bug fixed (`%s` capture instead of chained sscanf).
- MDC/SDC combat, psi-sword, autododge/autoparry, two-player radio.
- Save/restore of a full character across reconnect (implied by the multi-step suite; no dedicated credits-persistence test).

## 3. Requires manual in-game verification

See the checklist below. Nothing about vendors, `trade`, `give` of items,
containers or restart persistence of credits is covered by the scripted suite.

## 4. Confirmed defects (source reading; not yet reproduced live)

| # | Defect | Impact on shops |
|---|--------|-----------------|
| D1 | **Trade confirm never re-checks that offered items are still in the offerer's inventory.** It only checks `objectp`. Offer a sword, drop it (or give it away), and `trade confirm` moves the sword from wherever it now is into the partner's inventory. (`_trade.c` ~389-402) | Item theft/duplication pattern. Shop code must **not** copy this approach. Verify with M7. |
| D2 | **Trade confirm ignores `move()` results** and finishes with "Trade complete" even if an item did not move (weight/no room). Credits still transfer. | Partial trades. Same lesson for shop buy. |
| D3 | `rifts_vendor.shop_sell` ignores `move()`'s return, does not check `get()`, worn/wielded state, or containers with contents. Sold items pile up in the NPC forever. | Do not reuse for player stock. |
| D4 | `find_shop_key` matches substrings in **both** directions, so `buy a` or `buy e` matches an arbitrary item key. | Item-name matching in the stall must be exact or unique-prefix. |
| D5 | No credit transaction logging (see section 1). | Audit log has to be built into the shop daemon. |

Not defects, but traps: `add_money` underflow (section 1), `give` has no
`credits` form.

## 5. Historical errors, not current failures

`log/catch` (last written 2026-11-13 09:59, before this boot):

- `Error in loading object '/daemon/apprentice_d'` during preload. Not reproduced: the log has not changed on this boot and no preload error appears in `log/runtime`. Presumed fixed by the Nov 13 work. Confirm with M0.
- `Bad argument 1 to lower_case()` from `/cmds/adm/_warmboot.c` line 138 via `cmd_hook`. Dated 2026-11-13; **not reproduced and not diagnosed**. It is outside shop scope, but `warmboot` is how new daemons will be loaded, so run M0.

## Manual checklist

Characters: **A** = a `pt*` character with 400+ credits (e.g. `ptcknight`) or any mortal made fresh; **B** = a second mortal (e.g. `ptrpwiz` or another `pt*`); **W** = `thurtea` (wizard, for object/clone checks). All checks are run in the Praxis test zone or Monument Square, whichever is reachable.
"Blocks" = a failure stops shop implementation until resolved.

| ID | Check | Commands | Expected | Record on fail | Char | Blocks? |
|----|-------|----------|----------|----------------|------|---------|
| M0 | Warmboot sanity | `warmboot` as admin; `tail log/catch` | No new catch errors | Exact error, line, timestamp | W | No (flags D-history) |
| M1 | Credits query | `credits`; `score` | Same number in both | Both outputs | A | Yes |
| M2 | Credits spend | `list`, `buy <item>` at Marta (Monument Square) | Price deducted, item in `inventory` | Balance before/after, item | A | Yes |
| M3 | Credits underflow | `buy` an item costing more than you have | "You're a bit short", balance unchanged | Balance, response | A | Yes |
| M4 | Credits persistence | Note `credits`; `quit`; log back in; `credits`. Repeat once across a `./mud.sh restart` when convenient | Same balance both times | Before/after | A | Yes |
| M5 | Inventory add/remove/weight | Buy several items until "can't carry"; `drop`, `get` | Over-weight purchase refused AND credits refunded | Balance before/after the refused buy | A | Yes |
| M6 | Containers | `put <item> in <container>`; `get <item> from <container>`; `inventory` | Items move in/out, container count correct | Item/container names | A | No |
| M7 | Trade: re-check bug (D1) | A offers item X to B; A `drop X`; B `get X`; both `trade confirm` | **Expected correct behavior:** trade cancelled. **If bug:** B gets X twice / A's item moves from B | Who ended up with X, messages | A + B | No (informs design) |
| M8 | Trade: normal | A offers item + credits, B offers credits; both confirm | Items and credits swap, `credits` match | Balances, items | A + B | Yes |
| M9 | Give | `give <item> to B`; `give 50 credits to B`; `give 50 credits coins to B` | Item works; record which credit forms work | Exact responses | A + B | No |
| M10 | Item persistence | Hold a bought item, `quit`, log in | Record whether it survives (only auto_load/kept items should) | Item names kept/lost | A | Yes (decides whether stock can be stored as files) |
| M11 | Vendor sell | `value <item>`, `sell <item>` at Marta, then try selling a wielded/worn item | Offer = half value; worn item should be refused (D3 says it likely is not) | Responses, whether item still worn | A | No |
| M12 | Command/help integration | `help shop`, `help trade`, `help credits`, `commands` | Topics resolve; note legacy `shop` help text | Which topics missing | A | No |
| M13 | Permissions | As A: `update` a file under `/realms/thurtea/`; as W: `clone` an item into A | A refused, W allowed | Messages | A + W | Yes |
| M14 | Room ownership pattern | Visit an estate/realtor room if one is reachable; `help estate` | Record how ownership is checked | What identifies the owner | W | No (design input) |

## Result

Source reading finds no blocker to starting the design. Four of the manual
checks (M1-M5, M8, M10, M13) must pass before shop code is written. The big
design consequences are: write credit logging into the shop daemon, never
trust item references across turns (D1), always check `move()` (D2, D3), and
do not persist stock as live objects (M10).
