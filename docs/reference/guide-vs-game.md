# Reference guide versus the game (2026-12-01)

Guide: `/home/thurtea/Documents/reference-guide-file-aethermud.txt`, the owner's answer sheet for mechanics and numbers (a text
copy of the 1991 core rulebook, 11,428 lines). It is copyrighted, so statements below are short paraphrases with the
guide's line number; nothing is copied. Game: `nightmare3_fluffos_v2/lib/` as live on 2026-12-01. "Fixed in guide1"
means built in `worktrees/guide1-20261201`, tested by suite guide1, not installed.

How it was read: the guide is too long to read in one pass, so it was read by topic (combat, damage, pools, recovery,
saves, carry, skills, spells, psionics, the power armor and vehicles the game has). The skill, spell and psionic rows
are parsed from the guide's own lists and checked against the game's tables by program; ambiguous names were checked
by hand. The attribute bonus chart (guide lines 467-480) lost its number columns in the text copy, so every P.P.,
P.S. and M.E. bonus is "not testable" here.

States: **matches**; **differs** (a defect, or a decision where it says so); **missing**; **not testable**.

## 1. Combat, damage and pools

| Topic | Guide (paraphrase, line) | Game (file:line) | State |
|---|---|---|---|
| Melee round | A melee is exactly 15 seconds of game time (2168) | `ROUND_DURATION 15` real seconds, all of a side's attacks fire as one block, then a 15 s wait (`daemon/rifts_combat.c:8`, `:700-740`) | differs: decision (Q2; owner remembers fast combat) |
| Attacks per melee | Every player character starts with 2; hand to hand and boxing add more; supernatural beings 2 to 6 (2328) | Minimum 2 for everyone; an approximate table by O.C.C. (2 to 6), +1/+2 at P.P. 16/18, +1 at levels 3, 6, 9, 12, 15 (`rifts_combat.c:142-205`, `:578-626`) | minimum matches; the rest differs: decision (Q3) |
| Untrained fighter | One attack and no automatic parry without hand to hand (2124) | Every character gets at least 2 and auto-parry (`rifts_combat.c:143`, autoparry `:1404`) | differs: part of Q3 |
| Dodge | Dodging uses one attack; roll above the strike (2159) | Autododge and autoparry exist; dodge cost not read in this pass | not testable here |
| 1 M.D. and S.D.C. | 1 M.D. = about 100 S.D.C. or 100 H.P. (805-807, 2371-2372) | `MD_TO_SDC 100` everywhere (mdweapons, `rifts_combat.c:12`); owner confirmed 2026-11-30 and again 2026-12-01 | matches |
| S.D.C. weapons on M.D.C. | Normal weapons do no damage to M.D.C. structures, even if their total passes 100 (2374); only a single explosive or missile over 100 S.D.C. counts, every 100 = 1 M.D., rounded down (822) | Owner 2026-12-07 (Q1 closed): each S.D.C. hit converts on its own, 100 = 1 M.D., rounded down, nothing carried over, which is the guide's rule and N1 together; built as sdcmdc-20261207 (not installed); live code still scratches the S.D.C. buffer then bounces | matches once sdcmdc is installed |
| Armor rating on M.D.C. | A.R. does not apply to power armor, robots or M.D.C. structures (2378) | MDC armor soaks with no A.R. roll; S.D.C. armor uses A.R. (`rifts_combat.c:1491-1545`) | matches |
| Hit points | P.E. + 1D6 at first level, +1D6 per level (645-650) | Human P.E. + 1D6 (`daemon/rifts.c:669-693`); some races P.E. + 2D6 | matches for humans; other races not in the guide |
| Physical S.D.C. | Scholars and magic users 4D6, psychics 3D6, men of arms 1D4x10, plus O.C.C. and skill bonuses (652) | Humans 1D4x10 + P.E. at creation, before any O.C.C. (`rifts.c:580-587`) | differs: decision (Q4) |
| Dragons and S.D.C. | Dragons get no physical S.D.C. (652) | M.D.C. races get S.D.C. = P.E. x 2, dragons included (`domains/Praxis/setter.c:367`, `:413`) | differs: fixed in guide1 (dragons 0; answers the open verify-v1a mismatch of 2026-11-26) |
| Damage order | S.D.C. first, then H.P. (656) | hit_sdc_body: S.D.C., then H.P. (`rifts_combat.c`, mdweapons) | matches |
| Coma and death | At 0 H.P. a coma; death below minus P.E. (672-676) | Unconscious at 0, death at -10 for everyone, marked approx (`rifts_combat.c:1571`, `:1663`) | differs: no decision needed, next batch (guide2) |
| Recovery | No treatment 2 H.P. and 4 S.D.C. a day; professional 2 then 4 H.P. a day and 6 S.D.C. (662-664) | `std/user.c:2127-2203` (and the C3 table): human 1 H.P. per 30 real minutes, Juicer 1 S.D.C./H.P. per 2 minutes, and so on | differs: decision on the time scale (Q5); the C3 placeholder stays |
| I.S.P. recovery | Meditation 6 an hour; sleep or rest 2 an hour (5170) | 2 an hour active, 6 resting or meditating (`rifts_combat.c:1719-1760`) | differs: decision (Q10) |
| Save vs psionics | 15 non-psionic, 12 minor and major psionic, 10 master psionic and psychic R.C.C.s (5177-5179) | 15 for every target (`daemon/rifts_psionics_d.c:324-335`); the 'saving throws' display shows 10 (`cmds/mortal/_saving_throws.c:50`) | differs: fixed in guide1 |
| Save vs spell magic | Base 12 (6464) | Display 12 minus M.E. bonus (`_saving_throws.c:49`) | matches the base; bonuses not testable |
| Carry | P.S. x 10 lb; P.S. 17+ x 20; supernatural P.S. 18+ x 50; lift twice the carry (601-605) | x 10 and x 20 (`std/living.c:263-270`, carrylimit); no supernatural rule; no lift rule | x 10/x 20 match; supernatural fixed in guide1 (race flag supernatural_ps); lift missing (no lift action in the game) |
| Juicer | +2 attacks, P.P. at least 20, +4 initiative, automatic parry or dodge, S.D.C. +1D4x100, H.P. +1D4x10 (3653-3658) | Juicer base 6 attacks in the approximate table; the rest not checked in this pass | not testable here (part of Q3) |
| Power armor main body | SAMAS 250 (8185), Samson NG-X9 240 (9010), Glitter Boy 770 (9364) | SAMAS 200, Samson NG-EX10 160, Glitter Boy 400, each one pool (`domains/Praxis/equipment/power_armor/`) | SAMAS and Glitter Boy fixed in guide1; Samson differs: decision (Q9, model name and flight differ) |
| Wastelander motorcycle | Main body 45 (9699) | `set_mdc(25)` (`equipment/vehicles/ng_wastelander.c:28`) | differs: fixed in guide1 |
| Behemoth Explorer (EX-5) | Main body 500 (9309) | N9 placeholder pool 800 (defaults1) | fixed in guide1: 500, no longer a placeholder |
| Lives | Not in the guide | 5 lives and the death and recovery scene (`daemon/death_d.c`, owner design 2026-11-22) | not in the guide (owner design) |

