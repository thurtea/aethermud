# Survival needs: proposal for owner decision (2026-11-21)

Status: PROPOSAL. Nothing here is implemented. Values marked NEW are design choices made for
this proposal, not recovered history. Nothing is fatal and no save is rewritten.

## Owner statements this rests on
- Requirement (owner, 2026-11-21): vampires and any race/RCC defined as blood-dependent must be
  able to obtain and consume blood to satisfy their survival need.
- Statement typed by the owner in this session, 2026-11-21: "races like great horned dragon's dont
  need to eat or drink, races like humans do, then there is healing some race/rccs autoheal like
  great horned dragons others have to rest, or use an item". Not yet in the RiftsMUD reference notes.

## What the code has today
- No hunger, thirst or blood need for any race. std/living.c "stuffed"/"quenched" only speed
  NM3 healing (std/food.c, std/drink.c). Pools of blood restore HP or MDC to vampires only.
- Healing already differs by race (std/user.c rifts_hp_regen_tick: dragons, "regeneration" flag;
  cmds/mortal/_rest.c). Healing is not part of this proposal.

## Proposal (three separate properties, set per race, never inferred)
1. needs_food_drink (race flag). Default: unset, so nobody is affected until a race is listed.
   Proposed list: the owner names the races. Only the Great Horned Dragon is named as exempt so far.
2. blood_dependent (race flag). Proposed list: "secondary vampire", "wild vampire" (the only races
   the code already treats as blood drinkers through is_vampire_race()).
3. Healing rate: unchanged (existing code).

Resource (NEW): one saved value per need, "nourishment" and "blood", each 0..100, starting at 100.
Depletion (NEW): -1 per 10 minutes online (about 16 hours of play from full to empty). Offline time
does not count.
Satisfying (NEW): food/drink items +20 nourishment; one drink from a pool of blood +25 blood
(pools hold 3 drinks, the candidate value).
When depleted (NEW, mild, reversible): a status line in score ("Starving", "Blood-starved") and no
natural HP/SDC/MDC regeneration until fed above 0. No damage, no death, no stat loss.
Eligible blood sources: pools of blood from NPC deaths only (player deaths still leave pools as
today; feeding from them is unchanged). No other sources until named.
Pool decay: unchanged (300 seconds, existing).

## Decisions needed
1. Which races need food and drink (all others exempt), and is the Great Horned Dragon exemption final?
2. Are secondary and wild vampires the complete blood-dependent list?
3. Accept or change the NEW numbers above (range, depletion rate, feed amounts, pool drinks).
4. Accept "no natural regeneration while depleted" as the only consequence?
