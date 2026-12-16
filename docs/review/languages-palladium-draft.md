# Race native languages: Palladium source draft (2026-11-22, NOT applied, NOT approved values)

Owner decision 2026-11-22: use the Palladium Rifts books as the source.
Live source of race languages: /daemon/language_d.c race_native_languages(). The files
daemon/cfg/languages.cfg and races.cfg are stock Nightmare III data and are not the Rifts system.

## Evidence status
The books are not in the project. Two reference pages refused automated reading
(palladium-megaverse.com forum compilation: HTTP 403; rifts.fandom.com: HTTP 402). Two scanned
rulebook copies appeared in search results and were deliberately not used. What follows comes
from web search result summaries only. Each row says what it rests on. "Unverified" means a
page has to be checked in the book before the value is used.

## Language list (search summaries, consistent across several sources)
The "nine major languages" of Rifts Earth, Rifts main book Language skill section (page 32
cited, unverified): American, Techno-Can, Spanish, Japanese, Chinese, Euro, Dragonese,
Gobblely, Faerie Speak.
- Dragonese and Elven are ONE language ("Dragonese/Elven"), the main magical tongue.
- Techno-Can is a written computer/technical language, not spoken.
- Euro: post-Rifts European blend.
- Gobblely: goblins, hob-goblins, orcs, ogres "among others".
- Faerie Speak: faerie folk and related beings.
- Demongogian appears in the Wormwood sourcebook, not among the nine.
- Race-specific tongues listed by a fan compilation with book citations (unverified): Wolfen
  (Conversion Book 1 revised p.76), Simvanese (Sourcebook 3 p.56), Brodkil (World Book 5, page
  not seen), Kittani (World Book 6 p.77).

## Draft per-race table
Percent: 98% appears in the World Book 2 summary for a native tongue; the main-book base
percentage is NOT confirmed (older edition 98% vs Rifts Ultimate Edition 88%). RiftsMUD 2.1
predates the Ultimate Edition, which favors 98%. Owner to confirm.

| Race (game id) | Draft native language(s) | Evidence |
|---|---|---|
| human, dog boy, cs psi-stalker, burster, mind melter | American | search summaries: North American default; unverified per race |
| kittani | Gobblely (Kittani dialect) | World Book 2 summary: "a strange dialect of Gobblely"; WB6 p.77 lists a Kittani language (unverified) |
| orc, goblin, ogre | Gobblely | search summary of Gobblely speakers |
| elf | Dragonese/Elven | one language per summaries; Elf entry itself unverified |
| fire, ice, thunder lizard, great horned dragon, dragon hatchling | Dragonese/Elven | name of the language only; dragon entries unverified |
| faerie, pixie, sprite races, brownie, bogie | Faerie Speak | summary: faerie folk; per race unverified |
| wolfen | Wolfen | CB1 revised p.76 (unverified) |
| simvan | Simvanese | SB3 p.56 (unverified) |
| brodkil | Brodkil | WB5 (page unknown) |
| all other races (dwarf, atlantean, giants, coyle, bearman, ratling, kankoran, rahu-man, hawrk-duhk, hawrk-ka, troll, gargoyle, gurgoyle, vampires, werebeasts, lyn-srial, equinoid, basilisk, changeling, pogtal, conservator, wild psi-stalker, mutant animals) | NO SOURCE FOUND | keep current value until a page is supplied |

## Structural defects (independent of the data; candidate to be staged)
1. Starting active language taken from unordered mapping keys: make it the race's first listed
   native language, deterministically.
2. "Elvish", "Elven" and "Dragonese" are separate entries: merge to "Dragonese/Elven", reading the
   old names as aliases so existing characters keep what they know (no save rewrite).
3. "Demonic" stands for Demongogian; naming to be decided with the data.
4. OCC languages are not granted at all (separate later work).
Existing characters' saved languages are not changed without owner approval.