## 2. Placeholders from 2026-12-01, against the guide

| Placeholder | Guide | Result |
|---|---|---|
| Skill chemistry: analytical | 25% +5% per level (1969) | Confirmed; no longer a placeholder (guide1 removes the marker) |
| Skills law: general, heraldry, holography | Not in the guide | Stay PLACEHOLDER |
| Race healing rates (C3) | Gives day rates for treatment, nothing by race | Stays PLACEHOLDER until Q5 |
| OOC colors (C4) | Not in the guide (a game interface) | Stays PLACEHOLDER |
| EX-5 hull (N9) | Behemoth Explorer main body 500 (9309) | Replaced: 500 (guide1) |
| Power armor HUD (N10) | Not in the guide | Stays PLACEHOLDER |
| Companions (N7) | Not in the guide | Stays PLACEHOLDER |
| 10 help topics (C2) | Not in the guide (2009 help index pages) | Stay PLACEHOLDER, "not recreated" |

## 3. Skills (guide list versus daemon/rifts_skills.c)

| Guide skill | Guide | Game | State |
|---|---|---|---|
| aircraft mechanics | 25% +5% (line 1817) | 25% +5% `daemon/rifts_skills.c:365` | matches |
| airplane | 50% +4% (line 1917) | 50% +4% `daemon/rifts_skills.c:359` | matches |
| anthropology | 20% +5% (line 1960) | 20% +5% `daemon/rifts_skills.c:414` | matches |
| archaeology | 20% +5% (line 1964) | 20% +5% `daemon/rifts_skills.c:416` | matches |
| art | 35% +5% (line 1976) | 30% +5% `daemon/rifts_skills.c:323` | differs: fixed in guide1-20261201 |
| astronomy | 25% +5% (line 1965) | 30% +5% `daemon/rifts_skills.c:278` | differs: fixed in guide1-20261201 |
| automobile | 60% +2% (line 1918) | 60% +4% `daemon/rifts_skills.c:70` | differs: fixed in guide1-20261201 |
| automotive mechanics | 25% +5% (line 1819) | 25% +5% `daemon/rifts_skills.c:363` | matches |
| basic electronics | 30% +5% (line 1784) | 40% +5% `daemon/rifts_skills.c:297` | differs: fixed in guide1-20261201 |
| biology | 30% +5% (line 1966) | 30% +5% `daemon/rifts_skills.c:132` | matches |
| boat building | 25% +5% (line 2029) | 20% +4% `daemon/rifts_skills.c:203` | differs: fixed in guide1-20261201 |
| boat: motor and hydrofoils | 55% +5% (line 1920) | - | missing (content; question Q12) |
| boat: sail type | 60% +5% (line 1919) | - | missing (content; question Q12) |
| botany | 25% +5% (line 1967) | 25% +5% `daemon/rifts_skills.c:412` | matches |
| carpentry | 25% +5% (line 2030) | - | missing (content; question Q12) |
| chemistry | 30% +5% (line 1968) | 30% +5% `daemon/rifts_skills.c:134` | matches |
| chemistry - analytical | 25% +5% (line 1969) | - | missing live; built (defaults1, 25%/+5%, now confirmed) |
| climbing | 40% +5% (line 1890) | 40% +5% `daemon/rifts_skills.c:157` | matches |
| computer hacking | 15% +5% (line 1946) | 30% +5% `daemon/rifts_skills.c:290` | differs: fixed in guide1-20261201 |
| computer operation | 40% +5% (line 1977) | 40% +5% `daemon/rifts_skills.c:102` | matches |
| computer programming | 30% +5% (line 1979) | 30% +5% `daemon/rifts_skills.c:104` | matches |
| computer repair | 25% +5% (line 1785) | 35% +5% `daemon/rifts_skills.c:300` | differs: fixed in guide1-20261201 |
| concealment | 20% +4% (line 1947) | 20% +4% `daemon/rifts_skills.c:189` | matches |
| cook | 35% +5% (line 1774) | 35% +5% `daemon/rifts_skills.c:421` | matches |
| criminal sciences & forensics | 35% +5% (line 1830) | - | missing (content; question Q12) |
| cryptography | 25% +5% (line 1760) | - | missing (content; question Q12) |
| dance | 30% +5% (line 1775) | 30% +5% `daemon/rifts_skills.c:329` | matches |
| demolitions disposal | 60% +3% (line 1849) | - | missing (content; question Q12) |
| detect ambush | 30% +5% (line 1792) | 35% +5% `daemon/rifts_skills.c:163` | differs: fixed in guide1-20261201 |
| detect concealment | 25% +5% (line 1793) | 25% +5% `daemon/rifts_skills.c:165` | matches |
| disguise | 25% +5% (line 1794) | 25% +5% `daemon/rifts_skills.c:180` | matches |
| electrical engineer | 30% +5% (line 1786) | 30% +5% `daemon/rifts_skills.c:295` | matches |
| escape artist | 30% +5% (line 1796) | 30% +5% `daemon/rifts_skills.c:395` | matches |
| first aid | 45% +5% (line 1831) | 45% +5% `daemon/rifts_skills.c:124` | matches |
| fishing | 40% +5% (line 1776) | 40% +5% `daemon/rifts_skills.c:153` | matches |
| forgery | 20% +5% (line 1797) | 20% +4% `daemon/rifts_skills.c:178` | differs: owner decision 2026-11-23 says +4 (question Q6) |
| helicopter | 35% +5% (line 1922) | 35% +4% `daemon/rifts_skills.c:357` | differs: fixed in guide1-20261201 |
| horsemanship | 40% +4% (line 1923) | 40% +5% `daemon/rifts_skills.c:256` | differs: fixed in guide1-20261201 |
| hover craft (ground) | 50% +5% (line 1925) | - | missing (content; question Q12) |
| identify plants & fruits | 25% +5% (line 2033) | 25% +5% `daemon/rifts_skills.c:261` | matches |
| jet aircraft | 40% +4% (line 1927) | - | missing (content; question Q12) |
| jet fighters | 40% +4% (line 1928) | - | missing (content; question Q12) |
| jet packs | 42% +4% (line 1929) | - | missing (content; question Q12) |
| laser | 30% +5% (line 1761) | - | missing (content; question Q12) |
| locksmith | 25% +5% (line 1821) | 25% +5% `daemon/rifts_skills.c:393` | matches |
| lore - demons and monsters | 25% +5% (line 2000) | 25% +5% `daemon/rifts_skills.c:233` | matches |
| lore - faerie | 25% +5% (line 2001) | 25% +5% `daemon/rifts_skills.c:274` | matches |
| mechanical engineer | 25% +5% (line 1822) | 25% +5% `daemon/rifts_skills.c:116` | matches |
| motorcycle | 60% +4% (line 1930) | 60% +4% `daemon/rifts_skills.c:350` | matches |
| navigation | 40% +5% (line 1941) | 40% +5% `daemon/rifts_skills.c:246` | matches |
| optic systems | 30% +5% (line 1762) | 30% +5% `daemon/rifts_skills.c:377` | matches |
| palming | 20% +5% (line 1948) | 20% +5% `daemon/rifts_skills.c:397` | matches |
| paramedic | 40% +5% (line 1836) | 40% +5% `daemon/rifts_skills.c:126` | matches |
| pathology | 40% +5% (line 1845) | 30% +5% `daemon/rifts_skills.c:136` | differs: fixed in guide1-20261201 |
| photography | 35% +5% (line 2002) | 35% +5% `daemon/rifts_skills.c:375` | matches |
| pick locks | 30% +5% (line 1807) | 30% +5% `daemon/rifts_skills.c:172` | matches |
| pick pockets | 25% +5% (line 1808) | 25% +5% `daemon/rifts_skills.c:174` | matches |
| play musical instrument | 35% +5% (line 1777) | 30% +5% `daemon/rifts_skills.c:332` | differs: fixed in guide1-20261201 |
| preserve food | 25% +5% (line 2036) | 25% +5% `daemon/rifts_skills.c:426` | matches |
| prowl | 25% +5% (line 1900) | 25% +5% `daemon/rifts_skills.c:191` | matches |
| radio: basic | 45% +5% (line 1763) | 45% +5% `daemon/rifts_skills.c:100` | matches |
| radio: scramblers | 35% +5% (line 1764) | - | missing (content; question Q12) |
| read sensory equipment | 30% +5% (line 1942) | 30% +5% `daemon/rifts_skills.c:110` | matches |
| robot electronics | 30% +5% (line 1789) | 30% +5% `daemon/rifts_skills.c:303` | matches |
| robot mechanics | 20% +5% (line 1823) | 30% +5% `daemon/rifts_skills.c:118` | differs: fixed in guide1-20261201 |
| robots and power armor | 56% +3% (line 1931) | - | missing (content; question Q12) |
| s.c.u.b.a. | 50% +5% (line 1906) | - | missing (content; question Q12) |
| skin and prepare animal hides | 30% +5% (line 2037) | 30% +5% `daemon/rifts_skills.c:431` | matches |
| streetwise | 20% +4% (line 1954) | 20% +4% `daemon/rifts_skills.c:184` | matches |
| swimming | 50% +5% (line 1905) | 50% +5% `daemon/rifts_skills.c:155` | matches |
| t.v/video | 25% +4% (line 1770) | - | missing (content; question Q12) |
| tanks and apcs | 36% +4% (line 1938) | 36% +4% `daemon/rifts_skills.c:355` | matches |
| track animals | 20% +5% (line 2039) | 30% +5% `daemon/rifts_skills.c:145` | differs: fixed in guide1-20261201 |
| tracking | 25% +5% (line 1813) | 30% +5% `daemon/rifts_skills.c:145` | differs: fixed in guide1-20261201 |
| truck | 40% +4% (line 1937) | 40% +4% `daemon/rifts_skills.c:352` | matches |
| weapon systems | 40% +5% (line 1943) | 40% +5% `daemon/rifts_skills.c:112` | matches |
| weapons engineer | 25% +5% (line 1824) | 25% +5% `daemon/rifts_skills.c:120` | matches |
| wilderness survival | 30% +5% (line 1814) | 40% +5% `daemon/rifts_skills.c:140` | differs: fixed in guide1-20261201 |
| writing | 25% +5% (line 2003) | 25% +5% `daemon/rifts_skills.c:325` | matches |

