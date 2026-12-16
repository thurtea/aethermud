# Move log

## 2026-11-18 docs reorganization

Recoverable copy of every moved or edited file, taken before the move:
`backups/docs-reorg-20261118/originals.tgz`. Pre-move checksums: `backups/docs-reorg-20261118/sha256-before.txt`.
All 12 moved files were verified byte-identical after the move. No symlinks or name collisions
existed. None of these files is in an active deployment manifest, read by the driver, or used by
`mud.sh`.

| Old path | New path | Why |
|---|---|---|
| `Approved: proceed with a dedicated shop .yaml` | `docs/history/prompts/2026-11-14-shop-phase1-instruction.txt` | Not YAML. It is a pasted owner prompt from 2026-11-14 (Phase 1 baseline report, then the shop daemon design). Its work is done (`docs/reports/phase1-baseline-report.md`, `docs/plans/shop-daemon-design.md`, shops v1 built). Renamed because the old name looked like an instruction. |
| `nightmare3_fluffos_v2/tomorrow.md` | `docs/history/handoffs/2026-11-18-handoff.md` | Session handoff prompt. It was overwritten over time; the July content that README described is gone. |
| `nightmare3_fluffos_v2/RiftsMUD Memories.txt` | `docs/reference/riftsmud/source-notes/RiftsMUD Memories.txt` | Owner recollections plus copied website text. Kept verbatim. |
| `report.md` | `docs/reports/report.md` | July 2026 feature audit. |
| `phase1-baseline-report.md` | `docs/reports/phase1-baseline-report.md` | |
| `shop-daemon-design.md` | `docs/plans/shop-daemon-design.md` | |
| `world-realignment-plan.md` | `docs/plans/world-realignment-plan.md` | |
| `zone-expansion-plan.md` | `docs/plans/zone-expansion-plan.md` | |
| `playtest-checklist.md` | `docs/playtest/playtest-checklist.md` | |
| `playtest-roster.md` | `docs/playtest/playtest-roster.md` | Read by `tools/playtest_create_chars.py` (path updated). |
| `information.md` | `docs/reference/rules/information.md` | |
| `reference-chart.md` | `docs/reference/rules/reference-chart.md` | |

### References updated

- `README.md`, `SETUP.md`, `RUNNING.md`, `staff-handbook/index.md`, `www/roadmap.html`, `CLAUDE.md`, `AGENTS.md`.
- `tools/playtest_create_chars.py:363`: roster path is now `../docs/playtest/playtest-roster.md`.
  This tool was part of the deployed web-layout set; its hash no longer matches that manifest's
  tested hash. Restoring the backup copy reverts it.
- `docs/playtest/playtest-checklist.md`: relative link to the zone plan.

### Stale references deliberately left (live lib or evidence)

- `lib/domains/Praxis/adm/master_gap_report.txt` and `lib/docs/armor-system-research.md` mention
  `RiftsMUD Memories.txt` and `playtest-roster.md` by bare name. They are in the live lib tree and
  were not edited.
- `worktrees/*` evidence and diffs keep their historical paths.
- Moved historical docs keep their original text (for example `report.md` naming `shop-daemon-design.md`).

### Missing references found

CLAUDE.md listed `RiftsMUD-AetherMUD Helpfiles.txt` and `RiftsMUD-AetherMUD RCC's OCC's List.txt`.
Neither file exists anywhere in the project (searched everything except `archive/` and `zip-files/`).
CLAUDE.md now says so.

### Rollback

`tar xzf backups/docs-reorg-20261118/originals.tgz` from the project root restores the original
files and their edited referrers. Then remove the moved copies under `docs/`.

## 2026-11-19 non-runtime files out of the live lib

Originals: `backups/docs-reorg-20261119/originals.tgz`; checksums: `backups/docs-reorg-20261119/sha256-before.txt`.
All 6 files verified byte-identical after the move. Nothing in LPC, `mudos.cfg`, `mud.sh`, `scripts/` or any
worktree deploy script referenced them (checked by grep).

| Old path | New path | Why |
|---|---|---|
| `lib/docs/armor-*.md` (5 files) | `docs/reports/armor/` | Development reports from the Nov 16-17 armor work, sitting in the live mudlib. `lib/doc/` (singular) is the in-game manual tree and is unchanged. Empty `lib/docs/` removed. |
| `lib/daemon/services.old` | `archive/lib-legacy/daemon/services.old` | Stale pre-AetherMUD copy of `daemon/services.c`. Not LPC-loadable (`.old`), unreferenced. |

Inside the armor reports, relative mentions such as `docs/armor-system-research.md` keep their original
text (historical). Rollback: `tar xzf backups/docs-reorg-20261119/originals.tgz` from the project root,
then remove the moved copies.
