# Website captures

## Wayback capture: not retrieved

- URL: https://web.archive.org/web/20090526232054/http://riftsmud.org/index.php (capture stamp 2009-05-26 23:20:54 per the URL).
- 2026-11-18: the fetch tool refused the web.archive.org host, and a shell download was not permitted
  in that session. Nothing from the capture is transcribed here, and nothing was reconstructed from memory.
- To fill this in: save the page manually (browser "Save as", or paste its text) into
  `website-captures/` with the URL and the retrieval date, then update this file.

## Owner-copied website text (provenance: owner copy, URL and date not recorded)

Located in `source-notes/RiftsMUD Memories.txt`, section "Archived website material":

| Lines | Content |
|---|---|
| 118-143 | "RiftsMUD 2.1" front page: "over 50 races, 50 Occupational Character Classes, 150 skills, and countless magic spells, psionics, and abilities"; Chi-town, New Camelot, Splynn; server and lib notes |
| 145-226 | World information: Americas (Chi-town, Lone Star, Horton, Puerto Angel, "Coming soon"), Atlantis/Splynn, Africa/Australia/Japan "under construction", Europe (New Camelot, NGR) |
| 241-282 | "AetherMUD help files" index |
| 285-383 | "RiftsMUD races and OCCs": currently available races (* = can take an OCC), OCCs, special limited OCCs |

These are claims made by the old website. They are targets, not evidence that the current lib has the features.

## Help index analysis (2026-11-18)

- 219 link entries. They are not 219 features. Duplicates and aliases include:
  `cyber-knight`/`cyberknight`, `cs technical officer`/`cs tech-officer`/`cs tech officer`/`cs tech-officer`,
  `glitter boy pilot`/`glitterboy pilot`, `multi-playing`/`multiplaying`, `wimpy`/`whimpy`,
  `privacy`/`privacy-policy`, `exa`/`examine`/`l`/`look`, `bot`/`bots`, `trigger`/`triggers`,
  `rules`/`rules.990925`/`rules.old`, `wizardship`/`wizardship.old`/`wizardship2`,
  `concept`/`concept1`/`concept2`, `introduction`/`introduction2`.
- Two entries are copy artifacts that join two topics: `pemote pskills` and `skills sskills`.
- 179 entries match a file name under the local `lib/doc/help/`. The 40 that do not:
  alignment, assistance, bot, bots, coalition grunt, cs samas pilot, cs samas rpa, cs specialist,
  cs tech-officer, cs tech officer, cyber-doc, cyber-knight, cyberknight, email, exa, examine,
  glitterboy pilot, i, icq, information, insert, introduction, introduction2, l, language,
  line walker, multiplaying, nega-psychic, nomad, pemote pskills, privacy-policy, rules.990925,
  rules.old, skills sskills, tattooed-man, testcolor, three strikes policy, weapon, whimpy, wizardship.old.
  Many are aliases or alternate spellings that the help daemon may resolve another way. A name match
  shows only that a file exists, not that its content matches the original.

## Help index, second owner paste (2026-11-19)

`website-captures/help-index-owner-paste-2026-11-19.txt`, kept verbatim with a provenance header. It is the
same index with the page's header line: "Specific help files for specialized commands, such as bionics,
are not listed here." It has 218 distinct entries. Compared with the earlier copy (lines 246-282 of the
Memories file):
- The copy artifacts are resolved: `pemote pskills` is `pemote`, and `skills sskills` is `skills`. So
  `pskills` and `sskills` are not evidence of real commands.
- The earlier copy also has `start`, which this paste does not. Its source is unclear; treat `start` as unconfirmed.

Use: historical clues for command names. Check status per feature as **documented** (historical help
named it), **implemented** (local code exists) and **behavior-tested** (verified in a fixture). Keep the three
separate. A name in this list is not counted as a feature. If historical help text and current behavior
differ, decide the intended behavior with the owner before changing either one.