## 4. Spells (guide list versus daemon/rifts_spells_d.c, P.P.E.)

| Guide spell | Guide | Game | State |
|---|---|---|---|
| agony | 20 (line 6545) | - | missing (content; question Q12) |
| amulet | 290 (line 6545) | 75 `daemon/rifts_spells_d.c:414` | differs: fixed in guide1-20261201 |
| animate/control dead | 20 (line 6546) | - | missing (content; question Q12) |
| anti magic cloud | 140 (line 6546) | 140 `daemon/rifts_spells_d.c:474` | matches |
| apparition | 20 (line 6546) | - | missing (content; question Q12) |
| armor of ithan | 10 (line 6547) | 10 `daemon/rifts_spells_d.c:270` | matches |
| astral projection | 10 (line 6547) | 15 `daemon/rifts_spells_d.c:178` | differs: fixed in guide1-20261201 |
| banishment | 65 (line 6548) | - | missing (content; question Q12) |
| befuddle | 3 (line 6549) | - | missing (content; question Q12) |
| blind | 6 (line 6550) | - | missing (content; question Q12) |
| blinding flash | 1 (line 6551) | 1 `daemon/rifts_spells_d.c:118` | matches |
| breathe without air | 5 (line 6551) | - | missing (content; question Q12) |
| call lightning | 15 (line 6551) | 15 `daemon/rifts_spells_d.c:332` | matches |
| calling | 8 (line 6552) | 140 `daemon/rifts_spells_d.c:510` | differs: fixed in guide1-20261201 |
| calm storms | 200 (line 6553) | - | missing (content; question Q12) |
| carpet of adhesion | 10 (line 6553) | 10 `daemon/rifts_spells_d.c:252` | matches |
| chameleon | 6 (line 6553) | 6 `daemon/rifts_spells_d.c:130` | matches |
| charismatic aura | 10 (line 6554) | 6 `daemon/rifts_spells_d.c:222` | differs: fixed in guide1-20261201 |
| circle of flame | 10 (line 6554) | 20 `daemon/rifts_spells_d.c:274` | differs: fixed in guide1-20261201 |
| climb | 3 (line 6554) | - | missing (content; question Q12) |
| cloud of smoke | 2 (line 6555) | 2 `daemon/rifts_spells_d.c:114` | matches |
| commune with spirits | 25 (line 6556) | - | missing (content; question Q12) |
| compulsion | 20 (line 6585) | - | missing (content; question Q12) |
| concealment | 6 (line 6589) | - | missing (content; question Q12) |
| constrain being | 20 (line 6590) | 10 `daemon/rifts_spells_d.c:174` | differs: fixed in guide1-20261201 |
| control/enslave entity | 80 (line 6591) | - | missing (content; question Q12) |
| create magic scroll | 100 (line 6594) | 40 `daemon/rifts_spells_d.c:440` | differs: fixed in guide1-20261201 |
| create mummy | 160 (line 6593) | - | missing (content; question Q12) |
| create zombie | 250 (line 6592) | 50 `daemon/rifts_spells_d.c:410` | differs: fixed in guide1-20261201 |
| cure illness | 15 (line 6594) | - | missing (content; question Q12) |
| cure minor disorders | 10 (line 6594) | - | missing (content; question Q12) |
| curse: phobia | 40 (line 6595) | - | missing (content; question Q12) |
| death trance | 1 (line 6596) | 6 `daemon/rifts_spells_d.c:206` | differs: fixed in guide1-20261201 |
| detect concealment | 6 (line 6597) | 6 `daemon/rifts_spells_d.c:182` | matches |
| dimensional portal | 1000 (line 6598) | - | missing (content; question Q12) |
| dispel magic barrier | 20 (line 6598) | 20 `daemon/rifts_spells_d.c:362` | matches |
| domination | 10 (line 6598) | 10 `daemon/rifts_spells_d.c:306` | matches |
| energy bolt | 5 (line 6600) | 5 `daemon/rifts_spells_d.c:91` | matches |
| energy disruption | 12 (line 6601) | 30 `daemon/rifts_spells_d.c:426` | differs: fixed in guide1-20261201 |
| energy field | 10 (line 6599) | 10 `daemon/rifts_spells_d.c:284` | matches |
| escape | 8 (line 6558) | 8 `daemon/rifts_spells_d.c:310` | matches |
| exorcism | 30 (line 6559) | 15 `daemon/rifts_spells_d.c:154` | differs: fixed in guide1-20261201 |
| extinguish fire | 4 (line 6560) | - | missing (content; question Q12) |
| eyes of the wolf | 25 (line 6560) | - | missing (content; question Q12) |
| eyes of thoth | 8 (line 6560) | 8 `daemon/rifts_spells_d.c:384` | matches |
| familiar link | 55 (line 6560) | - | missing (content; question Q12) |
| fear | 5 (line 6561) | 5 `daemon/rifts_spells_d.c:134` | matches |
| fingers of wind | 5 (line 6562) | - | missing (content; question Q12) |
| fire ball | 10 (line 6562) | 10 `daemon/rifts_spells_d.c:248` | matches |
| fire bolt | 7 (line 6563) | 7 `daemon/rifts_spells_d.c:266` | matches |
| float in air | 5 (line 6563) | - | missing (content; question Q12) |
| fly | 15 (line 6563) | 15 `daemon/rifts_spells_d.c:314` | matches |
| fly as the eagle | 25 (line 6564) | - | missing (content; question Q12) |
| fool's gold | 10 (line 6564) | - | missing (content; question Q12) |
| fuel flame | 5 (line 6564) | - | missing (content; question Q12) |
| globe of daylight | 2 (line 6565) | 2 `daemon/rifts_spells_d.c:79` | matches |
| globe of silence | 20 (line 6565) | 8 `daemon/rifts_spells_d.c:210` | differs: fixed in guide1-20261201 |
| hallucination | 30 (line 6565) | - | missing (content; question Q12) |
| heal wounds | 10 (line 6566) | 6 `daemon/rifts_spells_d.c:94` | differs: fixed in guide1-20261201 |
| heavy breathing | 3 (line 6567) | - | missing (content; question Q12) |
| horrific illusion | 10 (line 6568) | 12 `daemon/rifts_spells_d.c:318` | differs: fixed in guide1-20261201 |
| id barrier | 600 (line 6569) | - | missing (content; question Q12) |
| ignite fire | 6 (line 6570) | 6 `daemon/rifts_spells_d.c:288` | matches |
| impenetrable wall of force | 600 (line 6587) | - | missing (content; question Q12) |
| impervious to energy | 20 (line 6603) | 20 `daemon/rifts_spells_d.c:322` | matches |
| impervious to fire | 5 (line 6603) | 12 `daemon/rifts_spells_d.c:142` | differs: fixed in guide1-20261201 |
| impervious to poison | 5 (line 6603) | - | missing (content; question Q12) |
| invisibility: simple | 6 (line 6603) | 6 `daemon/rifts_spells_d.c:256` | matches |
| invisibility: superior | 20 (line 6603) | - | missing (content; question Q12) |
| invulnerability | 25 (line 6604) | - | missing (content; question Q12) |
| levitation | 5 (line 6605) | 5 `daemon/rifts_spells_d.c:122` | matches |
| ley line transmission | 30 (line 6606) | - | missing (content; question Q12) |
| life drain | 25 (line 6606) | 50 `daemon/rifts_spells_d.c:432` | differs: fixed in guide1-20261201 |
| locate | 30 (line 6607) | 30 `daemon/rifts_spells_d.c:388` | matches |
| luck curse | 40 (line 6608) | 10 `daemon/rifts_spells_d.c:234` | differs: fixed in guide1-20261201 |
| magic net | 7 (line 6610) | 7 `daemon/rifts_spells_d.c:126` | matches |
| magic pigeon | 20 (line 6609) | - | missing (content; question Q12) |
| mask of deceit | 15 (line 6611) | 15 `daemon/rifts_spells_d.c:300` | matches |
| memory bank | 12 (line 6611) | - | missing (content; question Q12) |
| metamorphosis: animal | 25 (line 6524) | 20 `daemon/rifts_spells_d.c:326` | differs: fixed in guide1-20261201 |
| metamorphosis: human | 40 (line 6613) | - | missing (content; question Q12) |
| metamorphosis: insect | 60 (line 6614) | - | missing (content; question Q12) |
| metamorphosis: mist | 250 (line 6612) | - | missing (content; question Q12) |
| metamorphosis: superior | 100 (line 6523) | 30 `daemon/rifts_spells_d.c:406` | differs: fixed in guide1-20261201 |
| minor curse | 35 (line 6525) | - | missing (content; question Q12) |
| multiple image | 7 (line 6526) | 7 `daemon/rifts_spells_d.c:292` | matches |
| mute | 50 (line 6527) | - | missing (content; question Q12) |
| mystic alarm | 5 (line 6529) | 10 `daemon/rifts_spells_d.c:194` | differs: fixed in guide1-20261201 |
| mystic portal | 60 (line 6528) | 60 `daemon/rifts_spells_d.c:370` | matches |
| negate magic | 30 (line 6531) | 30 `daemon/rifts_spells_d.c:396` | matches |
| negate poisons/toxins | 5 (line 6530) | - | missing (content; question Q12) |
| oracle | 30 (line 6532) | - | missing (content; question Q12) |
| paralysis: lesser | 5 (line 6533) | - | missing (content; question Q12) |
| protection circle: simple | 45 (line 6534) | 30 `daemon/rifts_spells_d.c:374` | differs: fixed in guide1-20261201 |
| protection circle: superior | 300 (line 6534) | - | missing (content; question Q12) |
| reduce: self | 20 (line 6535) | - | missing (content; question Q12) |
| remove curse | 140 (line 6536) | - | missing (content; question Q12) |
| repel animals | 7 (line 6537) | 5 `daemon/rifts_spells_d.c:226` | differs: fixed in guide1-20261201 |
| resist fire | 6 (line 6538) | - | missing (content; question Q12) |
| restoration | 750 (line 6539) | 30 `daemon/rifts_spells_d.c:344` | differs: fixed in guide1-20261201 |
| sanctum | 390 (line 6540) | - | missing (content; question Q12) |
| seal | 7 (line 6541) | - | missing (content; question Q12) |
| see aura | 6 (line 6542) | 4 `daemon/rifts_spells_d.c:138` | differs: fixed in guide1-20261201 |
| see the invisible | 4 (line 6543) | - | missing (content; question Q12) |
| sense evil | 2 (line 6543) | 2 `daemon/rifts_spells_d.c:82` | matches |
| sense magic | 4 (line 6572) | 4 `daemon/rifts_spells_d.c:85` | matches |
| shadow meld | 10 (line 6573) | 6 `daemon/rifts_spells_d.c:296` | differs: fixed in guide1-20261201 |
| sickness | 50 (line 6574) | - | missing (content; question Q12) |
| sleep | 10 (line 6575) | - | missing (content; question Q12) |
| speed of the snail | 50 (line 6576) | - | missing (content; question Q12) |
| stone to flesh | 30 (line 6576) | - | missing (content; question Q12) |
| summon and control animals | 125 (line 6580) | - | missing (content; question Q12) |
| summon and control canine | 50 (line 6577) | - | missing (content; question Q12) |
| summon and control entity | 250 (line 6580) | - | missing (content; question Q12) |
| summon and control rain | 200 (line 6577) | - | missing (content; question Q12) |
| summon and control rodents | 70 (line 6577) | - | missing (content; question Q12) |
| summon and control storm | 300 (line 6580) | - | missing (content; question Q12) |
| summon fog | 140 (line 6576) | 30 `daemon/rifts_spells_d.c:418` | differs: fixed in guide1-20261201 |
| summon shadow beast | 140 (line 6577) | - | missing (content; question Q12) |
| superhuman speed | 10 (line 6580) | - | missing (content; question Q12) |
| superhuman strength | 10 (line 6581) | - | missing (content; question Q12) |
| swim as a fish | 6 (line 6581) | - | missing (content; question Q12) |
| talisman | 500 (line 6582) | - | missing (content; question Q12) |
| telekinesis | 6 (line 6583) | 8 `daemon/rifts_spells_d.c:278` | differs: fixed in guide1-20261201 |
| teleport: lesser | 15 (line 6587) | 40 `daemon/rifts_spells_d.c:422` | differs: mapping unclear (question Q7) |
| teleport: superior | 600 (line 6616) | 40 `daemon/rifts_spells_d.c:422` | differs: mapping unclear (question Q7) |
| thunderclap | 4 (line 6617) | 4 `daemon/rifts_spells_d.c:88` | matches |
| time hole | 210 (line 6618) | 120 `daemon/rifts_spells_d.c:496` | differs: fixed in guide1-20261201 |
| time slip | 20 (line 6619) | 20 `daemon/rifts_spells_d.c:352` | matches |
| tongues | 12 (line 6620) | 10 `daemon/rifts_spells_d.c:262` | differs: fixed in guide1-20261201 |
| trance | 10 (line 6621) | - | missing (content; question Q12) |
| transferal | 50 (line 6622) | - | missing (content; question Q12) |
| transformation | 2000 (line 6623) | - | missing (content; question Q12) |
| turn dead | 6 (line 6624) | - | missing (content; question Q12) |
| wards | 90 (line 6625) | - | missing (content; question Q12) |
| water to wine | 40 (line 6626) | - | missing (content; question Q12) |
| wind rush | 20 (line 6626) | 8 as `windrush` `daemon/rifts_spells_d.c` | differs (corrected 2026-12-02: same spell, game name windrush; cost 8 is the owner's recollection-era value, see owner-decisions Needs owner) |
| wisps of confusion | 40 (line 6627) | 8 `daemon/rifts_spells_d.c:242` | differs: fixed in guide1-20261201 |
| words of truth | 15 (line 6627) | 8 `daemon/rifts_spells_d.c:162` | differs: fixed in guide1-20261201 |

## 5. Psionics (guide list versus daemon/rifts_psionics_d.c, I.S.P.)

| Guide power | Guide | Game | State |
|---|---|---|---|
| alter aura | 2 (line 5245) | - | missing (content; question Q12) |
| astral projection | 8 (line 5231) | - | missing (content; question Q12) |
| bio-manipulation | 10 (line 5257) | 8 `daemon/rifts_psionics_d.c:188` | differs: fixed in guide1-20261201 |
| bio-regeneration (super) | 20 (line 5258) | 10 `daemon/rifts_psionics_d.c:126` | differs: mapping unclear (question Q8) |
| clairvoyance | 4 (line 5232) | 4 `daemon/rifts_psionics_d.c:192` | matches |
| deaden pain | 4 (line 5220) | 4 `daemon/rifts_psionics_d.c:164` | matches |
| death trance | 1 (line 5246) | - | missing (content; question Q12) |
| detect psionics | 6 (line 5221) | 6 `daemon/rifts_psionics_d.c:132` | matches |
| ectoplasm | varies (line 5246) | 6 `daemon/rifts_psionics_d.c:228` | not testable (cost varies) |
| electrokinesis | varies (line 5258) | 8 `daemon/rifts_psionics_d.c:232` | not testable (cost varies) |
| empathic transmission | 6 (line 5258) | 4 `daemon/rifts_psionics_d.c:244` | differs: fixed in guide1-20261201 |
| empathy | 4 (line 5233) | 4 `daemon/rifts_psionics_d.c:98` | matches |
| exorcism | 10 (line 5222) | - | missing (content; question Q12) |
| group mind block | 22 (line 5258) | 12 `daemon/rifts_psionics_d.c:220` | differs: fixed in guide1-20261201 |
| healing touch | 6 (line 5223) | 6 `daemon/rifts_psionics_d.c:152` | matches |
| hydrokinesis | varies (line 5258) | - | missing (content; question Q12) |
| hypnotic suggestion | 6 (line 5258) | 6 `daemon/rifts_psionics_d.c:236` | matches |
| impervious to cold | 2 (line 5246) | - | missing (content; question Q12) |
| impervious to fire | 4 (line 5246) | - | missing (content; question Q12) |
| impervious to poison | 4 (line 5246) | - | missing (content; question Q12) |
| increased healing | 10 (line 5224) | 0 `daemon/rifts_psionics_d.c:160` | differs: fixed in guide1-20261201 |
| induce sleep | 4 (line 5225) | 4 `daemon/rifts_psionics_d.c:172` | matches |
| levitation | varies (line 5246) | - | missing (content; question Q12) |
| mentally possess others | 30 (line 5258) | - | missing (content; question Q12) |
| mind block | 4 (line 5234) | 4 `daemon/rifts_psionics_d.c:90` | matches |
| mind block auto-defense | special (line 5259) | - | missing (content; question Q12) |
| mind bolt | varies (line 5259) | 6 `daemon/rifts_psionics_d.c:114` | not testable (cost varies) |
| mind bond | 10 (line 5260) | - | missing (content; question Q12) |
| mind wipe | special (line 5260) | 12 `daemon/rifts_psionics_d.c:284` | not testable (cost varies) |
| nightvision | 4 (line 5248) | 2 `daemon/rifts_psionics_d.c:180` | differs: fixed in guide1-20261201 |
| object read | 6 (line 5235) | 6 `daemon/rifts_psionics_d.c:102` | matches |
| p.p.e. shield | 10 (line 5261) | - | missing (content; question Q12) |
| presence sense | 4 (line 5236) | 4 `daemon/rifts_psionics_d.c:252` | matches |
| psi-shield | 30 (line 5262) | 10 `daemon/rifts_psionics_d.c:200` | differs: fixed in guide1-20261201 |
| psi-sword | 30 (line 5263) | 10 `daemon/rifts_psionics_d.c:122` | differs: fixed in guide1-20261201 |
| psychic diagnosis | 4 (line 5226) | 4 `daemon/rifts_psionics_d.c:156` | matches |
| psychic purification | 8 (line 5227) | 10 `daemon/rifts_psionics_d.c:224` | differs: fixed in guide1-20261201 |
| psychic surgery | 14 (line 5228) | 14 `daemon/rifts_psionics_d.c:168` | matches |
| pyrokinesis | varies (line 5263) | 6 `daemon/rifts_psionics_d.c:138` | not testable (cost varies) |
| resist fatigue | 4 (line 5229) | - | missing (content; question Q12) |
| resist hunger | 2 (line 5250) | - | missing (content; question Q12) |
| resist thirst | 6 (line 5251) | - | missing (content; question Q12) |
| see aura | 6 (line 5237) | - | missing (content; question Q12) |
| see the invisible | 4 (line 5238) | 4 `daemon/rifts_psionics_d.c:184` | matches |
| sense evil | 2 (line 5238) | 2 `daemon/rifts_psionics_d.c:106` | matches |
| sense magic | 3 (line 5239) | 4 `daemon/rifts_psionics_d.c:264` | differs: fixed in guide1-20261201 |
| sixth sense | 2 (line 5240) | 2 `daemon/rifts_psionics_d.c:110` | matches |
| speed reading | 2 (line 5241) | - | missing (content; question Q12) |
| summon inner strength | 4 (line 5252) | 8 `daemon/rifts_psionics_d.c:276` | differs: fixed in guide1-20261201 |
| telekinesis | varies (line 5252) | 2 `daemon/rifts_psionics_d.c:94` | not testable (cost varies) |
| telekinetic force field | 30 (line 5264) | 10 `daemon/rifts_psionics_d.c:280` | differs: fixed in guide1-20261201 |
| telemechanics | 10 (line 5264) | 8 `daemon/rifts_psionics_d.c:208` | differs: fixed in guide1-20261201 |
| telepathy | 4 (line 5242) | 4 `daemon/rifts_psionics_d.c:86` | matches |
| total recall | 2 (line 5243) | 6 `daemon/rifts_psionics_d.c:268` | differs: fixed in guide1-20261201 |

## 6. Questions for the owner (yes/no; recommendation first)

1. Q1 **S.D.C. on M.D.C.** ANSWERED 2026-12-07: each S.D.C. hit converts on its own, 100 S.D.C. = 1 M.D., rounded down, the remainder discarded, nothing adds up between hits (guide 808, 822, 2374); N1 and the guide agree. Built as sdcmdc-20261207.
2. Q2 **Combat speed.** Keep 15 real seconds per round but send each attack as it happens, alternating sides about one second apart, so messages flow rapidly as you remember? Recommended: yes (the guide's 15 seconds is game time).
3. Q3 **Attacks per melee.** Work attacks out the guide's way: 2 for everyone plus the hand to hand skill's attacks by level, plus boxing and Juicer bonuses, instead of the approximate O.C.C. table (the level bonuses you approved 2026-11-29 would become the hand to hand table's)? Recommended: yes.
4. Q4 **Human S.D.C.** Reroll S.D.C. by the guide's O.C.C. class (4D6, 3D6 or 1D4x10) when the O.C.C. is assigned, for new characters only? Recommended: yes.
5. Q5 **Healing time scale.** The guide gives rates per day. Count one game day as 2 real hours (no treatment: 1 H.P. per hour, 2 S.D.C. per hour) and keep the race table only for races the guide names? Recommended: yes; otherwise C3 stays the placeholder.
6. Q6 **Forgery.** The guide says 20% +5% per level; your 2026-11-23 decision says +4. Follow the guide? Recommended: yes.
7. Q7 **Teleport.** The game has one Teleport (40 P.P.E., to a recall point). Make it the guide's Teleport: Lesser at 15 P.P.E. (Superior, 600, not added)? Recommended: yes.
8. Q8 **Bio-Regeneration.** The game has two powers; make 'bio-regeneration' the guide's super power at 20 I.S.P. and 'bio regeneration psi' the ordinary one at 6? Recommended: yes.
9. Q9 **Samson.** Treat the game's Samson (NG-EX10, 160, no flight) as the guide's NG-X9 (240, rocket jets)? Recommended: yes for the M.D.C.; flight stays off until you say.
10. Q10 **I.S.P. recovery.** None while active, 2 an hour resting, 6 an hour meditating? Recommended: yes.
11. Q11 **Psi-Sword cost.** The psionic power Psi-Sword now costs the guide's 30 I.S.P. (guide1); the Cyber-Knight's own toggle stays 10 (your 2026-11-30 decision). Keep both? Recommended: yes.
12. Q12 **Missing content.** 73 guide spells, 18 psionics and about 15 skills are not in the game. Add them in later batches with the guide's costs and values? Recommended: yes, in groups by level.

## 8. Missing entries: guide data and engine support (2026-12-02, magic1-20261202)

Rechecked by name against the game (aliases included). Not missing after all, so removed from the count: see the
invisible (game "see invisible"), animate/control dead ("animate dead"), fly as the eagle ("fly as eagle"), protection
circle: superior ("circle of protection superior"), swim as a fish ("swimasafish"), wind rush ("windrush", cost
differs). Recount from the guide's own index (lines 6520-6630): 69 spells and 18 powers missing before magic1.

Codes: **B** built in worktrees/magic1-20261202 (guide values complete, effect applied by existing engine code; not
installed). **E** the guide's values are there, but the effect needs a mechanic the engine does not have (no status
effect is read anywhere: stun, sleep, paralysis, blind, fear, mute, befuddle; no strike/parry/dodge/attack modifier
hook for spells; no separate dodge bonus; no illness, fatigue, air, climbing, weather, illusion, possession, summoning
or curse system; no half-damage resistance). **D** the guide's data is incomplete or conflicts.

| Code | Spells |
|---|---|
| B | superhuman strength (7208), negate poison/toxin (6975) |
| D | befuddle (index 3, description Six), heavy breathing (index 3, description Five), talisman (varies), wards (varies) |
| E | agony, apparition, banishment, blind, breathe without air, calm storms, climb, commune with spirits, compulsion, concealment, control/enslave entity, create mummy, cure illness, curse: phobia, dimensional portal, extinguish fire, eyes of the wolf, familiar link, fingers of wind, float in air, fool's gold, fuel flame, hallucination, id barrier, impenetrable wall of force, impervious to poison (needs a std/living.c poison hook), invisibility: superior, invulnerability (fire, energy and the 35 M.D.C. field exist; poison immunity and +10 saves do not), ley line transmission, magic pigeon, memory bank, metamorphosis: human, metamorphosis: insect, metamorphosis: mist, minor curse, mute, oracle, paralysis: lesser, reduce: self, remove curse, resist fire (half damage), sanctum, seal, sickness, sleep, speed of the snail, stone to flesh, summon and control animals, summon and control canine, summon and control entity, summon and control lesser being, summon and control rain, summon and control rodents, summon and control storm, summon shadow beast, superhuman speed (+6 dodge separate from +2 parry), swim as a fish: superior, teleport: superior (distance), trance, transferal, transformation, turn dead, water to wine |

| Code | Psionics |
|---|---|
| B | impervious to cold (5389) |
| D | hydrokinesis (varies), levitation (varies by weight), mind block auto-defense (special: 14 I.S.P. given up permanently), p.p.e. shield (only the index line was found) |
| E | alter aura, astral projection, death trance, exorcism, impervious to fire (magic fire half damage), impervious to poison, mentally possess others, mind bond, resist fatigue, resist hunger, resist thirst, see aura, speed reading |

The most entries would be unlocked by one engine addition: a spell and psionic modifier hook in daemon/rifts_combat.c
(strike, parry, dodge, attacks per melee) plus a status gate for incapacitated characters. That is a combat rule change
and waits for the owner.

## 7. Counts

Skills: {'matches': 46, 'differs': 17, 'missing': 15, 'missing live; built': 1}. Spells: {'missing': 73, 'differs': 33, 'matches': 33}. Psionics: {'missing': 18, 'differs': 14, 'matches': 16, 'not testable': 6}.
