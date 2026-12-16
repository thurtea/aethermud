# Armor Live Combat Verification

- **Live deployment:** 2026-11-16 19:43 AST (PID 58294, port 1122).
- **Tests run:** 2026-11-16, about 19:55 to 21:43 AST, using `pt*` test characters only (all level 1). No admin access, no source changes, no live restart.
- **Raw transcript:** session scratchpad `live_combat.log` (temporary).

**Final verdict: PASS.** All 11 tests passed on live. The one item not done on live is reboot persistence: per the constraints there was no live restart, and it was verified four times on the byte-identical test copy. There are no discrepancies from the test copy in any armor rule.

## Test environment

Damage sources available to a player on live (no admin, no new content):
- **Coalition grunts** (test zone, north of the start room): they fight **unarmed (SDC)**. Their attacks bounce off MDC armor, as the rules require. See "Pre-existing issues" for why their rifles are not wielded.
- **CS Dead Boys** (checkpoint, south of Monument Square): they hit with the **CP-40 (mega-damage)**.
- **PvP is impossible:** targets must be above level 3 (`std/living/combat.c:17,694`).

Damage is random, not fixed. Every rule was checked against the exact amounts in the combat messages plus `score`, `eq`, `examine`, and (for the talisman) the player save record. Auto-parry was turned off during fights with the player's own `autoparry off` command and turned back on afterwards.

| Character | Race / OCC | Used for |
|---|---|---|
| ptcoder | human Rogue Scholar | T1 |
| ptcknight | human Cyber-Knight | T2 (MDC suit), T7 |
| ptauditfalcon | human Wilderness Scout | T2, T3, T7, T8, T9 |
| ptatlana | Atlantean Nomad | T4 |
| ptdeploysun | Atlantean Sunaj Assassin | T5, T6, T8, T11 |
| ptauditone | human Headhunter (carries an armor talisman) | T10 |

## Results

| # | Test | Evidence (exact values and messages) | Result |
|---|---|---|---|
| 1 | SDC, no armor | Grunt "scratches you"; SDC 21→11, HP 16→16 | PASS |
| 2 | SDC + body armor | Leather jacket (SDC 30, AR 10): many "Your leather jacket absorbs N SDC. (cur/30)" lines, 30→1; body SDC stayed 38/38; "glances off your armor" on rolls under AR. MDC suit on a human (ptcknight): SDC grunt hits "bounce off your MDC armor!" | PASS |
| 3 | SDC armor reaches 0 | Dead Boy (MD): "The mega-damage blast tears through your leather jacket." / "Your leather jacket is ruined and no longer protects you." / "7 damage gets through to you."; later hits landed with no absorption, SDC 38→0 then HP; unconscious at 0, then death with 1 life spent ("Lives remaining: 4") | PASS |
| 4 | MDC, no armor | Dead Boy "hits you"; MDC 20→13 | PASS |
| 5 | MDC + MDC armor | Sunaj 40: "absorbs 12 MDC. (17/40)", "absorbs 8 MDC. (9/40)" and others; body MDC 43 untouched while the armor held | PASS |
| 6 | MDC armor reaches 0 | "absorbs 2 MDC. (0/40)" / "ruined and no longer protects you" / "3 MDC gets through to you."; later hits went to MDC, ending at 16/43 | PASS |
| 7 | Clothing isolation | Shirt, pants, ring and goggles worn with body armor (two characters): only the body armor ever absorbed; `eq` shows Eyes/Shirt/Legs/Finger rows | PASS |
| 8 | Ruined through relog | After quit/reconnect: "[SDC 0/30] (broken)" and "Condition: 0/30 SDC (ruined: needs repair)"; the same for Sunaj "[MDC 0/40] (broken)" | PASS (relog). Reboot: test copy only. |
| 9 | Griz repair, then absorb again | "bills you 300 credits ... It is no longer ruined."; credits 730→430; repeat gives "No work needed" (no charge); 30/30 after relog; then grunt hits: "absorbs 3 SDC. (27/30)", "absorbs 2 SDC. (25/30)", body unchanged; **25/30 kept after relog** | PASS |
| 10 | Talisman | Charge 100→98→92→…→22→**16**; quit/reconnect; first absorb after relog "absorbs 7 MDC. **9** MDC remaining" (16−7, exact); then 9→3→"absorbs 3 MDC. **0** MDC remaining" with the rest of that hit landing on the body; following MD hits ("hits you") had **no talisman message**; save record after another login/quit cycle: `armor_talisman", ... (["talisman_mdc":0,])` | PASS (relog). Reboot: test copy only. |
| 11 | Sunaj regression | `clan aerihman` grant (at deploy: armor, Shadow Meld, 20 slots, credits); wears, absorbs, ruins, carry-through, stays ruined through relog; Griz quotes the correct 4000 cr ("You're short", the character has 1300) | PASS (ruined-Sunaj repair not affordable for the test character; repair path proven in T9) |

**Untested on live:** reboot persistence (T8, T10). The constraints forbid a live restart without a critical error. It was verified on the byte-identical test copy, including two reboots with an empty talisman and ruined armor in containers.

## Discrepancies from the test copy

None in armor behavior. Live combat follows the same order (fields → talisman → body armor → body), the same ruin and carry-through rules, the same messages and the same persistence.

## Pre-existing issues seen on live (not caused by the armor change)

1. **`Value being indexed is zero`** at `/daemon/rifts_combat` line 722, `npc_round_active()`, called from a grunt's heart_beat (`std/monster.c:105`). `rifts_round_data` is only created by the first player combat round, so an NPC checking it before then indexes 0. `npc_round_active()` is byte-identical to the pre-deploy original. An error inside heart_beat can disable that NPC's heartbeat. Hotfix (needs approval): one line, `if(!rifts_round_data) return 0;`.
2. **`Bad argument 3 to message()`** at `std/weapon.c:141` (`cmd_wield`), from `coalition_dead_boy` `equip()`. `equip()` runs from `call_out("equip", 0)` in `create()`, possibly before the NPC is in a room, so `environment(player)` is 0 and wield aborts before `__Weapon["wielded"]` is set. This likely explains the test-zone grunts fighting unarmed. Files unchanged by the armor work.
3. NM3's pre-roll ("hits you ineffectively") drops many NPC attacks before the Rifts damage path.
4. NPCs keep hitting an unconscious character until death.
5. `rifts_lives` is not saved (already noted in the changes doc).

## Cleanup

These cannot be reversed without admin access, so they are left in place as test-character state:
- **ptauditfalcon:** died once; HP 4/13, SDC 0/38 (heals over time); spent 170 cr on clothing and 300 cr on repair; jacket 25/30.
- **ptauditone:** died once; HP low; talisman empty (0), which can be recharged with `activate talisman` (20 PPE).
- **ptdeploysun:** Sunaj armor ruined (0/40); MDC 16/43.
- **ptatlana:** MDC 13/20; owns a shirt.
- **ptcknight:** owns clothing (170 cr) and is wearing an environmental suit picked up from the start room.

Auto-parry was turned back on for every character used. A few vibro-knives were left on the start-room floor and will go at the next reboot. NPCs killed during testing respawn on room reset. No test objects or content were created.
