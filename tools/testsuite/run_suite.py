#!/usr/bin/env python3
"""AetherMUD test-suite runner (shared by Claude and AetherMUD Studio).

Runs an EXISTING isolated test harness (the fixture builder + test script that
already live in a candidate worktree) and turns its RESULT/SUMMARY lines into a
report. It never touches the live game: every mode runs inside `unshare -rn`
(private network namespace, only loopback), and the harness itself refuses to
start if port 1122 is reachable. If isolation is unavailable the run fails closed.

Commands (all print JSON on stdout unless noted):
  suites                      list the registered suites
  start <suite>               start a run in the background; prints {"run_id": ...}
  status <run_id>             the run's report (status "running" until it ends)
  wait <run_id> [seconds]     block until the run ends (bounded), then print the report
  cancel <run_id>             stop that run's own processes only
  list [suite] [limit]        report history, newest first
  log <run_id> <mode>         raw output of one mode (plain text)
  summary <run_id>            the human-readable summary (plain text)
  runlist                     tests the owner is asked to run (runlist.json) with each one's latest run
  handoff <run_id>            paste-ready review report with a drafted prompt (plain text)
  start-exclusive <suite>     like start, but refuses while ANY run is active (Studio queue)
  active                      runs that are active now, with their live state
  tail <run_id> [lines]       last output lines of the run's current mode (plain text)
  artifacts <run_id>          allowlisted, size-capped artifacts of one FINISHED run as JSON (read-only;
                              used by Studio's Export Review Bundle). Never saves, accounts or the library.
  requests                    the CURRENT and superseded test requests (runlist.json, version 2) with each
                              one's state: passed (a qualifying pass exists), running, ready, blocked,
                              failed, needs_review. Read-only.
  deliver <run_id>            save the review report of one FINISHED run under test-reports/runs/<run_id>/
                              (once; a second call answers "already saved"). Never reruns anything.
  deliver-queue               save a combined queue report (queue JSON on stdin) under
                              test-reports/queues/<queue id>/rev-NN/ and update latest.json / LATEST.txt.
  latest-report               the latest saved combined report (path and text) as JSON.

Report delivery (test-reports/, kept out of Git) writes only below the fixed root ROOT/test-reports,
refuses symlinks there, writes into a private temporary folder and renames it into place, and copies
only the allowlisted artifacts (never saves, accounts, mail, credentials or SSH material).

A request is satisfied only by a run of the same suite whose verdict is passed AND whose code identity
(harness sha256, candidate hashes and the suite's identity_sources) equals the current one. Runs started
before identities were recorded qualify only when their recorded harness and candidate hashes match and
no identity source changed after the run started (file modification time); this is stated in the answer.

Every report printed by status/list/active also carries derived fields (never saved):
  verdict   passed | failed | setup_failure | timeout | cancelled | incomplete | running,
            judged on the gate modes only; modes named "unpatched" or "baseline" are comparisons
            and never decide it. baseline: each comparison mode against baseline_expect.
  live      current mode, phase read from the harness output (starting, setup, chargen, loading,
            assertions, cleanup), last output time, seconds quiet, last event, worker_alive.

Every run gets a fresh directory <candidate>/run/suite-<UTC time>-<random>/ holding
report.json, summary.txt, <mode>.out and the fixture directories. Earlier runs are
never modified. Exit status of the CLI: 0 ok, 2 usage/unknown run, 3 run failed.
"""
import hashlib, json, os, re, secrets, signal, subprocess, sys, tempfile, threading, time
from datetime import datetime, timezone
from pathlib import Path


def _am_root():
    """Find the Studio project root."""
    r = Path(os.environ.get("AM_ROOT") or Path(__file__).resolve().parents[2]).resolve()
    if not (r / "tools/testsuite/run_suite.py").is_file():
        print(f"REFUSED: {r} is not a Studio project root", file=sys.stderr)
        sys.exit(2)
    return r


ROOT = _am_root()
RUNNER_VERSION = "2"
# Shared fixture module imported by the gameplay harnesses (build_fixture, start, stop).
TP = "worktrees/tellprefix-20261117/evidence/tellprefix_test.py"
# Live files the postinstall fixture copies (installed and passed candidates' file lists), so a change to any of
# them makes earlier postinstall passes stale.
POSTINSTALL_LIVE = sorted({"nightmare3_fluffos_v2/lib/" + l.strip()
    for w in ("comms-20261122", "lives-20261122", "death-20261122", "pets-20261122", "fixes-20261123",
              "npclook-20261124", "drivercompat-b1-20261124", "racehide-20261124", "chargenui-20261125",
              "rpgrant-20261125", "drivercompat-b2-20261125")
    for p in [ROOT / "worktrees" / w / "docs/files.txt"] if p.is_file()
    for l in p.read_text().splitlines() if l.strip()})

def family_live(w):
    """Live lib paths of one candidate's files: its post-install family goes stale when one of them changes."""
    p = ROOT / "worktrees" / w / "docs/files.txt"
    return sorted("nightmare3_fluffos_v2/lib/" + l.strip() for l in (p.read_text().splitlines() if p.is_file() else []) if l.strip())

# Suite registry. expected = number of RESULT lines that mode must produce; a mode
# with fewer (or none) is never reported as a success.
SUITES = {
    "testarea": {
        "title": "Thurtea playtest area (prep, combat and follow rooms)",
        "candidate": "worktrees/testarea-20261120",
        "script": "evidence/testarea_test.py",
        "modes": [["baseline", 2], ["fixed", 56]],
        "mode_timeout": 1800,
    },
    # Race/RCC name display: two mortal viewers + one staff viewer, before and after introduce,
    # over say/emote/leave+arrive/combat. Tests the live lib copy as-is (no overlay).
    "identity": {
        "title": "Introduce system: race/RCC name display (live lib copy)",
        "candidate": "worktrees/identity-20261121",
        "script": "evidence/identity_test.py",
        "modes": [["live", None]],
        "mode_timeout": 900,
    },
    # Carrying-list capitalization (std/living.c:434, owner report "a vibro-knife" on Mara).
    "carrycap": {
        "title": "Carrying list starts each item with a capital (std/living.c)",
        "candidate": "worktrees/carrycap-20261121",
        "script": "evidence/carrycap_test.py",
        "modes": [["baseline", None], ["fixed", None]],
        "mode_timeout": 900,
    },
    # Accounts + numbered character menu, first slice (secure/std/login.c + secure/daemon/account_d.c).
    "accounts": {
        "title": "Accounts: login, character menu, new character, cancel, 5-character limit",
        "candidate": "worktrees/accounts-20261121",
        "script": "evidence/accounts_test.py",
        "modes": [["fixed", 32]],
        "mode_timeout": 1500,
    },
    # Account -> new character -> Americas -> rolls -> human -> alignment -> Chi-Town (same batch).
    "chargen": {
        "title": "Chargen: account, Americas, six rolls, human, alignment, Chi-Town, kit once",
        "candidate": "worktrees/accounts-20261121",
        "script": "evidence/chargen_test.py",
        "modes": [["fixed", None]],
        "mode_timeout": 1200,
    },
    # Post-creation OCC assignment: RP-Wiz tool option 8 + admin setocc through one guarded
    # daemon path (daemon/occ.c, daemon/rifts_start_d.c, rp_skill_tool.c, cmds/adm/_setocc.c).
    "occ": {
        "title": "OCC assignment by RP-Wizard/admin: eligibility, one-time grant, no duplicate kit",
        "candidate": "worktrees/occ-assign-20261121",
        "script": "evidence/occ_test.py",
        "modes": [["fixed", 34]],
        "mode_timeout": 1800,
    },
    # Race first, then racial dice (owner decision 2026-11-21): setter.c only; controlled fixture dice.
    "racefirst": {
        "title": "Chargen: region, race, racial-dice rolls (1+5, keep last), regions, part-way compatibility",
        "candidate": "worktrees/chargen-race-first-20261121",
        "script": "evidence/racefirst_test.py",
        "modes": [["fixed", 30]],
        "mode_timeout": 1800,
    },
    # Coordinated release (OCC + race-first + held starting kit + H2H persistence), whole file set.
    "release": {
        "title": "Release 2026-11-21: OCC, race-first chargen, held kit/collect, H2H persistence",
        "candidate": "worktrees/release-20261121",
        "script": "evidence/release_test.py",
        "modes": [["occ", 39], ["racefirst", 34], ["h2h", 13]],
        "mode_timeout": 1800,
    },
    # Same release, re-run of the two modes whose harnesses were corrected (keeps full-suite runs intact).
    "release-rerun": {
        "title": "Release 2026-11-21: racefirst + h2h modes only (harness corrections)",
        "candidate": "worktrees/release-20261121",
        "script": "evidence/release_test.py",
        "modes": [["racefirst", 34], ["h2h", 13]],
        "mode_timeout": 1800,
    },
    # Same release, occ mode only: O30 harness now counts kit items held for 'collect' (low random PS).
    "release-occ": {
        "title": "Release 2026-11-21: occ mode only (O30-O36 deterministic kit checks)",
        "candidate": "worktrees/release-20261121",
        "script": "evidence/release_test.py",
        "modes": [["occ", 39]],
        "mode_timeout": 1800,
    },
    # Reproduction: inventory over carrying capacity at login (std/user/autosave.c).
    "invrestore": {
        "title": "Inventory over capacity at login: current code (unpatched) vs release candidate",
        "candidate": "worktrees/inventory-restore-20261121",
        "script": "evidence/invrestore_test.py",
        # "unpatched" = isolated copy of the current live lib (was named "live" until 2026-11-21).
        "modes": [["unpatched", 8], ["release", 20]],
        "mode_timeout": 900,
    },
    # Nested containers beyond the save depth (nesting-20261122 on top of release-20261121).
    "nesting": {
        "title": "Nested containers: 6 levels in place, deeper held for collect (release vs candidate)",
        "candidate": "worktrees/nesting-20261122",
        "script": "evidence/nesting_test.py",
        "modes": [["release", 12], ["candidate", 12]],
        "mode_timeout": 1500,
    },
    # E-clip loop (eclip-20261121 on top of release-20261121). Reservoir model, owner decision (b).
    "eclip": {
        "title": "E-clips: charge moved never lost, compatibility, persistence (release vs candidate)",
        "candidate": "worktrees/eclip-20261121",
        "script": "evidence/eclip_test.py",
        "modes": [["unpatched", 16], ["candidate", 16]],
        "mode_timeout": 1500,
    },
    # Blood pools on NPC death and feeding (blood-20261121). Survival integration is NOT covered (pending).
    "blood": {
        "title": "Blood pools: death paths, bloodless NPCs, shared finite feeding (current code vs candidate)",
        "candidate": "worktrees/blood-20261121",
        "script": "evidence/blood_test.py",
        "modes": [["unpatched", 20], ["candidate", 20]],
        "mode_timeout": 1500,
    },
    # Account menu: one numbered list, dispatch from the same list (acctmenu-20261122). Candidate only;
    # the unpatched letter menu is the reported defect.
    "acctmenu": {
        "title": "Account menu: numbered actions only, validated dispatch, rechecks (candidate)",
        "candidate": "worktrees/acctmenu-20261122",
        "script": "evidence/acctmenu_test.py",
        "modes": [["candidate", 28]],
        "mode_timeout": 1500,
    },
    # E-clip shops: buy, reload, recharge through ordinary commands (eclipshop-20261122 on release + eclip).
    "eclipshop": {
        "title": "E-clip shops: purchase, use, recharge, payment failure (release+eclip vs candidate)",
        "candidate": "worktrees/eclipshop-20261122",
        "script": "evidence/eclipshop_test.py",
        "modes": [["unpatched", 19], ["candidate", 19]],
        "mode_timeout": 1500,
    },
    # Coordinated install set 2026-11-22 (release + acctmenu + carrycap + eclip-batch v2 + prompt), focused
    # checks only: Rifts prompt, standard clip alias, Mara carrying list, the set loading together.
    "coordinated": {
        "title": "Coordinated set: Rifts prompt, standard clip alias, carrying list, combined load",
        "candidate": "worktrees/coordinated-20261122",
        "script": "evidence/combo_test.py",
        "modes": [["combined", 24]],
        "mode_timeout": 1800,
    },
    # Staff tells, staff-only reply, telepathy between introduced characters, identity per viewer.
    "comms": {
        "title": "Communication and identity: staff tell/reply, telepathy, per-viewer names (live vs candidate)",
        "candidate": "worktrees/comms-20261122",
        "script": "evidence/comms_test.py",
        "modes": [["unpatched", 19], ["candidate", 19]],
        "mode_timeout": 1500,
    },
    # Lives award schedule on level-up (cmds/mortal/_advance.c): 2-5, then 8, 11, 14; no repeat award.
    "lives": {
        "title": "Lives on level-up: confirmed schedule, no repeat award, existing counts kept",
        "candidate": "worktrees/lives-20261122",
        "script": "evidence/lives_test.py",
        "modes": [["unpatched", 10], ["candidate", 10]],
        "baseline_expect": {"unpatched": 1},
        "estimate_s": 600,
        "mode_timeout": 1500,
        "identity_sources": [TP],
    },
    # Rifts death slice 1: corpse with all gear, one life once, recovery scene, scar, return, no permadeath.
    "death": {
        "title": "Death and recovery: corpse, one life once, recovery scene, scar, no permanent death",
        "candidate": "worktrees/death-20261122",
        "script": "evidence/death_test.py",
        "modes": [["unpatched", 17], ["candidate", 17]],
        # 3 -> 2 on 2026-11-22: D01 cannot pass on the live code, whose save file never holds the life
        # count (properties are not saved); seen in run suite-20261122-185851-516a9d, D01 (4, None).
        "baseline_expect": {"unpatched": 2},
        "estimate_s": 1800,
        "mode_timeout": 2400,
        # candidate mode also overlays comms and lives (staged order), so their files are part of the code tested
        "identity_sources": [TP, "wt:comms-20261122", "wt:lives-20261122", "wt:death-20261122"],
    },
    # Owned hawks persist through the owner's bound jess (pets-20261122); separate from lives/death.
    "pets": {
        "title": "Pet persistence: one owned hawk across logout, relogin and restart; never duplicated or revived",
        "candidate": "worktrees/pets-20261122",
        "script": "evidence/pets_test.py",
        "modes": [["unpatched", 29], ["candidate", 29]],
        "estimate_s": 1800,
        "mode_timeout": 2400,
        "identity_sources": [TP],
    },
    # fixes-20261123: help aliases (8 S2009 OCC spellings + nomad), skill table (radio basic, pick locks,
    # forgery), meditation for racial psionics without an OCC. "baseline" overlays the three files as
    # they were before the 2026-11-23 edits (comparison only; no fixed expectation).
    "fixes": {
        "title": "Help aliases, skill values and racial-psionic meditation (help.c, rifts_skills.c, _meditate.c)",
        "candidate": "worktrees/fixes-20261123",
        "script": "evidence/fixes_test.py",
        "modes": [["baseline", 19], ["candidate", 19]],
        "estimate_s": 1500,
        "mode_timeout": 1800,
        "identity_sources": [TP],
    },
    # Focused D09 check (death harness 2026-11-23, mode candidate-d09): only dhb, D09, D10, D11 and D17,
    # with the same comms + lives + death overlays as the full "death" suite.
    "death-d09": {
        "title": "Death: logout mid-recovery resumes the scene (D09) and directly affected checks",
        "candidate": "worktrees/death-20261122",
        "script": "evidence/death_test.py",
        "modes": [["candidate-d09", 4]],
        "estimate_s": 300,
        "mode_timeout": 900,
        "identity_sources": [TP, "wt:comms-20261122", "wt:lives-20261122", "wt:death-20261122"],
    },
    # Combined comms + lives + death + pets: each candidate's own unchanged harness with all four overlays.
    # combined.py has no game files of its own, so the identity covers the four overlaid worktrees and the
    # three base harnesses it executes.
    "integ-pets": {
        "title": "Integration: all pets checks with comms, lives and death staged",
        "candidate": "worktrees/integration-20261123",
        "script": "evidence/combined.py",
        "modes": [["pets", 29]],
        "estimate_s": 1000,
        "mode_timeout": 2400,
        "identity_sources": [TP, "worktrees/pets-20261122/evidence/pets_test.py", "wt:comms-20261122",
                             "wt:lives-20261122", "wt:death-20261122", "wt:pets-20261122"],
    },
    "integ-death": {
        "title": "Integration: all death checks with comms, lives and pets staged",
        "candidate": "worktrees/integration-20261123",
        "script": "evidence/combined.py",
        "modes": [["death", 17]],
        "estimate_s": 1000,
        "mode_timeout": 2400,
        "identity_sources": [TP, "worktrees/death-20261122/evidence/death_test.py", "wt:comms-20261122",
                             "wt:lives-20261122", "wt:death-20261122", "wt:pets-20261122"],
    },
    "integ-lives": {
        "title": "Integration: lives schedule with comms, death and pets staged",
        "candidate": "worktrees/integration-20261123",
        "script": "evidence/combined_lives.py",
        "modes": [["lives", 10]],
        "estimate_s": 600,
        "mode_timeout": 1500,
        "identity_sources": [TP, "worktrees/lives-20261122/evidence/lives_test.py", "wt:comms-20261122",
                             "wt:lives-20261122", "wt:death-20261122", "wt:pets-20261122"],
    },
    # The 19 unchanged comms checks on the same final overlay (death's std/user.c replaces comms' own).
    "integ-comms": {
        "title": "Integration: all comms checks with lives, death and pets staged",
        "candidate": "worktrees/integration-20261123",
        "script": "evidence/combined_comms.py",
        "modes": [["comms", 19]],
        "estimate_s": 480,
        "mode_timeout": 1500,
        "identity_sources": [TP, "worktrees/comms-20261122/evidence/comms_test.py", "wt:comms-20261122",
                             "wt:lives-20261122", "wt:death-20261122", "wt:pets-20261122"],
    },
    # NPC look introduction (2026-11-24): "You look over the male 0." for NPCs without set_race(). One file,
    # std/living.c; unpatched = the live file (expected to fail N01, N02 and N04 only).
    "npclook": {
        "title": "Look at NPCs without a race, players and the hidden vampire (std/living.c)",
        "candidate": "worktrees/npclook-20261124",
        "script": "evidence/npclook_test.py",
        "modes": [["unpatched", 9], ["candidate", 9]],
        "baseline_expect": {"unpatched": 6},
        "estimate_s": 720,
        "mode_timeout": 1200,
        "identity_sources": [TP],
    },
    # Chargen-only race hiding (2026-11-24, owner decision): six races hidden from NEW character selection.
    # One file, domains/Praxis/setter.c; unpatched = the live file (expected to pass only R05-R08).
    "racehide": {
        "title": "Chargen: six races hidden from new characters; existing characters unchanged (setter.c)",
        "candidate": "worktrees/racehide-20261124",
        "script": "evidence/racehide_test.py",
        "modes": [["unpatched", 8], ["candidate", 8]],
        "baseline_expect": {"unpatched": 4},
        "estimate_s": 900,
        "mode_timeout": 1500,
        "identity_sources": [TP],
    },
    # Existing chargenui suite, updated for the staged chargen cleanup. Keep its candidate
    # directory so existing run reports remain discoverable; the staged files are identity sources.
    "chargenui": {
        "title": "Chargen cleanup: news greeting, bare numbered choices, direct selection, back and existing commands",
        "candidate": "worktrees/chargenui-20261125",
        "script": "../chargencleanup-20261202/evidence/creation_test.py",
        "script_path": "worktrees/chargencleanup-20261202/evidence/creation_test.py",
        "modes": [["unpatched", 12], ["candidate", 12]],
        "estimate_s": 900,
        "mode_timeout": 1200,
        # 2026-12-07: chargencleanup is rebased on nogm-20261207 (both modes overlay nogm first).
        "identity_sources": [TP, "tools/playtest_create_chars.py",
                             "wt:nogm-20261207", "wt:chargencleanup-20261202"],
    },
    # Stage 0 of the modern-driver upgrade: the transformed lib (static -> protected/nosave, status -> int,
    # ref renamed, batch-1 files overlaid, global.h nosave bridge) must load on BOTH FluffOS 2.9 and the
    # modern build in archive/fluffos-modern; tree A (unmodified lib on 2.9) defines the active set.
    "dualcompile": {
        "title": "Stage 0: the compatibility-transformed lib loads on FluffOS 2.9 and on modern FluffOS",
        "candidate": "worktrees/drivercompat-b1-20261124",
        "script": "evidence/dualcompile_test.py",
        "modes": [["dual", 8]],
        "estimate_s": 1500,
        "mode_timeout": 3600,
        "identity_sources": ["worktrees/drivercompat-b1-20261124/evidence/compat_transform.py",
                             "nightmare3_fluffos_v2/bin/driver", "archive/fluffos-modern/build/src/driver"],
    },
    # Modern driver lane (owner mandate 2026-11-25): the live lib (plus moddriver lib/ compatibility overlay) on
    # modern FluffOS v2025.1205.0 built with 2.9-parity options (evidence/build.sh, docs/driver-options.patch)
    # and the 2.9-pinned runtime config; no mechanical transform. Tree A (live lib on 2.9) is the reference.
    "modload": {
        "title": "Modern driver: the live lib loads on 2.9-parity modern FluffOS and accepts a login",
        "candidate": "worktrees/moddriver-20261125",
        "script": "evidence/modload_test.py",
        "modes": [["load", 6]],
        "estimate_s": 1500,
        "mode_timeout": 3600,
        "identity_sources": ["worktrees/moddriver-20261125/build/src/driver",
                             "worktrees/moddriver-20261125/cfg/aethermud-modern.cfg.in",
                             "worktrees/moddriver-20261125/docs/driver-options.patch",
                             "nightmare3_fluffos_v2/bin/driver", "nightmare3_fluffos_v2/bin/mudos.cfg"],
    },
    # Driver-compat batch 1 (11 files) on the current 2.9 driver: behavior unchanged except the three
    # /std/object case-typo items, which now load.
    "compat1": {
        "title": "Driver-compat batch 1 on FluffOS 2.9: status/ref/inherit-order/case-typo fixes keep behavior",
        "candidate": "worktrees/drivercompat-b1-20261124",
        "script": "evidence/compat1_test.py",
        "modes": [["unpatched", 8], ["candidate", 8]],
        "baseline_expect": {"unpatched": 6},   # C08 passes on live files since its gallows-in-room fix
        "estimate_s": 420,
        "mode_timeout": 900,
        "identity_sources": [TP],
    },
    # RP skill tool: "language X" typed into Grant a skill becomes a language; unknown skill/language
    # names are refused; the skills screen shows real language percentages.
    "rpgrant": {
        "title": "RP skill tool language/skill grants and the skills language display",
        "candidate": "worktrees/rpgrant-20261125",
        "script": "evidence/rpgrant_test.py",
        "modes": [["unpatched", 6], ["candidate", 6]],
        "baseline_expect": {"unpatched": 2},
        "estimate_s": 420,
        "mode_timeout": 900,
        "identity_sources": [TP],
    },
    # Wizard's Castle foundation (castle-20261126): staff-only ward, secret exits by search, triggers, locked exits.
    "castle": {
        "title": "Wizard's Castle foundation: staff-only ward, secret ways by search and trigger, locked way, reset and unload",
        "candidate": "worktrees/castle-20261126",
        "script": "evidence/castle_test.py",
        "modes": [["unpatched", 10], ["candidate", 10]],
        "baseline_expect": {"unpatched": 1},     # K03 passes without the file: a room that cannot load also refuses the move
        "estimate_s": 900,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/castle-20261126/evidence/castle_rooms.py"],
    },
    # Staff test characters (testchar-20261126) with the castle workshop; overlays castle-20261126 too (combined check).
    "testchar": {
        "title": "Staff test characters: designation handshake, presets through the staff commands, castle workshop",
        "candidate": "worktrees/testchar-20261126",
        "script": "evidence/testchar_test.py",
        "modes": [["unpatched", 10], ["candidate", 10]],
        "baseline_expect": {"unpatched": 1},
        "estimate_s": 1200,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/castle-20261126/lib/domains/castle/std/castle_room.c"],
    },
    # Studio staff login (studiostaff-20261126): one-time code, rank from the game, validator.
    "studiostaff": {
        "title": "Studio staff login: one-time code, rank from the game, per-rank requests, domain scope",
        "candidate": "worktrees/studiostaff-20261126",
        "script": "evidence/studiostaff_test.py",
        "modes": [["unpatched", 8], ["candidate", 8]],
        # unpatched was 0 before the install; studiostaff is live since 2026-11-28 18:37, so the unpatched fixture
        # already has it (run suite-20261129-010409-d86b34: unpatched 8/8, candidate 8/8).
        "baseline_expect": {"unpatched": 8},
        "estimate_s": 900,
        "mode_timeout": 1200,
        "identity_sources": [TP, "tools/studio/staff_endpoint.py", "tools/studio/staff.sh", "tools/studio/review.sh"],
    },
    # Storage lockers (lockers-20261126): Splynn locker room, locker_d with the shop_d item rules.
    "lockers": {
        "title": "Storage lockers in Splynn: store and retrieve with the shop daemon's item rules, per character, across a restart",
        "candidate": "worktrees/lockers-20261126",
        "script": "evidence/lockers_test.py",
        "modes": [["unpatched", 10], ["candidate", 10]],
        "baseline_expect": {"unpatched": 0},
        "estimate_s": 1000,
        "mode_timeout": 1200,
        "identity_sources": [TP],
    },
    # Vital stats prompt and sheet (vitals-20261127): one source (daemon/vitals_d.c) for the prompt and score HEALTH,
    # PPE and ISP always shown, status prompt as the default for characters with no PROMPT setting, eq box widths.
    "vitals": {
        "title": "Vital stats: status prompt with PPE and ISP, score HEALTH from the same source, saved prompts kept, eq box border",
        "candidate": "worktrees/vitals-20261127",
        "script": "evidence/vitals_test.py",
        "modes": [["unpatched", 10], ["candidate", 10]],
        "baseline_expect": {"unpatched": 3},   # V05, V06 (saved prompts kept) and V10 (no stat change, no errors) pass on live files
        "estimate_s": 600,
        "mode_timeout": 1200,
        "identity_sources": [TP],
    },
    "casting": {
        "title": "Spell and psionic words: one-word and spaced forms with no prefix, at whom, What?, spell before psionic, lists, bad target, combat default, one action per spell or power in combat, command words, all 114 spells and 50 powers, magicnet on the same rules",
        "candidate": "worktrees/casting-20261127",
        "script": "evidence/casting_test.py",
        "modes": [["unpatched", 18], ["candidate", 18]],
        "baseline_expect": {"unpatched": 6},   # C01, C02 (armorofithan command), C04 (telepathy command), C07 (What?), C09 (cast/psi prefixes), C11 pass on live files; C12-C17 (bad target, combat default and actions, command words, full coverage, no actions left, magicnet rules) need the candidate
        "estimate_s": 1080,
        "mode_timeout": 1200,
        "identity_sources": [TP],
    },
    # emotes-20261127 (owner t17u, t19u): one emote command, ':' and ';' shortcuts, soul verb data on hold.
    # Candidate overlays vitals-20261127 then casting-20261127 (it needs both) then its own files, and applies
    # docs/moves.txt. No unpatched expectation is set; the unpatched count is reported, not judged.
    "emotes": {
        "title": "One emote command: emote text with the name, ':' and ';', soul verbs answer What?, fear casts the spell, sheriff script, say look pemote, emote and pemote free, error logs, reboot keeps verbs gone and soul.o untouched",
        "candidate": "worktrees/emotes-20261127",
        "script": "evidence/emotes_test.py",
        "modes": [["unpatched", 10], ["candidate", 10]],
        "estimate_s": 720,
        "mode_timeout": 900,
        "identity_sources": [TP, "wt:vitals-20261127", "wt:casting-20261127", "worktrees/emotes-20261127/docs/moves.txt"],
    },
    # spacing-20261127 (owner t15u): description text gets one space after sentence ends and no trailing space;
    # indented, boxed and column lines are left as written. Fixture-only room, token and NPC are written by the script.
    "spacing": {
        "title": "Description spacing: room prose, last line, indented block and box unchanged, room item, item, NPC, Lone Star lab and tanks, lab source unchanged, speech untouched, error logs, quoted trailing space and code line kept, combat and system untouched",
        "candidate": "worktrees/spacing-20261127",
        "script": "evidence/spacing_test.py",
        "modes": [["unpatched", 16], ["candidate", 16]],
        "baseline_expect": {"unpatched": 9},  # S03, S04, S10-S16 pass on live files; S01, S02, S05-S09 need the candidate
        "estimate_s": 300,
        "mode_timeout": 900,
        "identity_sources": [TP],
    },
    # prowl-20261127 (owner request 2026-11-27): prowl toggle; while on, a successful Prowl roll hides the leave message.
    # The candidate overlays spacing-20261127 first (same std/user.c). The roll is random; P07 and P09 use stated bounds.
    "prowl": {
        "title": "Prowl toggle: no skill, on, off, on/off words, bad word, help page, hidden leaving at 98, arrivals kept, seen at 1, control off, error logs",
        "candidate": "worktrees/prowl-20261127",
        "script": "evidence/prowl_test.py",
        "modes": [["unpatched", 11], ["candidate", 11]],
        "baseline_expect": {"unpatched": 4},  # P08, P09 (no command, so every leave is seen), P10, P11 pass on live files
        "estimate_s": 360,
        "mode_timeout": 900,
        "identity_sources": [TP, "wt:spacing-20261127"],
    },
    # lakeway-20261127 (owner request 2026-11-27): armoury northeast exit, lane north, four rooms east to a lake.
    # Swim rule copied from forest_lake.c:45-106 (logic identical, messages new). L08 is a probabilistic smoke test.
    "lakeway": {
        "title": "Camelot lake path: rooms load, walk there and back, dead end, swim refused, fish crosses, 40 crosses both ways, 1 mostly fails, other words ignored, shore text, armoury exits, land way round the north bank, error logs",
        "candidate": "worktrees/lakeway-20261127",
        "script": "evidence/lakeway_test.py",
        "modes": [["unpatched", 14], ["candidate", 14]],
        "baseline_expect": {"unpatched": 1},  # predicted from the harness: only L12 (no new error-log lines) can pass without the rooms
        "estimate_s": 780,
        "mode_timeout": 900,
        "identity_sources": [TP],
    },
    # helpface-20261128 (owner decision 2026-11-28): doc/help/user/face example matches the room list.
    "helpface": {
        "title": "Face help example: help face shows '<name> faces north.', no 'You faces', face north control",
        "candidate": "worktrees/helpface-20261128",
        "script": "evidence/helpface_test.py",
        "modes": [["unpatched", 3], ["candidate", 3]],
        "baseline_expect": {"unpatched": 1},  # H03 (the command itself) passes on live files
        "estimate_s": 240,
        "mode_timeout": 600,
        "identity_sources": [TP],
    },
    # grant-20261128 (owner decision 2026-11-28): secure/cmds/creator/_grant.c compiles and grants domain access.
    "grant": {
        "title": "Access grant as 'access', admin only: grant works, access list holds it, syntax line, other ranks refused, title grant unchanged, error logs",
        "candidate": "worktrees/grant-20261128",
        "script": "evidence/grant_test.py",
        "modes": [["unpatched", 6], ["candidate", 6]],
        "baseline_expect": {"unpatched": 3},  # G04 (others get What?), G05 (title grant) and G06 (no errors) pass on live files
        "estimate_s": 300,
        "mode_timeout": 600,
        "identity_sources": [TP],
    },
    # postcheck-20261128 (owner 2026-11-28): live-code checks before the owner's post-install play test; no overlay.
    "staffranks": {
        "title": "Staff ranks: makewiz, setrole to domain, coding, rp and admin, tools per rank, non-admins refused, error logs",
        "candidate": "worktrees/postcheck-20261128",
        "script": "evidence/staffranks_test.py",
        "modes": [["live", 8]],
        "estimate_s": 300,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/postcheck-20261128/evidence/fx.py"],
    },
    "ckpsi": {
        "title": "Cyber-Knight psi-sword: OCC only, ISP cost, score line, toggle off, low ISP, fades after 5 minutes, fades after the command object unloads, error logs",
        "candidate": "worktrees/postcheck-20261128",
        "script": "evidence/ckpsi_test.py",
        "modes": [["live", 8]],
        "estimate_s": 480,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/postcheck-20261128/evidence/fx.py"],
    },
    "racepaths": {
        "title": "Race paths: dragon MDC pool, vampire blood, human refused, Sunaj oath, Shadow Meld list and cost, Atlantean starting tattoos, slave design check, Sunaj slots, error logs",
        "candidate": "worktrees/postcheck-20261128",
        "script": "evidence/racepaths_test.py",
        "modes": [["live", 12]],
        "estimate_s": 480,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/postcheck-20261128/evidence/fx.py"],
    },
    # psitimer-20261129 (owner approved 2026-11-28): psi-sword fade timer on the player (psi_sword_until, std/user.c
    # heart_beat) instead of a call_out on the command object. Candidate overlays casting, spacing, prowl, then this
    # batch (install chain order; _psisword.c is staged on casting-20261127's version, std/user.c on prowl's).
    "psitimer": {
        "title": "Psi-sword fade timer: OCC only, ISP cost, score line, toggle off, low ISP, fades after 5 minutes, fades after the command object unloads, manual off clears the timer, error logs",
        "candidate": "worktrees/psitimer-20261129",
        "script": "evidence/psitimer_test.py",
        "modes": [["unpatched", 9], ["candidate", 9]],
        "baseline_expect": {"unpatched": 8},  # only K06 fails on live files (ckpsi run suite-20261128-232959-092939)
        "estimate_s": 1500,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/psitimer-20261129/evidence/fx.py", "wt:casting-20261127", "wt:spacing-20261127",
                             "wt:prowl-20261127"],
    },
    # racecheck-20261129 (owner request 2026-11-29): per-race playable breadth check on the live code, no overlay.
    # Four modes (q1, q2: 16 races; q3, q4: 15; daemon/rifts.c list order) + R00 race list + R99 error logs per mode.
    # Two halves of 31 timed out at 1500 s (runs suite-20261129-033609-50d5b9, -142030-f49d3f), 2026-11-29.
    # Suite racecheck (two halves) is replaced by racecheck1 and racecheck2; its runs stay in the history.
    "racecheck1": {
        "title": "Per-race playable check, races 1-32: created, score, skills, starting ID card, pools, race data, chargen finished, error logs; unopened races refused as coded",
        "candidate": "worktrees/racecheck-20261129",
        "script": "evidence/racecheck_test.py",
        "modes": [["q1", 18], ["q2", 18]],
        "estimate_s": 1750,
        "mode_timeout": 1500,
        "identity_sources": [TP, "worktrees/racecheck-20261129/evidence/fx.py"],
    },
    "racecheck2": {
        "title": "Per-race playable check, races 33-62: created, score, skills, starting ID card, pools, race data, chargen finished, error logs; unopened races refused as coded",
        "candidate": "worktrees/racecheck-20261129",
        "script": "evidence/racecheck_test.py",
        "modes": [["q3", 17], ["q4", 17]],
        "estimate_s": 1650,
        "mode_timeout": 1500,
        "identity_sources": [TP, "worktrees/racecheck-20261129/evidence/fx.py"],
    },
    # occcheck-20261129 (owner request 2026-11-29): per-OCC playable breadth check on the live code, no overlay.
    # The 66 OCC names of daemon/occ.c in eight parts of 8 or 9 (four parts of 16-17 timed out at 1200 s, runs
    # suite-20261129-144535-17251c and -150542-02e4b7); one result per OCC plus R00 OCC list and R99 error logs per mode.
    "occcheck1": {
        "title": "Per-OCC playable check, OCCs 1-17: setocc after raising only the required attributes, score, skills, pools, help page, error logs",
        "candidate": "worktrees/occcheck-20261129",
        "script": "evidence/occcheck_test.py",
        "modes": [["part1", 11], ["part2", 10]],
        "estimate_s": 1900,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/occcheck-20261129/evidence/fx.py"],
    },
    "occcheck2": {
        "title": "Per-OCC playable check, OCCs 18-34: setocc after raising only the required attributes, score, skills, pools, help page, error logs",
        "candidate": "worktrees/occcheck-20261129",
        "script": "evidence/occcheck_test.py",
        "modes": [["part3", 11], ["part4", 10]],
        "estimate_s": 1900,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/occcheck-20261129/evidence/fx.py"],
    },
    "occcheck3": {
        "title": "Per-OCC playable check, OCCs 35-50: setocc after raising only the required attributes, score, skills, pools, help page, error logs",
        "candidate": "worktrees/occcheck-20261129",
        "script": "evidence/occcheck_test.py",
        "modes": [["part5", 10], ["part6", 10]],
        "estimate_s": 1800,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/occcheck-20261129/evidence/fx.py"],
    },
    "occcheck4": {
        "title": "Per-OCC playable check, OCCs 51-66: setocc after raising only the required attributes, score, skills, pools, help page, error logs; Kittani Warrior and Sunaj Assassin refusals",
        "candidate": "worktrees/occcheck-20261129",
        "script": "evidence/occcheck_test.py",
        "modes": [["part7", 10], ["part8", 10]],
        "estimate_s": 1800,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/occcheck-20261129/evidence/fx.py"],
    },
    # spellcheck-20261129 (owner request 2026-11-29): 16 sampled spells, one per mechanic group: casts, costs exactly its
    # PPE, has its handler's effect. Candidate overlays casting-20261127 (installs before the playtest); unpatched is the
    # live comparison, reported, not judged (no baseline_expect).
    "spellcheck": {
        "title": "Spell sample: energy bolt, heal wounds, mend wounds, levitation, chameleon, armor of ithan, impervious to fire, tongues, see aura, call familiar, blinding flash, light target, globe of daylight, cloud of smoke, sense evil, dimensional pocket: cast, PPE cost, effect, error logs",
        "candidate": "worktrees/spellcheck-20261129",
        "script": "evidence/spellcheck_test.py",
        "modes": [["unpatched", 18], ["candidate", 18]],
        "estimate_s": 1200,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/spellcheck-20261129/evidence/fx.py", "wt:casting-20261127"],
    },
    # psicheck-20261129 (owner request 2026-11-29): 15 of the 50 psionics, by mechanic (no saving-throw powers, no
    # Psi-Sword): use, exact ISP cost, the handler's effect. Candidate overlays casting-20261127; unpatched is the live
    # comparison, reported, not judged.
    "psicheck": {
        "title": "Psionic sample: mind bolt, bio-regeneration, healing touch, mind block, sixth sense, nightvision, see the invisible, psi-shield, telekinetic force field, detect psionics, sense evil, presence sense, deaden pain, ectoplasm, sense time: use, ISP cost, effect, error logs",
        "candidate": "worktrees/psicheck-20261129",
        "script": "evidence/psicheck_test.py",
        "modes": [["unpatched", 17], ["candidate", 17]],
        "estimate_s": 1200,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/psicheck-20261129/evidence/fx.py", "wt:casting-20261127"],
    },
    # boltprobe-20261129: read-only probe of a code-reading finding (energy bolt and mind bolt on an SDC being take MDC,
    # not HP or SDC; docs/owner-decisions.md Needs owner). PASS = the finding is confirmed as described; not a rules verdict.
    "boltprobe": {
        "title": "Energy bolt probe: energy bolt and mind bolt at a human (MDC drops, HP and SDC unchanged), control at a dragon, repeated bolts until death, error logs",
        "candidate": "worktrees/boltprobe-20261129",
        "script": "evidence/boltprobe_test.py",
        "modes": [["probe", 5]],
        "estimate_s": 480,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/boltprobe-20261129/evidence/fx.py", "wt:casting-20261127"],
    },
    # psiknight-20261129 (owner request 2026-11-29): a Cyber-Knight summons the psionic psi-sword with "psi-sword" and
    # "psi psi-sword". Both modes overlay the install chain (casting, spacing, prowl, psitimer); candidate adds psiknight.
    "psiknight": {
        "title": "Cyber-Knight psi-sword words: psi-sword and psi psi-sword run the Cyber-Knight toggle; psisword unchanged; non-Cyber-Knights never get the toggle; error logs",
        "candidate": "worktrees/psiknight-20261129",
        "script": "evidence/psiknight_test.py",
        "modes": [["unpatched", 7], ["candidate", 7]],
        "baseline_expect": {"unpatched": 4},
        "estimate_s": 540,
        "mode_timeout": 600,
        "identity_sources": [TP, "worktrees/psiknight-20261129/evidence/fx.py", "wt:casting-20261127", "wt:spacing-20261127",
                             "wt:prowl-20261127", "wt:psitimer-20261129"],
    },
    # callprobe-20261129 (owner approval 2026-11-29): read-only probe of the 11 call_outs to private functions. PASS means the
    # defect is confirmed (the call_out never ran); controls show the effect works when issued directly.
    "callprobe": {
        "title": "Call_out probe: tattoo weapon auto-wield (4), rest ticks, Glitter Boy and SAMAS armor auto-wear, pending skill grants at login, promotion announcement; PASS = the call_out never runs",
        "candidate": "worktrees/callprobe-20261129",
        "script": "evidence/callprobe_test.py",
        "modes": [["probe", 10]],
        "estimate_s": 720,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/callprobe-20261129/evidence/fx.py"],
    },
    # callfix-20261129 (owner approval 2026-11-29): 'private' becomes 'static' on the 8 functions call_outs target. Both modes
    # overlay the install chain (casting, spacing, prowl, psitimer); candidate adds callfix.
    "callfix": {
        "title": "call_out fix: tattoo weapons auto-wield, rest ticks heal, Glitter Boy and SAMAS armor worn by the pilot, a pilot in body armor keeps it and is told, pending skill grants applied at login, promotion announcement naming the promoter, error logs",
        "candidate": "worktrees/callfix-20261129",
        "script": "evidence/callfix_test.py",
        "modes": [["unpatched", 11], ["candidate", 11]],
        "baseline_expect": {"unpatched": 1},
        "estimate_s": 1560,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/callfix-20261129/evidence/fx.py", "wt:casting-20261127", "wt:spacing-20261127",
                             "wt:prowl-20261127", "wt:psitimer-20261129"],
    },
    # tradefix-20261129 (owner approval 2026-11-29): a prototype for do_cancel() so cmds/mortal/_trade.c compiles. unpatched
    # runs the live files (the command never loads); candidate overlays tradefix.
    # defects-20261129 (owner approval 2026-11-29, designs 1 to 3 and mend wounds): NPC Rifts pools from authored hp, extra
    # attacks from the level (players only), unspent skill slots saved, mend wounds capped. The fixture copies the live lib,
    # which holds the whole install chain since 2026-11-30, so unpatched = live and candidate overlays this batch only.
    "defects": {
        "title": "Approved defect fixes: NPC Rifts health pools, extra attacks from level, skill slots kept at logout, mend wounds capped, error logs",
        "candidate": "worktrees/defects-20261129",
        "script": "evidence/defects_test.py",
        "modes": [["unpatched", 22], ["candidate", 22]],
        "baseline_expect": {"unpatched": 13},
        "estimate_s": 1080,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/defects-20261129/evidence/fx.py"],
    },
    # adminring-20261130 (owner decisions 2026-11-30, Option A): the admin ring binds the admin tools hidden and weightless.
    # unpatched has no ring file (only R08 can pass); candidate overlays the two new files.
    "adminring": {
        "title": "Admin ring: tools bound hidden and weightless, menus work, has_wiz_tool, no login re-grant, drop restores, others get nothing, demotion removes all, error logs",
        "candidate": "worktrees/adminring-20261130",
        "script": "evidence/adminring_test.py",
        "modes": [["unpatched", 8], ["candidate", 8]],
        "baseline_expect": {"unpatched": 1},
        "estimate_s": 900,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/adminring-20261130/evidence/fx.py"],
    },
    # adminringfix-20261130: the ring keeps exactly one of each tool (first version adminring-20261130 is live and gave ten
    # tools after login). unpatched = live with the first ring (fails R04 and R05); candidate overlays the fix.
    "adminringfix": {
        "title": "Admin ring fix: one of each tool after login; tools hidden and weightless, menus, has_wiz_tool, drop, others, demotion, error logs",
        "candidate": "worktrees/adminringfix-20261130",
        "script": "evidence/adminring_test.py",
        "modes": [["unpatched", 8], ["candidate", 8]],
        "baseline_expect": {"unpatched": 6},
        "estimate_s": 900,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/adminringfix-20261130/evidence/fx.py"],
    },
    # news-20261130 (owner decision 2026-11-30, accepted as built): staff-only login news pages.
    "news": {
        "title": "Staff-only login news: creators see the new immortal page, admins the new arch page, mortals neither; unused files in news/hold; player news unchanged; shown once; error logs",
        "candidate": "worktrees/news-20261130",
        "script": "evidence/news_test.py",
        "modes": [["unpatched", 7], ["candidate", 7]],
        "baseline_expect": {"unpatched": 4},
        "estimate_s": 480,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/news-20261130/evidence/fx.py"],
    },
    "mdsdc": {
        "title": "Mega-Damage on S.D.C. beings: 12 damage spells and powers at an S.D.C. human, an MDC being and a mixed case; time warp; burn control; thresholds; a real energy bolt; error logs",
        "candidate": "worktrees/mdsdc-20261130",
        "script": "evidence/mdsdc_test.py",
        "modes": [["unpatched", 44], ["candidate", 44]],
        "baseline_expect": {"unpatched": 15},
        "estimate_s": 860,
        "mode_timeout": 1500,
        "identity_sources": [TP, "worktrees/mdsdc-20261130/evidence/fx.py", "worktrees/mdsdc-20261130/evidence/mdsdc_codes.py"],
    },
    "carrylimit": {
        "title": "Carry limit from P.S. (x 10 lb, x 20 lb from P.S. 17): limits, staff menu and relog, starting kits of the first 34 OCCs, power armor pilots, a weak staff member's tools, error logs",
        "candidate": "worktrees/carrylimit-20261130",
        "script": "evidence/carrylimit_test.py",
        "modes": [["unpatched", 42], ["candidate", 42]],
        "baseline_expect": {"unpatched": 18},
        "estimate_s": 1500,
        "mode_timeout": 1800,
        "identity_sources": [TP, "worktrees/carrylimit-20261130/evidence/fx.py", "worktrees/carrylimit-20261130/evidence/carrylimit_codes.py"],
    },
    "helptopics": {
        "title": "Help pages grounded in the code: alignment, email, l, i, exa, help, testcolor and the corrected alias page; error logs",
        "candidate": "worktrees/helptopics-20261130",
        "script": "evidence/helptopics_test.py",
        "modes": [["unpatched", 9], ["candidate", 9]],
        "baseline_expect": {"unpatched": 1},
        "estimate_s": 360,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/helptopics-20261130/evidence/fx.py"],
    },
    "armtext": {
        "title": "Armour wear and remove messages: no 'his a', no 'your a ... (worn)'; a, an, The and no-article shorts, the companion token; unchanged lines kept; error logs",
        "candidate": "worktrees/armtext-20261130",
        "script": "evidence/armtext_test.py",
        "modes": [["unpatched", 9], ["candidate", 9]],
        "baseline_expect": {"unpatched": 3},
        "estimate_s": 420,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/armtext-20261130/evidence/fx.py", "worktrees/armtext-20261130/evidence/armtext_codes.py"],
    },
    "mdweapons": {
        "title": "Mega-Damage weapons on S.D.C. beings (x 100 after fields, talisman and MDC armor), S.D.C. armor ruined, P.S. bonus, powers through apply_power_damage, flaming arrow, vehicle beam, real shoot, messages, error logs",
        "candidate": "worktrees/mdweapons-20261130",
        "script": "evidence/mdweapons_test.py",
        "modes": [["unpatched", 19], ["candidate", 19]],
        "baseline_expect": {"unpatched": 6},
        "estimate_s": 780,
        "mode_timeout": 1500,
        "identity_sources": [TP, "worktrees/mdweapons-20261130/evidence/fx.py", "worktrees/mdweapons-20261130/evidence/mdweapons_codes.py"],
    },
    "mdcombined": {
        "title": "mdsdc's 44 spell and power checks rerun on the combined mdsdc plus weapons files (what the combined installer writes)",
        "candidate": "worktrees/mdweapons-20261130",
        "script": "evidence/mdcombined_test.py",
        "modes": [["unpatched", 44], ["candidate", 44]],
        "baseline_expect": {"unpatched": 15},
        "estimate_s": 900,
        "mode_timeout": 1500,
        "identity_sources": [TP, "worktrees/mdweapons-20261130/evidence/fx.py", "worktrees/mdweapons-20261130/evidence/mdsdc_codes.py"],
    },
    "chargenshow": {
        "title": "Creation step shown again after the login news: a new character, a mid-creation one with and without unread news, a finished one, error logs",
        "candidate": "worktrees/chargenshow-20261130",
        "script": "evidence/chargenshow_test.py",
        "modes": [["unpatched", 5], ["candidate", 5]],
        "baseline_expect": {"unpatched": 3},
        "estimate_s": 420,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/chargenshow-20261130/evidence/fx.py"],
    },
    "tradefix": {
        "title": "Trade command loads: request, accept with the trade window, cancel, 60 s timeout cancels, error logs",
        "candidate": "worktrees/tradefix-20261129",
        "script": "evidence/tradefix_test.py",
        "modes": [["unpatched", 6], ["candidate", 6]],
        "baseline_expect": {"unpatched": 0},
        "estimate_s": 600,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/tradefix-20261129/evidence/fx.py"],
    },
    # dogboy-20261129 (owner approval 2026-11-29): the dog boy completes real chargen, elective and secondary picks
    # included (racecheck's files untouched so racecheck2's pass stays current). Live code, no overlay.
    # falconry-20261202: probe of the live falconry code (no overlay). Identity includes the live files it exercises.
    "falconry": {
        "title": "Falconry probe: glove from the store, falconer trade and refusals, hawk commands and say commands, send, hunt, eating corpses, save and restore, error logs",
        "candidate": "worktrees/falconry-20261202",
        "script": "evidence/falconry_test.py",
        "modes": [["live", 22]],
        "estimate_s": 420,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/falconry-20261202/evidence/fx.py",
                             "nightmare3_fluffos_v2/lib/domains/Praxis/npcs/falconer.c",
                             "nightmare3_fluffos_v2/lib/domains/Praxis/equipment/trained_hawk.c",
                             "nightmare3_fluffos_v2/lib/domains/Praxis/equipment/leather_glove.c",
                             "nightmare3_fluffos_v2/lib/domains/Praxis/monsters/general_vendor.c",
                             "nightmare3_fluffos_v2/lib/domains/Praxis/areas/monument_square.c",
                             "nightmare3_fluffos_v2/lib/std/rifts_pet.c",
                             "nightmare3_fluffos_v2/lib/domains/Praxis/obj/pet_bond.c",
                             "nightmare3_fluffos_v2/lib/daemon/rifts_skills.c",
                             ],
    },
    # magic1-20261202: cost sweep of every spell and power (114 + 2, 50 + 1) on the candidate, in four ~20-minute suites.
    "magic1a": {
        "title": "magic1 cost sweep 1 of 4: the 16 sample spells and spell shard 1, each cast at exactly its PPE cost with no error (effect not judged)",
        "candidate": "worktrees/magic1-20261202",
        "script": "evidence/castall_test.py",
        "modes": [["s0", 18], ["s1", 27]],
        "estimate_s": 1080,
        "mode_timeout": 1500,
        "identity_sources": [TP, "worktrees/magic1-20261202/evidence/fx.py", "worktrees/magic1-20261202/evidence/pk.py", "worktrees/magic1-20261202/docs/tested.sha256"],
    },
    "magic1b": {
        "title": "magic1 cost sweep 2 of 4: spell shards 2 and 3 (shard 3 holds superhuman strength), each cast at exactly its PPE cost with no error",
        "candidate": "worktrees/magic1-20261202",
        "script": "evidence/castall_test.py",
        "modes": [["s2", 27], ["s3", 27]],
        "estimate_s": 1320,
        "mode_timeout": 1500,
        "identity_sources": [TP, "worktrees/magic1-20261202/evidence/fx.py", "worktrees/magic1-20261202/evidence/pk.py", "worktrees/magic1-20261202/docs/tested.sha256"],
    },
    "magic1c": {
        "title": "magic1 cost sweep 3 of 4: spell shard 4 (holds negate poison) and the 15 sample powers, each used at exactly its cost with no error",
        "candidate": "worktrees/magic1-20261202",
        "script": "evidence/castall_test.py",
        "modes": [["s4", 27], ["p0", 17]],
        "estimate_s": 1080,
        "mode_timeout": 1500,
        "identity_sources": [TP, "worktrees/magic1-20261202/evidence/fx.py", "worktrees/magic1-20261202/evidence/pk.py", "worktrees/magic1-20261202/docs/tested.sha256"],
    },
    "magic1d": {
        "title": "magic1 cost sweep 4 of 4: the remaining 36 powers (holds impervious to cold), each used at exactly its ISP cost with no error",
        "candidate": "worktrees/magic1-20261202",
        "script": "evidence/castall_test.py",
        "modes": [["p1", 38]],
        "estimate_s": 780,
        "mode_timeout": 1500,
        "identity_sources": [TP, "worktrees/magic1-20261202/evidence/fx.py", "worktrees/magic1-20261202/evidence/pk.py", "worktrees/magic1-20261202/docs/tested.sha256"],
    },
    "magic1fx": {
        "title": "magic1 effects: superhuman strength (self, expiry, touch), negate poison, psionic impervious to cold; error logs",
        "candidate": "worktrees/magic1-20261202",
        "script": "evidence/magic1fx_test.py",
        "modes": [["candidate", 7]],
        "estimate_s": 300,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/magic1-20261202/evidence/fx.py", "worktrees/magic1-20261202/evidence/pk.py", "worktrees/magic1-20261202/docs/tested.sha256"],
    },
    "dogboy": {
        "title": "Dog boy completes creation: elective and secondary picks, creation done, race and OCC, score and skills, ID card, HP pool, error logs",
        "candidate": "worktrees/dogboy-20261129",
        "script": "evidence/dogboy_test.py",
        "modes": [["live", 7]],
        "estimate_s": 300,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/dogboy-20261129/evidence/fx.py"],
    },
    # helpnames-20261129 (owner approval 2026-11-29): help for OCC names with parentheses or dots (daemon/help.c).
    "helpnames": {
        "title": "help for OCC names with parentheses or dots: knight (europe), special forces (merc), pirate (s.a.), sailor (s.a.); old names and unknown topics unchanged; error logs",
        "candidate": "worktrees/helpnames-20261129",
        "script": "evidence/helpnames_test.py",
        "modes": [["unpatched", 8], ["candidate", 8]],
        "baseline_expect": {"unpatched": 4},
        "estimate_s": 300,
        "mode_timeout": 600,
        "identity_sources": [TP, "worktrees/helpnames-20261129/evidence/fx.py"],
    },
    # saytouch-20261129 (owner request 2026-11-29): say puts the language after the quote, lower case; touch accepts the
    # tattoo name before 'tattoo'. Candidate overlays saytouch; unpatched is the live comparison (S01, S02, T01 fail).
    "saytouch": {
        "title": "Say language order and touch by tattoo name: 'You say, \"hello\" in american.', listener line, Moxim still answers, 'touch flaming sword tattoo' summons and wields the sword, location form, unknown location, error logs",
        "candidate": "worktrees/saytouch-20261129",
        "script": "evidence/saytouch_test.py",
        "modes": [["unpatched", 7], ["candidate", 7]],
        "baseline_expect": {"unpatched": 4},
        "estimate_s": 480,
        "mode_timeout": 600,
        "identity_sources": [TP, "worktrees/saytouch-20261129/evidence/fx.py"],
    },
    # EX-5 Behemoth route probe (ex5probe-20261127): read-only, no overlay; each RESULT is one route step today.
    "ex5-probe": {
        "title": "EX-5 route probe: shovel, dig, chamber, refuel, board, cockpit, power, HUD, piloting, short directions, status, out, eject, error logs",
        "candidate": "worktrees/ex5probe-20261127",
        "script": "evidence/ex5_probe.py",
        "modes": [["probe", 18]],
        "estimate_s": 240,
        "mode_timeout": 900,
        "identity_sources": [TP],
    },
    "ex5-diag": {
        "title": "EX-5 probe audit: knife control, shovel weight, dig from the clearing, cockpit command argument, room areas",
        "candidate": "worktrees/ex5probe-20261127",
        "script": "evidence/ex5_diag.py",
        "modes": [["diag", 8]],
        "estimate_s": 150,
        "mode_timeout": 600,
        "identity_sources": [TP],
    },
    # V1 character creation matrix (verify-20261126), two shards of about 20 minutes. No game files: the live lib as is
    # (fixture-only hidden-race path). Rows: VERIFIED against docs/reference/riftsmud, RECORDED, or MISMATCH.
    "verify-v1a": {
        "title": "V1 race matrix, races A to L: creation, attributes and dice, pools, languages, skills, kit against capacity",
        "candidate": "worktrees/verify-20261126",
        "script": "evidence/v1_races.py",
        "modes": [["a", 31]],
        "estimate_s": 1200,
        "mode_timeout": 1800,
        "identity_sources": [TP, "tools/playtest_create_chars.py"],
    },
    "verify-v1b": {
        "title": "V1 race matrix, races L to Z plus the admin race: creation, attributes and dice, pools, languages, skills, kit",
        "candidate": "worktrees/verify-20261126",
        "script": "evidence/v1_races.py",
        "modes": [["b", 32]],
        "estimate_s": 1260,
        "mode_timeout": 1800,
        "identity_sources": [TP, "tools/playtest_create_chars.py"],
    },
    # Splynn Preserves, zone Sprint 4 (preserves-20261126): 30 rooms west of the existing entrance.
    "preserves": {
        "title": "Splynn Preserves (zone Sprint 4): 30 rooms load, two-way exits, entrance hook, walk, spawns, no NPCs in descriptions",
        "candidate": "worktrees/preserves-20261126",
        "script": "evidence/preserves_test.py",
        "modes": [["unpatched", 8], ["candidate", 8]],
        "baseline_expect": {"unpatched": 0},
        "estimate_s": 900,
        "mode_timeout": 1200,
        "identity_sources": [TP],
    },
    # Driver-compat batch 2 on 2.9: std/room.c set_long(mixed) and the gallows.c long_func type bug.
    "compat2": {
        "title": "Driver-compat batch 2 on FluffOS 2.9: room set_long(mixed) and the gallows corpse line",
        "candidate": "worktrees/drivercompat-b2-20261125",
        "script": "evidence/compat2_test.py",
        "modes": [["unpatched", 4], ["candidate", 4]],
        "baseline_expect": {"unpatched": 3},
        "estimate_s": 300,
        "mode_timeout": 900,
        "identity_sources": [TP],
    },
    # Post-install rehearsal (2026-11-25): the current live lib with the three passed candidates (chargenui,
    # rpgrant, driver-compat batch 2) overlaid together, then the unchanged harnesses of the new and the
    # installed candidates in their candidate mode. Installed candidates' files are restored to their CURRENT
    # live versions before start. No own game files; identity = base harnesses, the three candidates and the
    # live files the fixture takes them from.
    "postinstall": {
        "title": "Post-install rehearsal: live lib plus chargenui, rpgrant and driver-compat batch 2, every installed check",
        "candidate": "worktrees/postinstall-20261125",
        "script": "evidence/postinstall_test.py",
        "modes": [["chargenui", 15], ["rpgrant", 6], ["compat2", 4], ["comms", 19], ["lives", 10],
                  ["death", 17], ["pets", 29], ["fixes", 19], ["npclook", 9], ["compat1", 8], ["racehide", 8]],
        "estimate_s": 10200,
        "mode_timeout": 2400,
        "identity_sources": [TP, "tools/playtest_create_chars.py",
            "worktrees/chargenui-20261125/evidence/chargenui_test.py", "worktrees/rpgrant-20261125/evidence/rpgrant_test.py",
            "worktrees/drivercompat-b2-20261125/evidence/compat2_test.py", "worktrees/comms-20261122/evidence/comms_test.py",
            "worktrees/lives-20261122/evidence/lives_test.py", "worktrees/death-20261122/evidence/death_test.py",
            "worktrees/pets-20261122/evidence/pets_test.py", "worktrees/fixes-20261123/evidence/fixes_test.py",
            "worktrees/npclook-20261124/evidence/npclook_test.py", "worktrees/drivercompat-b1-20261124/evidence/compat1_test.py",
            "worktrees/racehide-20261124/evidence/racehide_test.py",
            "wt:chargenui-20261125", "wt:rpgrant-20261125", "wt:drivercompat-b2-20261125",
            "worktrees/chargenui-20261125/docs/tested.sha256", "worktrees/rpgrant-20261125/docs/tested.sha256",
            "worktrees/drivercompat-b2-20261125/docs/tested.sha256"] + POSTINSTALL_LIVE,
    },
    # Post-install families (owner decision 2026-11-26): the postinstall wrapper, one mode per suite, about 1 to 15
    # minutes each (measured in run suite-20261126-173007-c66e7b). Each goes stale only when its own harness, its own
    # candidate (wt:) or that candidate's live files change. Harnesses, assertions, expected counts and the mode
    # timeout are postinstall's own, unchanged.
    "pi-chargenui": {
        "title": "Post-install family chargenui: the chargenui checks on a copy of the current production code",
        "candidate": "worktrees/postinstall-20261125",
        "script": "evidence/postinstall_test.py",
        "modes": [["chargenui", 15]],
        "estimate_s": 1020,
        "mode_timeout": 2400,
        "identity_sources": [TP, "tools/playtest_create_chars.py", "worktrees/chargenui-20261125/evidence/chargenui_test.py", "wt:chargenui-20261125"] + family_live("chargenui-20261125"),
    },
    "pi-rpgrant": {
        "title": "Post-install family rpgrant: the rpgrant checks on a copy of the current production code",
        "candidate": "worktrees/postinstall-20261125",
        "script": "evidence/postinstall_test.py",
        "modes": [["rpgrant", 6]],
        "estimate_s": 300,
        "mode_timeout": 2400,
        "identity_sources": [TP, "tools/playtest_create_chars.py", "worktrees/rpgrant-20261125/evidence/rpgrant_test.py", "wt:rpgrant-20261125"] + family_live("rpgrant-20261125"),
    },
    "pi-compat2": {
        "title": "Post-install family compat2: the compat2 checks on a copy of the current production code",
        "candidate": "worktrees/postinstall-20261125",
        "script": "evidence/postinstall_test.py",
        "modes": [["compat2", 4]],
        "estimate_s": 240,
        "mode_timeout": 2400,
        "identity_sources": [TP, "tools/playtest_create_chars.py", "worktrees/drivercompat-b2-20261125/evidence/compat2_test.py", "wt:drivercompat-b2-20261125"] + family_live("drivercompat-b2-20261125"),
    },
    "pi-comms": {
        "title": "Post-install family comms: the comms checks on a copy of the current production code",
        "candidate": "worktrees/postinstall-20261125",
        "script": "evidence/postinstall_test.py",
        "modes": [["comms", 19]],
        "estimate_s": 480,
        "mode_timeout": 2400,
        "identity_sources": [TP, "tools/playtest_create_chars.py", "worktrees/comms-20261122/evidence/comms_test.py", "wt:comms-20261122"] + family_live("comms-20261122"),
    },
    "pi-lives": {
        "title": "Post-install family lives: the lives checks on a copy of the current production code",
        "candidate": "worktrees/postinstall-20261125",
        "script": "evidence/postinstall_test.py",
        "modes": [["lives", 10]],
        "estimate_s": 540,
        "mode_timeout": 2400,
        "identity_sources": [TP, "tools/playtest_create_chars.py", "worktrees/lives-20261122/evidence/lives_test.py", "wt:lives-20261122"] + family_live("lives-20261122"),
    },
    "pi-death": {
        "title": "Post-install family death: the death checks on a copy of the current production code",
        "candidate": "worktrees/postinstall-20261125",
        "script": "evidence/postinstall_test.py",
        "modes": [["death", 17]],
        "estimate_s": 600,
        "mode_timeout": 2400,
        "identity_sources": [TP, "tools/playtest_create_chars.py", "worktrees/death-20261122/evidence/death_test.py", "wt:death-20261122"] + family_live("death-20261122"),
    },
    "pi-pets": {
        "title": "Post-install family pets: the pets checks on a copy of the current production code",
        "candidate": "worktrees/postinstall-20261125",
        "script": "evidence/postinstall_test.py",
        "modes": [["pets", 29]],
        "estimate_s": 960,
        "mode_timeout": 2400,
        "identity_sources": [TP, "tools/playtest_create_chars.py", "worktrees/pets-20261122/evidence/pets_test.py", "wt:pets-20261122"] + family_live("pets-20261122"),
    },
    "pi-fixes": {
        "title": "Post-install family fixes: the fixes checks on a copy of the current production code",
        "candidate": "worktrees/postinstall-20261125",
        "script": "evidence/postinstall_test.py",
        "modes": [["fixes", 19]],
        "estimate_s": 780,
        "mode_timeout": 2400,
        "identity_sources": [TP, "tools/playtest_create_chars.py", "worktrees/fixes-20261123/evidence/fixes_test.py", "wt:fixes-20261123"] + family_live("fixes-20261123"),
    },
    "pi-npclook": {
        "title": "Post-install family npclook: the npclook checks on a copy of the current production code",
        "candidate": "worktrees/postinstall-20261125",
        "script": "evidence/postinstall_test.py",
        "modes": [["npclook", 9]],
        "estimate_s": 360,
        "mode_timeout": 2400,
        "identity_sources": [TP, "tools/playtest_create_chars.py", "worktrees/npclook-20261124/evidence/npclook_test.py", "wt:npclook-20261124"] + family_live("npclook-20261124"),
    },
    "pi-compat1": {
        "title": "Post-install family compat1: the compat1 checks on a copy of the current production code",
        "candidate": "worktrees/postinstall-20261125",
        "script": "evidence/postinstall_test.py",
        "modes": [["compat1", 8]],
        "estimate_s": 240,
        "mode_timeout": 2400,
        "identity_sources": [TP, "tools/playtest_create_chars.py", "worktrees/drivercompat-b1-20261124/evidence/compat1_test.py", "wt:drivercompat-b1-20261124"] + family_live("drivercompat-b1-20261124"),
    },
    "pi-racehide": {
        "title": "Post-install family racehide: the racehide checks on a copy of the current production code",
        "candidate": "worktrees/postinstall-20261125",
        "script": "evidence/postinstall_test.py",
        "modes": [["racehide", 8]],
        "estimate_s": 240,
        "mode_timeout": 2400,
        "identity_sources": [TP, "tools/playtest_create_chars.py", "worktrees/racehide-20261124/evidence/racehide_test.py", "wt:racehide-20261124"] + family_live("racehide-20261124"),
    },
    # OCC skill choices after staff assignment ('learn') and Rifts per-level skill improvement on advance.
    "progression": {
        "title": "OCC-related/secondary skill choices after setocc, and per-level skill improvement on advance",
        "candidate": "worktrees/progression-20261125",
        "script": "evidence/progression_test.py",
        "modes": [["unpatched", 6], ["candidate", 6]],
        "baseline_expect": {"unpatched": 0},
        "estimate_s": 420,
        "mode_timeout": 900,
        "identity_sources": [TP],
    },
    # AetherMUD Studio grid editor: static check + isolated driver load of the staged rooms of the
    # area last saved from the editor (apps/studio/staging/grid/current-area.txt). The number of
    # assertions depends on the area, so the harness announces it first with a "PLAN <n>" line.
    "studio-grid": {
        "title": "Studio grid editor: staged area check (isolated driver copy)",
        "candidate": "apps/studio/staging",
        "script": "tools/studio/grid_check.py",
        "script_path": "tools/studio/grid_check.py",
        "modes": [["check", None]],
        "mode_timeout": 300,
    },
    # Studio 0.8.0 sandbox area editor: isolated load check of the staged rooms of the area last saved
    # (apps/studio/staging/sandbox/current-area.txt). Publish requires a successful run of this suite
    # for the same area with the same file hashes (AREA and OVERLAY lines).
    "studio-area": {
        "title": "Studio sandbox area: staged rooms load in an isolated driver copy",
        "candidate": "apps/studio/staging",
        "script": "tools/studio/area_check.py",
        "script_path": "tools/studio/area_check.py",
        "modes": [["check", None]],
        "estimate_s": 90,
        "mode_timeout": 300,
    },
    # Studio 1.1.0 review export: isolated load check of the exact revision registered by Test This Area
    # (apps/studio/staging/review/registered.json, which names the area, its revision and every file
    # hash). The harness refuses files that differ from the registration; REVISION and OVERLAY lines record
    # what was loaded. Export is not approval; nothing is promoted.
    "studio-review": {
        "title": "Studio review area: the exported revision loads in an isolated driver copy",
        "candidate": "apps/studio/staging/review",
        "script": "tools/studio/review_check.py",
        "script_path": "tools/studio/review_check.py",
        "modes": [["check", None]],
        "estimate_s": 90,
        "mode_timeout": 300,
        "identity_sources": ["apps/studio/staging/review/registered.json"],
    },
    # helpalias-20261201: five 2009 help-index topics alias to pages that already exist (helpall run suite-20261201-001803-df7fe4).
    "helpalias": {
        "title": "help aliases: three strikes policy, icq, laugh, thank, think find their existing pages; controls; error logs",
        "candidate": "worktrees/helpalias-20261201",
        "script": "evidence/helpalias_test.py",
        "modes": [["unpatched", 9], ["candidate", 9]],
        "baseline_expect": {"unpatched": 4},
        "estimate_s": 300,
        "mode_timeout": 600,
        "identity_sources": [TP, "worktrees/helpalias-20261201/evidence/fx.py"],
    },
    "defaults1": {
        "title": "defaults1-20261201 (PLACEHOLDER content, owner decisions C1-C4, N9, N10): four skills, ten help pages, healing table, OOC red/white, EX-5 hull pool, power armor HUD; controls; error logs",
        "candidate": "worktrees/defaults1-20261201",
        "script": "evidence/defaults1_test.py",
        "modes": [["unpatched", 11], ["candidate", 11]],
        "baseline_expect": {"unpatched": 4},
        "estimate_s": 600,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/defaults1-20261201/evidence/fx.py", "worktrees/defaults1-20261201/evidence/pk.py"],
    },
    "firstadmin": {
        "title": "First administrator after a player wipe: one-time setup code, installer, admin with staff tools and Studio login, a second account stays a player, bootstrap closed; error logs",
        "candidate": "worktrees/playerwipe-20261201",
        "script": "evidence/firstadmin_test.py",
        "modes": [["candidate", 11]],
        "estimate_s": 420,
        "mode_timeout": 900,
        "identity_sources": [TP, "tools/playtest_create_chars.py"],
    },
    "guide1": {
        "title": "guide1-20261201: reference guide numbers (16 skills, 31 spell and 13 psionic costs, psionic saves 15/12/10, supernatural carry x 50, dragons without S.D.C., SAMAS 250, Glitter Boy 770, Wastelander 45, EX-5 hull 500), tested on top of fixes, helpalias and defaults1; controls; error logs",
        "candidate": "worktrees/guide1-20261201",
        "script": "evidence/guide1_test.py",
        "modes": [["unpatched", 12], ["candidate", 12]],
        "baseline_expect": {"unpatched": 2},
        "estimate_s": 600,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/guide1-20261201/evidence/fx.py", "worktrees/guide1-20261201/evidence/pk.py",
                             "worktrees/guide1-20261201/evidence/guide_values.json",
                             "worktrees/fixes-20261201/docs/tested.sha256", "worktrees/helpalias-20261201/docs/tested.sha256",
                             "worktrees/defaults1-20261201/docs/tested.sha256"],
    },
    "athletics": {
        "title": "athletics-20261201: juicer, crazy and maxi-man get athletics held without a percentage (C5 follow-up; was 50%/55%); bonus skills still held; ordinary skills keep percentages; error logs",
        "candidate": "worktrees/athletics-20261201",
        "script": "evidence/athletics_test.py",
        "modes": [["unpatched", 5], ["candidate", 5]],
        "baseline_expect": {"unpatched": 3},
        "estimate_s": 300,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/athletics-20261201/evidence/fx.py",
                             "worktrees/athletics-20261201/docs/tested.sha256"],
    },
    "nogm": {
        "title": "nogm-20261207: no Gamemaster in character creation or rifts_welcome; no dormant OCC step; list still shows races; chargen control; error logs",
        "candidate": "worktrees/nogm-20261207",
        "script": "evidence/nogm_test.py",
        # 2026-12-08 (owner approval): staged files equal live (chargenorder later replaced setter.c); the unpatched
        # mode was identical and is gone; N04 walks chargenorder's roll and gender steps.
        "modes": [["candidate", 7]],
        "estimate_s": 240,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/nogm-20261207/evidence/fx.py", "worktrees/nogm-20261207/docs/tested.sha256"],
    },
    "occview": {
        "title": "occview-20261207: occs lists only OCCs the race allows and the attributes meet, never Sunaj, ends with the tell line; help occs; staff check control; error logs",
        "candidate": "worktrees/occview-20261207",
        "script": "evidence/occview_test.py",
        "modes": [["unpatched", 7], ["candidate", 7]],
        "baseline_expect": {"unpatched": 2},
        "estimate_s": 420,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/occview-20261207/evidence/fx.py", "worktrees/occview-20261207/docs/tested.sha256"],
    },
    "sunajhelp": {
        "title": "sunajhelp-20261207: help clan and help sunaj assassin do not name the clan; joining needs IQ 12, ME 12, PP 14 and says only 'You are not suited.'; controls; error logs",
        "candidate": "worktrees/sunajhelp-20261207",
        "script": "evidence/sunajhelp_test.py",
        "modes": [["unpatched", 6], ["candidate", 6]],
        "baseline_expect": {"unpatched": 3},
        "estimate_s": 420,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/sunajhelp-20261207/evidence/fx.py", "worktrees/sunajhelp-20261207/docs/tested.sha256"],
    },
    "stafftell": {
        "title": "stafftell-20261207: players may tell online staff; player-to-player tells blocked; one answer for every unreachable name; staff tell control; help; error logs",
        "candidate": "worktrees/stafftell-20261207",
        "script": "evidence/stafftell_test.py",
        "modes": [["unpatched", 8], ["candidate", 8]],
        "baseline_expect": {"unpatched": 2},
        "estimate_s": 420,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/stafftell-20261207/evidence/fx.py", "worktrees/stafftell-20261207/docs/tested.sha256"],
    },
    "skillview": {
        "title": "skillview-20261207: pskills, sskills and skills show known and pickable skills from the O.C.C. or R.C.C. list and how to ask; no list is invented; error logs",
        "candidate": "worktrees/skillview-20261207",
        "script": "evidence/skillview_test.py",
        "modes": [["unpatched", 8], ["candidate", 8]],
        "baseline_expect": {"unpatched": 1},
        "estimate_s": 420,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/skillview-20261207/evidence/fx.py", "worktrees/skillview-20261207/docs/tested.sha256"],
    },
    "sdcmdc": {
        "title": "sdcmdc-20261207: S.D.C. attacks on M.D.C. targets (N1): each hit converts on its own, 100 S.D.C. = 1 M.D., rounded down, nothing carried over; under 100 it bounces; mdc_creature NPCs and M.D.C. armor included; parried, own dice, ammo spent; M.D. and S.D.C. controls unchanged; error logs",
        "candidate": "worktrees/sdcmdc-20261207",
        "script": "evidence/sdcmdc_test.py",
        "modes": [["unpatched", 12], ["candidate", 12]],
        "baseline_expect": {"unpatched": 3},
        "estimate_s": 420,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/sdcmdc-20261207/evidence/fx.py", "worktrees/sdcmdc-20261207/evidence/sdcmdc_codes.py",
                             "worktrees/sdcmdc-20261207/docs/tested.sha256"],
    },
    "netmove": {
        "title": "netmove-20261208: a living held by a magic net (or cannot_move or entangled: Freeze, Constrain Being) cannot leave by any exit, go, enter, flee, wimpy, follow or NPC wandering; net and held-fast messages; timer and damage release free it; unheld movement unchanged; error logs",
        "candidate": "worktrees/netmove-20261208",
        "script": "evidence/netmove_test.py",
        "modes": [["unpatched", 11], ["candidate", 11]],
        "baseline_expect": {"unpatched": 4},
        "estimate_s": 360,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/netmove-20261208/evidence/fx.py", "worktrees/netmove-20261208/evidence/netmove_codes.py",
                             "worktrees/netmove-20261208/docs/tested.sha256"],
    },
    # Grenades and the free vibro-knife (grenades-20261208, N2 Q1-Q9 and Part A option a). Built on sdcmdc-20261207 (now
    # live). Candidate only: the live lib has no throw command, high explosive grenade or smoke cloud.
    "grenades": {
        "title": "grenades-20261208: throw frag, high explosive and plasma (full roll on the target, half on others the thrower may attack, thrower and low-level players untouched, never parried, no P.S. bonus, x 100 on an S.D.C. body), no-attack rooms refused, one attack in combat, smoke cloud and its -5 ranged strike penalty, vendor prices and HE sale, free vibro-knife in the no-O.C.C. kit, error logs",
        "candidate": "worktrees/grenades-20261208",
        "script": "evidence/grenades_test.py",
        "modes": [["candidate", 13]],
        "estimate_s": 360,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/grenades-20261208/evidence/fx.py", "worktrees/grenades-20261208/evidence/grenades_codes.py",
                             "worktrees/grenades-20261208/docs/tested.sha256"],
    },
    # EX-5 Behemoth (ex5-20261208): cockpit parsing, piloting mode, keypad, exterior, refuel, beam safety. Candidate only:
    # on the live code the EX-5 cannot be powered on, so an unpatched comparison would only repeat that one failure.
    "ex5": {
        "title": "ex5-20261208: EX-5 power on/off (skill, staff skip), status, piloting mode (outside view, every direction, go and drive, ladder suppressed, pilot/unpilot/stop), pilot-only fire and power off, takeover, particle beam and its refusals (player, no attack), hatch keypad, exterior object (boarding wherever parked, out), chamber refuel, look at outside beings refused, error logs",
        "candidate": "worktrees/ex5-20261208",
        "script": "evidence/ex5_test.py",
        "modes": [["candidate", 17]],
        "estimate_s": 420,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/ex5-20261208/evidence/fx.py", "worktrees/ex5-20261208/evidence/ex5_codes.py",
                             "worktrees/ex5-20261208/docs/tested.sha256"],
    },
    "chargenorder": {
        "title": "chargenorder-20261207: original creation order (email at account creation, zone, 5 rolls of 3d6, male or female, race with the approved adjustment, alignment), bare numbers only (no choose; choose/pick/region/alignment words refused; each menu ends with its prompt line and commits on one number; account menu ending Enter a number; zone menu once, after the news; dog boy skill steps numbered); human unchanged, dragon and mutant bear adjusted; error logs",
        "candidate": "worktrees/chargenorder-20261207",
        "script": "evidence/chargenorder_test.py",
        # 2026-12-08 (owner approval): candidate only, no nogm/chargencleanup layers (live holds them); about 10 minutes.
        "modes": [["candidate", 20]],
        "estimate_s": 600,
        "mode_timeout": 1500,
        "identity_sources": [TP, "tools/playtest_create_chars.py", "worktrees/chargenorder-20261207/evidence/fx.py",
                             "worktrees/chargenorder-20261207/docs/tested.sha256"],
    },
    "journey": {
        "title": "journey-20261209: a new player's first session: account and creation (5 characters, 3 zones), start room, starting package against the daemon's own grants, equipment, walk to a nearby target, first fight on the exact NPC attacked, experience (exactly one award), advance to level 2; error logs. Candidate overlays killxp-20261209 (kill experience) and mdcnpc-20261209 (mdc_creature on five M.D.C. NPCs)",
        "candidate": "worktrees/journey-20261209",
        "script": "evidence/journey_test.py",
        # 2026-12-09 (owner go): candidate = killxp + mdcnpc overlaid on the live lib. The live mode (no overlay) ran once:
        # suite-20261209-063128-34791b 30/42 (old harness). J7/J10 failures are gameplay findings.
        # 2026-12-09 (hooks-20261209, delegated default): J12-J14 add one fixture kill per repaired death hook (hydra,
        # wild vampire, pit spider); hooks-20261209 joins the candidate overlay. 52 -> 55.
        "modes": [["candidate", 55]],
        "estimate_s": 1450,
        "mode_timeout": 2400,
        "identity_sources": [TP, "tools/playtest_create_chars.py", "worktrees/journey-20261209/evidence/fx.py",
                             "worktrees/killxp-20261209/docs/tested.sha256", "worktrees/mdcnpc-20261209/docs/tested.sha256",
                             "worktrees/libfix-20261209/docs/tested.sha256", "worktrees/starter-20261209/docs/tested.sha256",
                             "worktrees/hooks-20261209/docs/tested.sha256"],
    },
    "studiobrowse": {
        "title": "studiobrowse-20261209: Studio Files and Help browser, Fedora side: five staff ranks log in with the game's one-time code, then try ../ paths, symbolic links, encoded paths, blocked areas by another name (hard link, letter case), a lower rank above its level (proposed scope) and a forged rank; no password, code or token in the read log",
        "candidate": "worktrees/studiobrowse-20261209",
        "script": "evidence/studiobrowse_test.py",
        # 2026-12-09 (owner go): candidate only; the staged endpoint is called directly with --require-fixture.
        "modes": [["candidate", 10]],
        "estimate_s": 600,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/studiobrowse-20261209/tools-studio/staff_endpoint.py",
                             "worktrees/studiobrowse-20261209/tools-studio/staff.sh"],
    },
    "stoppath": {
        "title": "stoppath-20261209: stop the game without SIGTERM: the staged mud.sh asks the game to stop itself (stop_d.c, shutdown(): players saved, exit code 0), SIGHUP fallback; start and stop twice; fallback clean; no FATAL, no 'Process terminated', no crash line; current mud.sh compared",
        "candidate": "worktrees/stoppath-20261209",
        "script": "evidence/stoppath_fixture.py",
        # 2026-12-09 (owner go): the proof Claude ran once by hand (9/9, evidence/fixture-proof-20261209.txt), as a suite.
        "modes": [["candidate", 9]],
        "estimate_s": 240,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/stoppath-20261209/mud.sh", "worktrees/stoppath-20261209/baseline/mud.sh",
                             "worktrees/stoppath-20261209/evidence/tellprefix_test.py",
                             "worktrees/stoppath-20261209/lib/secure/daemon/stop_d.c"],
    },
    "helprp": {
        "title": "helprp-20261210: help roleplay *wizard staff and the rp reference book name skillrequest (never requestskill <text>) and list RP Skill Tool option 8, Assign an OCC; controls: the tool really has option 8, a player's help skillrequest unchanged; error logs",
        "candidate": "worktrees/helprp-20261210",
        "script": "evidence/helprp_test.py",
        # 2026-12-10 (finish-list item 4): bounded compile check by Claude passed (book loads, no log/errors).
        "modes": [["unpatched", 6], ["candidate", 6]],
        "baseline_expect": {"unpatched": 4},
        "estimate_s": 360,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/helprp-20261210/evidence/fx.py", "worktrees/helprp-20261210/docs/tested.sha256"],
    },
    "workroomrp": {
        "title": "workroomrp-20261210: the RP Wizard's Study holds a role binder; read binder shows the staff handbook roleplay page (skillrequest, option 8); display order; one binder after resets; read book unchanged; error logs",
        "candidate": "worktrees/workroomrp-20261210",
        "script": "evidence/workroomrp_test.py",
        # 2026-12-10 (finish-list item 5, first role batch): bounded compile check by Claude passed (binder and study load).
        "modes": [["unpatched", 7], ["candidate", 7]],
        "baseline_expect": {"unpatched": 2},
        "estimate_s": 360,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/workroomrp-20261210/evidence/fx.py", "worktrees/workroomrp-20261210/docs/tested.sha256"],
    },
    # 2026-12-10 (finish-list item 5, remaining role batches): each candidate overlays workroomrp-20261210 (role_binder.c)
    # first, then its own batch; bounded compile checks by Claude passed. Unpatched: W06 and W07 only.
    "workroomcoding": {
        "title": "workroomcoding-20261210: the Coding Wizard's Workshop holds a role binder; read binder shows the staff handbook coding page; display order; one binder after resets; read book unchanged; error logs",
        "candidate": "worktrees/workroomcoding-20261210",
        "script": "evidence/workroomcoding_test.py",
        "modes": [["unpatched", 7], ["candidate", 7]],
        "baseline_expect": {"unpatched": 2},
        "estimate_s": 360,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/workroomcoding-20261210/evidence/fx.py", "worktrees/workroomcoding-20261210/docs/tested.sha256",
                             "wt:workroomrp-20261210"],
    },
    "workroomdomain": {
        "title": "workroomdomain-20261210: the Domain Wizard's Office holds a role binder; read binder shows the staff handbook domain page; display order; one binder after resets; read book unchanged; error logs",
        "candidate": "worktrees/workroomdomain-20261210",
        "script": "evidence/workroomdomain_test.py",
        "modes": [["unpatched", 7], ["candidate", 7]],
        "baseline_expect": {"unpatched": 2},
        "estimate_s": 360,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/workroomdomain-20261210/evidence/fx.py", "worktrees/workroomdomain-20261210/docs/tested.sha256",
                             "wt:workroomrp-20261210"],
    },
    "workroomadmin": {
        "title": "workroomadmin-20261210: the Admin chamber holds a role binder; read binder shows the staff handbook admin page; display order; one binder after resets; read book unchanged; error logs",
        "candidate": "worktrees/workroomadmin-20261210",
        "script": "evidence/workroomadmin_test.py",
        "modes": [["unpatched", 7], ["candidate", 7]],
        "baseline_expect": {"unpatched": 2},
        "estimate_s": 360,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/workroomadmin-20261210/evidence/fx.py", "worktrees/workroomadmin-20261210/docs/tested.sha256",
                             "wt:workroomrp-20261210"],
    },
    "apprenticeadmin": {
        "title": "apprenticeadmin-20261210: the apprentice kit's admin track, read-only shadowing: the daemon accepts it, the menu lists it and option 6, the brief, no draft and no submission (submit -3), option 6 shows the admin handbook page; control: the rp brief; help kit and help apprentice; error logs",
        "candidate": "worktrees/apprenticeadmin-20261210",
        "script": "evidence/apprenticeadmin_test.py",
        # 2026-12-10 (owner order: the four open questions, delegated defaults): bounded compile check by Claude passed.
        "modes": [["unpatched", 8], ["candidate", 8]],
        "baseline_expect": {"unpatched": 2},
        "estimate_s": 360,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/apprenticeadmin-20261210/evidence/fx.py", "worktrees/apprenticeadmin-20261210/docs/tested.sha256",
                             "worktrees/apprenticeadmin-20261210/docs/root.sha256", "wt:workroomrp-20261210", "wt:workroomadmin-20261210"],
    },
    "splynnquest": {
        "title": "splynnquest-20261210: Rocky\'s Talisman, Splynn\'s first quest: quest_d defines it, say talisman in the Splynn bar starts it, done too early, the black market and ocean rift steps, done: 1500 XP and the armor talisman; one Rocky says prefix; control: the Praxis Rocky; help splynn; error logs",
        "candidate": "worktrees/splynnquest-20261210",
        "script": "evidence/splynnquest_test.py",
        # 2026-12-10 (owner order: the four open questions, delegated defaults): bounded compile check by Claude passed.
        "modes": [["unpatched", 10], ["candidate", 10]],
        "baseline_expect": {"unpatched": 2},
        "estimate_s": 360,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/splynnquest-20261210/evidence/fx.py", "worktrees/splynnquest-20261210/docs/tested.sha256"],
    },
    "gardenbase": {
        "title": "gardenbase-20261210: the New Camelot garden fountain: shut without the necklace or with it only carried, open when worn; the three rooms below connect; display order in the hall; thirty resets give one bush-carried necklace; control: drink fountain; error logs",
        "candidate": "worktrees/gardenbase-20261210",
        "script": "evidence/gardenbase_test.py",
        # 2026-12-10 (owner order: the four open questions, delegated defaults): bounded compile check by Claude passed.
        "modes": [["unpatched", 8], ["candidate", 8]],
        "baseline_expect": {"unpatched": 2},
        "estimate_s": 360,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/gardenbase-20261210/evidence/fx.py", "worktrees/gardenbase-20261210/docs/tested.sha256"],
    },
    "catacombs": {
        "title": "catacombs-20261210: the Splynn church and its stair to the catacombs, the hall dart trap and search jamming it, the empty pedestal, the sarcophagus push refused while the wight stands and opening the vault with the ghostly katana once it is gone, reset closes it; control: the back alley ladder; error logs",
        "candidate": "worktrees/catacombs-20261210",
        "script": "evidence/catacombs_test.py",
        # 2026-12-10 (owner order: the four open questions, delegated defaults): bounded compile check by Claude passed.
        "modes": [["unpatched", 9], ["candidate", 9]],
        "baseline_expect": {"unpatched": 2},
        "estimate_s": 360,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/catacombs-20261210/evidence/fx.py", "worktrees/catacombs-20261210/docs/tested.sha256"],
    },
    "libcheck": {
        "title": "libcheck-20261210: the library check: domains/adm/adm.c and the www who gateway load (2 fixes); the 8 unreachable legacy files (attic/class_change, standardOld hall to hall5, setter, supply2) are retired and nothing names them; control: live Praxis hall and setter load; error logs",
        "candidate": "worktrees/libcheck-20261210",
        "script": "evidence/libcheck_test.py",
        # 2026-12-10 (finish-list item 7): bounded compile check by Claude passed (both load, log/errors none with the 8 removed).
        "modes": [["unpatched", 5], ["candidate", 5]],
        "baseline_expect": {"unpatched": 2},
        "estimate_s": 300,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/libcheck-20261210/evidence/fx.py", "worktrees/libcheck-20261210/docs/tested.sha256",
                             "worktrees/libcheck-20261210/docs/retire.sha256"],
    },
    "combatfeel": {
        "title": "combatfeel-20261210: fast automatic combat (a turn every 2 s, all attacks per melee each turn), the guide's strike roll, no old Nightmare lines and no numbers in combat text, a Mega-Damage hit as a verb, two spells per melee with a wait message, flee after the turn's attacks, magicnet and windrush with no target at the current opponent, the Mute spell (data, silences say/tell/casting, emote still works); error logs",
        "candidate": "worktrees/combatfeel-20261210",
        "script": "evidence/combatfeel_test.py",
        # 2026-12-10 (owner play report and answers): compile check and installer offline test 11/11 by Claude.
        "modes": [["unpatched", 12], ["candidate", 12]],
        # 4, not 2 (run suite-20261210-230556-9080ee): the old code made one attack in 10 s, so K01 and K02 (no old
        # lines, no numbers) pass there with nothing to look at; K07 and K12 pass as expected.
        "baseline_expect": {"unpatched": 4},
        "estimate_s": 660,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/combatfeel-20261210/evidence/fx.py", "worktrees/combatfeel-20261210/docs/tested.sha256"],
    },
    "guidespells1": {
        "title": "guidespells1-20261210: eight guide spells of levels 2 to 5 (befuddle, heavy breathing, float in air, paralysis: lesser, resist fire, blind, trance, superhuman speed): guide P.P.E., the strike, parry, dodge and attack changes in the combat daemon, M.D.C. armor stops blind, a paralyzed leg keeps the target in the room, trance stops every command, resist fire blunts a fire bolt, the guide's 'paralysis: lesser' spelling; error logs",
        "candidate": "worktrees/guidespells1-20261210",
        "script": "evidence/guidespells1_test.py",
        # 2026-12-10 (owner Q12 answer): compile check on top of combatfeel and installer offline test 11/11 by Claude.
        # candidate mode overlays combatfeel-20261210 first (REQUIRES), then this batch.
        "modes": [["unpatched", 12], ["candidate", 12]],
        "baseline_expect": {"unpatched": 1},
        "estimate_s": 600,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/guidespells1-20261210/evidence/fx.py", "worktrees/guidespells1-20261210/docs/tested.sha256",
                             "worktrees/combatfeel-20261210/docs/tested.sha256"],
    },
    "godcast": {
        "title": "godcast-20261210: windrush with no target blasts the whole room (a named target only that one; a bystander player stays), a godling's spells and powers cost no P.P.E. or I.S.P. and nothing resists them (windrush, mute), an ordinary caster still pays, no numbers in windrush text; error logs",
        "candidate": "worktrees/godcast-20261210",
        "script": "evidence/godcast_test.py",
        # 2026-12-10 (owner play report): compile check and installer offline test by Claude.
        "modes": [["unpatched", 9], ["candidate", 9]],
        "baseline_expect": {"unpatched": 3},
        "estimate_s": 360,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/godcast-20261210/evidence/fx.py", "worktrees/godcast-20261210/docs/tested.sha256"],
    },
    "windall": {
        "title": "windall-20261210: windrush with no target throws everyone in the room but the caster, a player not fighting included; a named target only that one; error logs",
        "candidate": "worktrees/windall-20261210",
        "script": "evidence/windall_test.py",
        # 2026-12-10 (owner): compile check and installer offline test by Claude.
        "modes": [["unpatched", 4], ["candidate", 4]],
        "baseline_expect": {"unpatched": 3},
        "estimate_s": 240,
        "mode_timeout": 600,
        "identity_sources": [TP, "worktrees/windall-20261210/evidence/fx.py", "worktrees/windall-20261210/docs/tested.sha256"],
    },
    "gameunit": {
        "title": "gameunit-20261210: the staged mud.sh starts the live game through the systemd user service aethermud.service only when the unit is installed for this mud.sh, enabled and linger is on, and takes the old setsid path in every other case (linger off, not enabled, another mud.sh, MUD_BASE or port overridden, inside the unit, MUD_NO_UNIT); unit file verifies; status names the cgroup. Stubs only, nothing starts",
        "candidate": "worktrees/gameunit-20261210",
        "script": "evidence/gameunit_test.py",
        # 2026-12-10 (owner order A): offline, stubs for systemctl, loginctl, setsid, ss and sleep; candidate only.
        "modes": [["candidate", 11]],
        "estimate_s": 30,
        "mode_timeout": 300,
        "identity_sources": ["worktrees/gameunit-20261210/mud.sh", "worktrees/gameunit-20261210/baseline/mud.sh",
                             "worktrees/gameunit-20261210/systemd/aethermud.service"],
    },
    "bonusskills": {
        "title": "bonusskills-20261201: C5 bonus skills (hunting, running, boxing, body building, athletics, wrestling, forced march) held without a percentage and shown as held; no bonus yet (placeholder); real removal; creation refuses a held one; controls; error logs",
        "candidate": "worktrees/bonusskills-20261201",
        "script": "evidence/bonusskills_test.py",
        "modes": [["unpatched", 8], ["candidate", 8]],
        "baseline_expect": {"unpatched": 4},
        "estimate_s": 360,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/bonusskills-20261201/evidence/fx.py",
                             "worktrees/bonusskills-20261201/docs/tested.sha256"],
    },
    "verbs": {
        "title": "verbs-20261201 + banner-20261202: attack aliases kill, exits lists the room exits, the help pages and login line no longer say the game recreates another MUD, the login banner has one description line; controls; error logs",
        "candidate": "worktrees/verbs-20261201",
        "script": "evidence/verbs_test.py",
        "modes": [["unpatched", 12], ["candidate", 12]],
        # 2026-12-02: V12 (banner-20261202) added; live has verbs-20261201 since release1201, so unpatched fails only V12.
        "baseline_expect": {"unpatched": 11},
        "estimate_s": 540,
        "mode_timeout": 900,
        "identity_sources": [TP, "worktrees/verbs-20261201/evidence/fx.py",
                             "worktrees/verbs-20261201/docs/tested.sha256",
                             "worktrees/banner-20261202/docs/tested.sha256"],
    },
    "cmdfix": {
        "title": "cmdfix-20261202: experience, xp, exp and wanted compile and answer (they never compiled on this driver); runtime traces; error logs",
        "candidate": "worktrees/cmdfix-20261202",
        "script": "evidence/cmdfix_test.py",
        "modes": [["unpatched", 6], ["candidate", 6]],
        # 2026-12-02: neither live file compiles, so the unpatched comparison fails all six.
        "baseline_expect": {"unpatched": 0},
        "estimate_s": 300,
        "mode_timeout": 600,
        "identity_sources": [TP, "worktrees/cmdfix-20261202/evidence/fx.py",
                             "worktrees/cmdfix-20261202/docs/tested.sha256"],
    },
    "fixes1201": {
        "title": "fixes-20261201: teleport, Moxim's rift shared for 30 s, 'enter rift' never boards a vehicle, 'skills' shows all categories, Ghostly Katana S.D.C. on S.D.C. (N3), Sword of Atlantis +3/+2 (N6), dead Praxis exits removed (W1); controls; error logs",
        "candidate": "worktrees/fixes-20261201",
        "script": "evidence/fixes_test.py",
        "modes": [["unpatched", 17], ["candidate", 17]],
        "baseline_expect": {"unpatched": 7},
        "estimate_s": 720,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/fixes-20261201/evidence/fx.py", "worktrees/fixes-20261201/evidence/pk.py"],
    },
    # probes-20261130 (owner order 2026-12-01): read-only probes of the live code, no overlay, no installer. A FAIL is a
    # finding (defect, gap or recollection difference), named in the result detail; nothing here changes the game.
    "helpall": {
        "title": "Help index probe: all 218 topics of the 2009 help index show a page",
        "candidate": "worktrees/probes-20261130",
        "script": "evidence/helpall_test.py",
        "modes": [["probe", 219]],
        "estimate_s": 900,
        "mode_timeout": 1500,
        "identity_sources": [TP, "worktrees/probes-20261130/evidence/fx.py", "worktrees/probes-20261130/evidence/pk.py"],
    },
    "worldwalk1": {
        "title": "World probe 1: every room in 13 areas loads, every exit leads to a room that loads, every exit has a way back",
        "candidate": "worktrees/probes-20261130",
        "script": "evidence/worldwalk1_test.py",
        "modes": [["probe", 40]],
        "estimate_s": 600,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/probes-20261130/evidence/fx.py", "worktrees/probes-20261130/evidence/pk.py"],
    },
    "worldwalk2": {
        "title": "World probe 2: Splynn pillar knock, black market stock and buy, predator armor, catacombs and katana, ocean rift and sword, Moxim cost, travel, shared and temporary rift",
        "candidate": "worktrees/probes-20261130",
        "script": "evidence/worldwalk2_test.py",
        "modes": [["probe", 11]],
        "estimate_s": 480,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/probes-20261130/evidence/fx.py", "worktrees/probes-20261130/evidence/pk.py"],
    },
    "worldwalk3": {
        "title": "World probe 3: Chi-Town and Praxis hydra lairs (blocked rock, windrush, pushed rock, treasure), Staff of Dominion stall menu and the stall command",
        "candidate": "worktrees/probes-20261130",
        "script": "evidence/worldwalk3_test.py",
        "modes": [["probe", 9]],
        "estimate_s": 540,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/probes-20261130/evidence/fx.py", "worktrees/probes-20261130/evidence/pk.py"],
    },
    "itemfx1": {
        "title": "Item probe 1: flame hilt charge and damage, armor talisman absorb, recharge and race refusal, Great Horned Dragon MDC pool",
        "candidate": "worktrees/probes-20261130",
        "script": "evidence/itemfx1_test.py",
        "modes": [["probe", 8]],
        "estimate_s": 480,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/probes-20261130/evidence/fx.py", "worktrees/probes-20261130/evidence/pk.py"],
    },
    "itemfx2": {
        "title": "Item probe 2: Ghostly Katana (MDC, armor bypass, S.D.C. recollection), Sword of Atlantis damage, strike and parry, obsidian blade, metamorphosis and armor",
        "candidate": "worktrees/probes-20261130",
        "script": "evidence/itemfx2_test.py",
        "modes": [["probe", 9]],
        "estimate_s": 480,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/probes-20261130/evidence/fx.py", "worktrees/probes-20261130/evidence/pk.py"],
    },
    "ansi": {
        "title": "Color probe: raw ANSI for exits, radio, OOC (and red-white recollection), score status, eq, power armor HUD, staff tell prefix",
        "candidate": "worktrees/probes-20261130",
        "script": "evidence/ansi_test.py",
        "modes": [["probe", 9]],
        "estimate_s": 420,
        "mode_timeout": 1200,
        "identity_sources": [TP, "worktrees/probes-20261130/evidence/fx.py", "worktrees/probes-20261130/evidence/pk.py"],
    },
    "grants1": {
        "title": "Package probe: all 66 OCC packages through setocc against occ.c and the grant lists, 8 race grants through creation, OCC skills missing from the skill table",
        "candidate": "worktrees/probes-20261130",
        "script": "evidence/grants1_test.py",
        "modes": [["probe", 77]],
        "estimate_s": 1200,
        "mode_timeout": 1800,
        "identity_sources": [TP, "worktrees/probes-20261130/evidence/fx.py", "worktrees/probes-20261130/evidence/pk.py", "worktrees/probes-20261130/evidence/probe_grants.c"],
    },
    "grants2": {
        "title": "Skill probe: every skill in the skill table granted at its start, listed by skills, improved by its per_level",
        "candidate": "worktrees/probes-20261130",
        "script": "evidence/grants2_test.py",
        "modes": [["probe", 157]],
        "estimate_s": 780,
        "mode_timeout": 1500,
        "identity_sources": [TP, "worktrees/probes-20261130/evidence/fx.py", "worktrees/probes-20261130/evidence/pk.py", "worktrees/probes-20261130/evidence/probe_skills.c"],
    },
    "spellcheck2": {
        "title": "Spell sweep 1 of 4: the remaining spells cast with no error at exactly their PPE cost (effect not judged)",
        "candidate": "worktrees/probes-20261130",
        "script": "evidence/castall_test.py",
        "modes": [["s1", 27]],
        "estimate_s": 660,
        "mode_timeout": 1500,
        "identity_sources": [TP, "worktrees/probes-20261130/evidence/fx.py", "worktrees/probes-20261130/evidence/pk.py"],
    },
    "spellcheck3": {
        "title": "Spell sweep 2 of 4: the remaining spells cast with no error at exactly their PPE cost (effect not judged)",
        "candidate": "worktrees/probes-20261130",
        "script": "evidence/castall_test.py",
        "modes": [["s2", 27]],
        "estimate_s": 660,
        "mode_timeout": 1500,
        "identity_sources": [TP, "worktrees/probes-20261130/evidence/fx.py", "worktrees/probes-20261130/evidence/pk.py"],
    },
    "spellcheck4": {
        "title": "Spell sweep 3 of 4: the remaining spells cast with no error at exactly their PPE cost (effect not judged)",
        "candidate": "worktrees/probes-20261130",
        "script": "evidence/castall_test.py",
        "modes": [["s3", 26]],
        "estimate_s": 660,
        "mode_timeout": 1500,
        "identity_sources": [TP, "worktrees/probes-20261130/evidence/fx.py", "worktrees/probes-20261130/evidence/pk.py"],
    },
    "spellcheck5": {
        "title": "Spell sweep 4 of 4: the remaining spells cast with no error at exactly their PPE cost (effect not judged)",
        "candidate": "worktrees/probes-20261130",
        "script": "evidence/castall_test.py",
        "modes": [["s4", 26]],
        "estimate_s": 660,
        "mode_timeout": 1500,
        "identity_sources": [TP, "worktrees/probes-20261130/evidence/fx.py", "worktrees/probes-20261130/evidence/pk.py"],
    },
    "psicheck2": {
        "title": "Psionic sweep: the remaining 35 powers used with no error at exactly their ISP cost (effect not judged)",
        "candidate": "worktrees/probes-20261130",
        "script": "evidence/castall_test.py",
        "modes": [["p1", 37]],
        "estimate_s": 780,
        "mode_timeout": 1500,
        "identity_sources": [TP, "worktrees/probes-20261130/evidence/fx.py", "worktrees/probes-20261130/evidence/pk.py"],
    },
}
ID_RE = re.compile(r"^suite-\d{8}-\d{6}-[0-9a-f]{6}$")
SECRET_RE = re.compile(r"\bfx[0-9a-f]{12}\b")       # the harness's per-run password
PLAN_RE = re.compile(r"^PLAN (\d+)$")
RESULT_RE = re.compile(r"^RESULT (PASS|FAIL) (.*?) :: ?(.*)$")
SUMMARY_RE = re.compile(r"^SUMMARY (\S+) (\d+) / (\d+)")
# Provenance: a harness that overlays candidate files prints one line per file it actually copied,
# hashed AFTER the copy, from the fixture copy itself: OVERLAY <batch> <lib-relative file> <sha256>
OVERLAY_RE = re.compile(r"^OVERLAY (\S+) (\S+) ([0-9a-f]{64})$")
TERMINAL = ("success", "assertion_failure", "setup_failure", "timeout", "cancelled")


def now(): return datetime.now(timezone.utc).isoformat(timespec="seconds")
def sha(p): return hashlib.sha256(Path(p).read_bytes()).hexdigest()
def out(obj): print(json.dumps(obj, indent=2)); sys.stdout.flush()


def die(msg, code=2):
    out({"error": msg}); sys.exit(code)


def script_of(s):
    """Harness path: <candidate>/<script>, or an explicit project-relative script_path."""
    return ROOT / s["script_path"] if "script_path" in s else ROOT / s["candidate"] / s["script"]


def suite_of(name):
    if name not in SUITES: die(f"unknown suite '{name}'")
    return SUITES[name]

def suite_refusal(s):
    if not script_of(s).is_file():
        return f"suite script missing: {script_of(s)}"
    if not s.get("configurable_paths"):
        return "legacy suite does not support the configured library and driver"
    return None


def all_run_dirs(suite_name=None):
    # Several suites can share one candidate folder (death and death-d09, the integ-* suites), so a run
    # belongs to the suite named in its own report.json, and a shared folder is listed only once.
    seen = {}
    for name, s in SUITES.items():
        if suite_name and name != suite_name: continue
        rd = ROOT / s["candidate"] / "run"
        if rd.is_dir():
            for d in rd.iterdir():
                if d.is_dir() and ID_RE.match(d.name) and (d / "report.json").exists(): seen[str(d)] = d
    dirs = list(seen.values())
    if suite_name:
        def run_suite_name(d):
            try: return json.loads((d / "report.json").read_text()).get("suite")
            except Exception: return None
        dirs = [d for d in dirs if run_suite_name(d) == suite_name]
    return sorted(dirs, key=lambda d: d.name, reverse=True)


def find_run(run_id):
    if not ID_RE.match(run_id or ""): die("bad run id")
    for s in SUITES.values():
        d = ROOT / s["candidate"] / "run" / run_id
        if (d / "report.json").exists(): return d
    die(f"no such run '{run_id}'")


def load(d): return json.loads((d / "report.json").read_text())


def save(d, rep):
    tmp = d / "report.json.tmp"
    tmp.write_text(json.dumps(rep, indent=2)); os.replace(tmp, d / "report.json")


def candidate_hashes(s):
    cand = ROOT / s["candidate"]
    h = {}
    manifest = cand / "docs/tested.sha256"
    if manifest.exists():
        for line in manifest.read_text().split("\n"):
            if line.strip():
                _, f = line.split(None, 1)
                p = cand / "lib" / f.strip()
                h[f.strip()] = sha(p) if p.exists() else "MISSING"
    else:
        for p in sorted((cand / "lib").rglob("*")):
            if p.is_file(): h[str(p.relative_to(cand / "lib"))] = sha(p)
    return h


def identity_sources(s):
    """Extra code a suite's run depends on besides its harness and candidate files: project-relative
    files, or "wt:<worktree>" = that worktree's docs/files.txt and every lib file it lists."""
    h = {}
    for src in s.get("identity_sources", []):
        if src.startswith("wt:"):
            wt = ROOT / "worktrees" / src[3:]
            ft = wt / "docs/files.txt"
            h[f"worktrees/{src[3:]}/docs/files.txt"] = sha(ft) if ft.is_file() else "MISSING"
            for f in [l.strip() for l in (ft.read_text().splitlines() if ft.is_file() else []) if l.strip()]:
                p = wt / "lib" / f
                h[f"worktrees/{src[3:]}/lib/{f}"] = sha(p) if p.is_file() else "MISSING"
        else:
            p = ROOT / src
            h[src] = sha(p) if p.is_file() else "MISSING"
    return h


def identity_of(script_sha, cand_hashes, sources):
    blob = json.dumps({"script": script_sha, "candidate": cand_hashes, "sources": sources}, sort_keys=True)
    return hashlib.sha256(blob.encode()).hexdigest()


def current_identity(s):
    return identity_of(sha(script_of(s)) if script_of(s).is_file() else "MISSING", candidate_hashes(s), identity_sources(s))


def run_qualifies(r, s, cur_identity, cur_core, cur_sources):
    """(True, how) when run r tested the code that is current now; otherwise (False, why)."""
    if r.get("identity"):
        return (True, "recorded code identity matches") if r["identity"] == cur_identity else \
               (False, "the code or harness changed after this run (recorded identity differs)")
    # Runs started before identities were recorded: the harness and candidate hashes recorded at start
    # must match exactly, and no extra identity source may have been modified after the run started.
    if identity_of(r.get("script_sha256", ""), r.get("candidate_hashes", {}), {}) != cur_core:
        return False, "the harness or candidate files changed after this run"
    try: started = datetime.fromisoformat(r["started"]).timestamp()
    except Exception: return False, "run has no valid start time"
    for src in cur_sources:
        p = ROOT / src
        if not p.is_file(): return False, f"identity source missing now: {src}"
        if p.stat().st_mtime >= started: return False, f"{src} was modified after this run started"
    return True, "harness and candidate hashes recorded at start match; other sources unchanged since (file times)"


def isolation_ok():
    try:
        r = subprocess.run(["unshare", "-rn", "bash", "-c", "ip link set lo up && ip -br addr"],
                           capture_output=True, text=True, timeout=20)
    except Exception as e:
        return False, f"unshare unavailable: {e}"
    lines = [l for l in r.stdout.strip().splitlines() if l.strip()]
    if r.returncode != 0: return False, (r.stderr or r.stdout).strip()[-300:]
    if len(lines) != 1 or not lines[0].startswith("lo"): return False, "namespace has interfaces besides lo"
    return True, "private network namespace (lo only)"


def write_summary(d, rep):
    L = [f"AetherMUD test report: {rep['suite']} ({rep['title']})",
         f"Run:        {rep['run_id']}",
         f"Status:     {rep['status'].upper()}  {rep.get('status_detail', '')}".rstrip(),
         f"Started:    {rep['started']}", f"Finished:   {rep.get('finished') or '-'}",
         f"Elapsed:    {rep.get('elapsed_s', 0)} s",
         f"Candidate:  {rep['candidate']}", f"Harness:    {rep['script']} sha256 {rep['script_sha256'][:16]}",
         f"Isolation:  {rep.get('isolation', '-')}", "Candidate files:"]
    L += [f"  {v[:16]}  {k}" for k, v in rep["candidate_hashes"].items()]
    for m in rep["modes"]:
        L.append("")
        L.append(f"== mode {m['mode']}: {m['status']}  passed {m['passed']}/{m['expected']}"
                 f"  failed {m['failed']}  exit {m['exit_code']}")
        for r in m["results"]:
            if not r["passed"]:
                L.append(f"  FAIL {r['name']}")
                L.append(f"       {r['detail']}")
        if m.get("note"): L.append(f"  NOTE {m['note']}")
    L.append("")
    L.append(f"Raw output: {d}/<mode>.out   JSON: {d}/report.json")
    (d / "summary.txt").write_text("\n".join(L) + "\n")


# ---------------------------------------------------------------- worker
class Worker:
    def __init__(self, d):
        self.d = d; self.rep = load(d); self.child = None; self.cancelled = False
        signal.signal(signal.SIGTERM, self.on_term)
        signal.signal(signal.SIGHUP, signal.SIG_IGN)

    def on_term(self, *_):
        self.cancelled = True
        self.kill_child()

    def sweep_group(self, pgid, marker):
        """After the mode ends, stop leftovers (e.g. an addr_server orphaned by a crashed harness)
        that are still in the mode's own process group AND name this run's fixture directory."""
        for p in Path("/proc").iterdir():
            if not p.name.isdigit(): continue
            try:
                if os.getpgid(int(p.name)) == pgid and marker in proc_cmdline(p.name):
                    os.kill(int(p.name), signal.SIGKILL)
            except (ProcessLookupError, PermissionError):
                pass

    def kill_child(self):
        # stoppath-20261209: SIGHUP, not SIGTERM. A fixture driver exits cleanly on SIGHUP (no core dump); SIGTERM makes
        # it run crash() inside a signal handler and abort. The harness (python) ends on SIGHUP as it did on SIGTERM.
        c = self.child
        if c and c.poll() is None:
            try: os.killpg(c.pid, signal.SIGHUP)
            except ProcessLookupError: pass
            for _ in range(20):
                if c.poll() is not None: break
                time.sleep(0.25)
            if c.poll() is None:
                try: os.killpg(c.pid, signal.SIGKILL)
                except ProcessLookupError: pass

    def run_mode(self, s, mode, expected):
        m = {"mode": mode, "expected": expected, "status": "running", "exit_code": None,
             "passed": 0, "failed": 0, "results": [], "summary_line": None, "out_file": f"{mode}.out"}
        self.rep["modes"].append(m); save(self.d, self.rep)
        # The FluffOS 2.9 config parser rejects lines over 120 characters (rc.c MAX_LINE_LENGTH), and
        # the fixture's mudos.cfg holds absolute paths, so the fixture is built in a SHORT per-run
        # directory and moved into the run directory when the mode ends.
        # One directory per run, created atomically with a random unique name (mkdtemp: O_EXCL
        # semantics, mode 0700), so two runs can never share or overwrite a fixture directory.
        if not getattr(self, "fx_run", None):
            (ROOT / ".fx").mkdir(exist_ok=True)
            self.fx_run = Path(tempfile.mkdtemp(prefix="", dir=str(ROOT / ".fx")))
        fx = self.fx_run / mode
        if len("mudlib directory : " + str(fx) + "/tpfix/lib") > 110:
            m["status"] = "setup_failure"; m["note"] = f"fixture path too long for the driver config: {fx}"
            save(self.d, self.rep); return m["status"]
        fx.mkdir()          # no exist_ok: refuses to reuse an existing directory
        self.rep["fixture_dir"] = str(fx)
        script = script_of(s)
        cmd = ["unshare", "-rn", "bash", "-c", 'ip link set lo up && exec python3 -I "$0" "$1" "$2"',
               str(script), str(fx), mode]
        f = open(self.d / f"{mode}.out", "w")
        self.child = subprocess.Popen(cmd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                                      stdin=subprocess.DEVNULL, start_new_session=True, text=True,
                                      errors="replace", cwd=str(ROOT / s["candidate"]))
        self.rep["child_pgid"] = self.child.pid; save(self.d, self.rep)

        def pump():
            for line in self.child.stdout:
                line = SECRET_RE.sub("<password>", line)
                f.write(line); f.flush()
                r = RESULT_RE.match(line.rstrip("\n"))
                if r:
                    dt = r.group(3)        # 2026-11-29: start and end kept (the failure list is at the start)
                    m["results"].append({"name": r.group(2), "passed": r.group(1) == "PASS",
                                         "detail": dt if len(dt) <= 2000 else dt[:1000] + " ... " + dt[-995:]})
                    m["passed"] = sum(x["passed"] for x in m["results"])
                    m["failed"] = len(m["results"]) - m["passed"]
                    save(self.d, self.rep)
                pl = PLAN_RE.match(line.strip())
                if pl and m["expected"] is None:
                    m["expected"] = int(pl.group(1)); save(self.d, self.rep)
                sm = SUMMARY_RE.match(line)
                if sm: m["summary_line"] = line.strip()
                ov = OVERLAY_RE.match(line.strip())
                if ov:
                    m.setdefault("overlays", []).append({"batch": ov.group(1), "file": ov.group(2), "sha256": ov.group(3)})
                    save(self.d, self.rep)
        t = threading.Thread(target=pump, daemon=True); t.start()
        deadline = time.time() + s["mode_timeout"]; timed_out = False
        while self.child.poll() is None:
            if self.cancelled: break
            if time.time() > deadline:
                timed_out = True; self.kill_child(); break
            time.sleep(0.5)
        self.kill_child()
        self.sweep_group(self.child.pid, str(fx))
        t.join(10); f.close()
        expected = m["expected"]
        m["exit_code"] = self.child.returncode
        try:
            (self.d / mode).mkdir()          # fails if the run dir already holds this mode
            (self.d / mode).rmdir()
            os.replace(fx, self.d / mode)
        except OSError as e:
            m["note"] = f"fixture left at {fx}: {e}"
        self.rep["fixture_dir"] = None
        self.rep["child_pgid"] = None
        if self.cancelled:
            m["status"] = "cancelled"
        elif timed_out:
            m["status"] = "timeout"; m["note"] = f"mode exceeded {s['mode_timeout']} s and was stopped"
        elif m["exit_code"] == 2 and not m["results"]:
            m["status"] = "setup_failure"; m["note"] = "harness refused to run (isolation check failed)"
        elif expected is None:
            m["status"] = "setup_failure"
            m["note"] = f"harness did not announce its assertion count (no PLAN line, exit {m['exit_code']}); see {mode}.out"
        elif not m["summary_line"] or len(m["results"]) < expected:
            m["status"] = "setup_failure"
            m["note"] = (f"incomplete: {len(m['results'])} of {expected} assertions reported"
                         f"{'' if m['summary_line'] else ', no SUMMARY line'} (exit {m['exit_code']}); see {mode}.out")
        elif m["failed"] or len(m["results"]) != expected:
            m["status"] = "assertion_failure"
        else:
            m["status"] = "success"
        save(self.d, self.rep)
        return m["status"]

    def run(self):
        s = SUITES[self.rep["suite"]]
        t0 = time.time()
        ok, why = isolation_ok()
        self.rep["isolation"] = why
        final = "setup_failure"
        if ok:
            final = "success"
            for mode, expected in s["modes"]:
                st = self.run_mode(s, mode, expected)
                if st != "success":
                    final = st
                    if st in ("cancelled", "timeout", "setup_failure"): break
        else:
            self.rep["status_detail"] = "isolation unavailable; nothing was run"
        if self.cancelled: final = "cancelled"
        self.rep["status"] = final
        self.rep["finished"] = now(); self.rep["elapsed_s"] = int(time.time() - t0)
        self.rep["exit_status"] = 0 if final == "success" else 3
        self.rep["worker_pid"] = None
        if getattr(self, "fx_run", None):
            try: self.fx_run.rmdir()        # only if empty; a fixture that could not be moved is kept
            except OSError: pass
        save(self.d, self.rep); write_summary(self.d, self.rep)
        # Report delivery comes strictly after the final result is saved, so it can never change the
        # verdict; a delivery problem is only logged (runner.log) and Studio retries it later.
        try: print("report delivery:", json.dumps(deliver_run(self.d)), flush=True)
        except BaseException as e: print("report delivery failed:", str(e)[:300], flush=True)


# ---------------------------------------------------------------- commands
def cmd_start(name, exclusive=False):
    import fcntl
    s = suite_of(name)
    cand = ROOT / s["candidate"]
    reason = suite_refusal(s)
    if reason:
        die(f"REFUSED: {reason}", 3)
    ok, why = isolation_ok()
    if not ok:
        die(f"REFUSED: network isolation unavailable: {why}", 3)
    (ROOT / ".fx").mkdir(exist_ok=True)
    lock = open(ROOT / ".fx" / "start.lock", "w")
    fcntl.flock(lock, fcntl.LOCK_EX)          # held until this process exits: one start at a time
    for d in all_run_dirs(None if exclusive else name):
        r = load(d)
        if r["status"] == "running" and pid_is_worker(r.get("worker_pid"), d.name):
            out({"error": f"suite '{r['suite']}' is already running as {d.name}", "active_run": d.name,
                 "active_suite": r["suite"], "active_started": r["started"]}); sys.exit(3)
    run_id = "suite-" + datetime.now(timezone.utc).strftime("%Y%m%d-%H%M%S") + "-" + secrets.token_hex(3)
    d = cand / "run" / run_id
    d.mkdir(parents=True)
    ch = candidate_hashes(s); srcs = identity_sources(s)
    rep = {"runner_version": RUNNER_VERSION, "suite": name, "title": s["title"], "run_id": run_id,
           "run_dir": str(d), "candidate": s["candidate"], "script": s["script"],
           "script_sha256": sha(script_of(s)), "suite_version": sha(script_of(s))[:12],
           "candidate_hashes": ch, "identity_sources": srcs,
           "identity": identity_of(sha(script_of(s)), ch, srcs), "started": now(), "finished": None,
           "elapsed_s": 0, "status": "running", "exit_status": None, "modes": [],
           "worker_pid": None, "child_pgid": None}
    save(d, rep)
    p = subprocess.Popen([sys.executable, "-I", str(Path(__file__).resolve()), "_worker", run_id],
                         stdin=subprocess.DEVNULL, stdout=open(d / "runner.log", "w"),
                         stderr=subprocess.STDOUT, start_new_session=True, close_fds=True)
    rep["worker_pid"] = p.pid; save(d, rep)
    out({"run_id": run_id, "run_dir": str(d), "status": "running"})


def proc_cmdline(pid):
    try: return Path(f"/proc/{int(pid)}/cmdline").read_bytes().replace(b"\0", b" ").decode(errors="replace")
    except Exception: return ""


def pid_is_worker(pid, run_id):
    return bool(pid) and "_worker" in proc_cmdline(pid) and run_id in proc_cmdline(pid)


def refresh(d):
    """A run whose worker vanished (machine reboot, kill) is reported, not left 'running'."""
    r = load(d)
    if r["status"] == "running" and not pid_is_worker(r.get("worker_pid"), d.name):
        time.sleep(1); r = load(d)
        if r["status"] == "running":
            r["status"] = "setup_failure"; r["status_detail"] = "runner process disappeared before finishing"
            r["finished"] = now(); r["exit_status"] = 3; save(d, r); write_summary(d, r)
    if r["status"] == "running":
        r["elapsed_s"] = int(time.time() - datetime.fromisoformat(r["started"]).timestamp())
    return r


BASELINE_MODES = ("unpatched", "baseline")
PHASE_MARKS = (("SUMMARY ", "cleanup"), ("RESULT ", "assertions"), ("=== Creating", "chargen"),
               ("chargen ", "chargen"))


def verdict(r):
    if r["status"] == "running": return "running"
    gate = [m for m in r["modes"] if m["mode"] not in BASELINE_MODES]
    declared = [m for m, _ in SUITES.get(r["suite"], {}).get("modes", []) if m not in BASELINE_MODES]
    bad = [m["status"] for m in r["modes"] if m["status"] in ("setup_failure", "timeout", "cancelled")]
    if r["status"] == "cancelled": return "cancelled"
    if bad: return bad[0]
    if len(gate) < len(declared): return "incomplete"
    if any(m["status"] == "assertion_failure" for m in gate): return "failed"
    if gate and all(m["status"] == "success" for m in gate): return "passed"
    return "incomplete"


def baseline_info(r):
    exp = SUITES.get(r["suite"], {}).get("baseline_expect", {})
    rows = []
    for m in r["modes"]:
        if m["mode"] not in BASELINE_MODES: continue
        e = exp.get(m["mode"])
        rows.append({"mode": m["mode"], "status": m["status"], "passed": m["passed"], "expected": m["expected"],
                     "expected_pass": e, "matches": None if e is None else m["passed"] == e})
    return rows


def live_info(d, r):
    mode = r["modes"][-1]["mode"] if r["modes"] else None
    info = {"mode": mode, "phase": "starting", "last_output_at": None, "quiet_s": None,
            "last_event": "", "output_bytes": 0, "worker_alive": pid_is_worker(r.get("worker_pid"), d.name),
            "runner_time": now()}
    if not mode: return info
    p = d / f"{mode}.out"
    if not p.exists(): return info
    st = p.stat(); info["output_bytes"] = st.st_size
    info["last_output_at"] = datetime.fromtimestamp(st.st_mtime, timezone.utc).isoformat(timespec="seconds")
    info["quiet_s"] = max(0, int(time.time() - st.st_mtime))
    lines = redact(p.read_text(errors="replace"), {}).splitlines()
    meaningful = [l.strip() for l in lines if l.strip()]
    if meaningful:
        info["phase"] = "setup"
        info["last_event"] = meaningful[-1][-240:]
    seen = {ph for l in meaningful for mark, ph in PHASE_MARKS if l.startswith(mark)}
    if "cleanup" in seen: info["phase"] = "cleanup"
    elif "assertions" in seen: info["phase"] = "assertions"
    elif "chargen" in seen:
        # creation is over once its last "chargen <name> ..." result line is followed by other output
        last_c = max(i for i, l in enumerate(meaningful) if l.startswith("=== Creating") or l.startswith("chargen "))
        done = meaningful[last_c].startswith("chargen ") and last_c < len(meaningful) - 1
        info["phase"] = "loading" if done else "chargen"
    if r["status"] != "running": info["phase"] = "finished"
    else:
        # The worker enforces mode_timeout per mode only. No total runtime is enforced, so report how far
        # past the sum of the per-mode limits (plus 5 minutes) a run is; never change its status here.
        s = SUITES.get(r["suite"], {})
        bound = sum(s.get("mode_timeout", 0) for _ in s.get("modes", [])) + 300
        el = int(time.time() - datetime.fromisoformat(r["started"]).timestamp())
        info["bound_s"] = bound; info["overdue_s"] = max(0, el - bound)
    return info


def _pretty(v, ind="", depth=0):
    """A Python value from a RESULT detail as plain lines: one key or item per line, nested items indented."""
    if depth > 6: return ind + repr(v)
    if isinstance(v, dict):
        if not v: return ind + "(none)"
        out = []
        for k, x in v.items():
            if isinstance(x, (dict, list, tuple)) and x: out.append(f"{ind}{k}:\n" + _pretty(x, ind + "    ", depth + 1))
            else: out.append(f"{ind}{k}: " + _pretty(x, "", depth + 1).replace("\n", "\n" + ind + "    "))
        return "\n".join(out)
    if isinstance(v, (list, tuple)):
        if not v: return ind + "(none)"
        return "\n".join(ind + "- " + _pretty(x, ind + "  ", depth + 1).lstrip() for x in v)
    return "\n".join(ind + l for l in str(v).rstrip("\n").split("\n"))


def detail_text(s):
    """2026-11-29: the RESULT detail as readable plain text. Harnesses print repr(str(d)), often of a tuple or
    dict; that is unquoted and laid out one item per line. Text that is not a literal (or was cut) is kept as it
    is, with escaped newlines shown as lines. ast.literal_eval never runs code."""
    import ast
    s = (s or "").strip()
    for _ in range(2):
        if len(s) > 4000: break
        try: v = ast.literal_eval(s)
        except (ValueError, SyntaxError, MemoryError, RecursionError, TypeError): break
        if isinstance(v, str): s = v.strip(); continue
        if isinstance(v, (list, tuple, dict)): return _pretty(v)
        return str(v)
    if s[:1] in "'\"" and s[-1:] == s[:1]: s = s[1:-1]
    return s.replace("\\n", "\n").replace("\\'", "'").replace('\\"', '"')


def with_detail_text(r):
    """Status output adds detail_text next to every check's detail (report.json itself is unchanged)."""
    return r | {"modes": [m | {"results": [x | {"detail_text": detail_text(x.get("detail", ""))} for x in m.get("results", [])]}
                          for m in r.get("modes", [])]}


def decorated(d):
    r = refresh(d)
    return with_detail_text(r) | {"verdict": verdict(r), "baseline": baseline_info(r), "live": live_info(d, r)}


def active_runs():
    return [decorated(d) for d in all_run_dirs() if load(d)["status"] == "running"
            and refresh(d)["status"] == "running"]


def cmd_cancel(run_id):
    d = find_run(run_id); r = load(d)
    if r["status"] != "running": out({"run_id": run_id, "status": r["status"], "note": "not running"}); return
    killed = []
    wp = r.get("worker_pid")
    if pid_is_worker(wp, run_id):
        os.kill(int(wp), signal.SIGTERM); killed.append(f"worker {wp}")
    cp = r.get("child_pgid"); fxd = r.get("fixture_dir")
    # The mode child leads its own process group; its command line names this run's fixture directory.
    if cp and fxd and fxd in proc_cmdline(cp):
        time.sleep(3)
        if fxd in proc_cmdline(cp):
            try: os.killpg(int(cp), signal.SIGKILL); killed.append(f"process group {cp}")
            except ProcessLookupError: pass
    for _ in range(40):
        if load(d)["status"] != "running": break
        time.sleep(0.5)
    r = refresh(d)
    if r["status"] == "running" or r["status"] == "setup_failure" and "disappeared" in r.get("status_detail", ""):
        r["status"] = "cancelled"; r["finished"] = now(); r["exit_status"] = 3; save(d, r); write_summary(d, r)
    out({"run_id": run_id, "status": r["status"], "stopped": killed})


RUNLIST = Path(__file__).resolve().parent / "runlist.json"
RUNLIST_KEYS = ("change", "why", "duration", "pass_means", "send_back", "blocking")


REQ_ID_RE = re.compile(r"^[a-z0-9][a-z0-9\-]{0,60}$")


def load_batch():
    """runlist.json "batch": the ids of the requests the owner is asked to run now (Studio's Ready to Test
    page). Absent: every current request is in the batch. Requests outside it stay available as
    prerequisites and as recorded evidence; they are never shown or started without the owner's approval."""
    try: raw = json.loads(RUNLIST.read_text())
    except Exception: return None
    b = raw.get("batch") if isinstance(raw, dict) else None
    return [str(x) for x in b if isinstance(x, str)] if isinstance(b, list) else None


def load_requests():
    """runlist.json: version 2 is {"version": 2, "requests": [...]}; the old format is a plain list of
    entries keyed by suite (read as current requests whose id is the suite name)."""
    try: raw = json.loads(RUNLIST.read_text())
    except Exception: raw = []
    items = raw.get("requests", []) if isinstance(raw, dict) else raw if isinstance(raw, list) else []
    out_, seen = [], set()
    for it in items:
        if not isinstance(it, dict): continue
        rid = str(it.get("id") or it.get("suite") or "")
        if not REQ_ID_RE.match(rid) or rid in seen: continue
        seen.add(rid)
        out_.append(it | {"id": rid})
    return out_


def suite_runs(name):
    return [(d, refresh(d)) for d in all_run_dirs(name)]


def request_states():
    """Each request with its state. Order of evaluation: an active run (running), a qualifying pass
    (passed), Claude's hold (blocked), prerequisites, the latest run on the current code (failed or
    needs_review), otherwise ready. Superseded requests are reported as such and never queued."""
    reqs = load_requests()
    by_id = {q["id"]: q for q in reqs}
    batch = load_batch()
    rows, cache = {}, {}

    def suite_info(name):
        if name in cache: return cache[name]
        s = SUITES[name]
        cur_core = identity_of(sha(script_of(s)) if script_of(s).is_file() else "MISSING", candidate_hashes(s), {})
        srcs = identity_sources(s)
        cur = identity_of(sha(script_of(s)) if script_of(s).is_file() else "MISSING", candidate_hashes(s), srcs)
        cache[name] = (s, cur, cur_core, srcs, suite_runs(name))
        return cache[name]

    def brief(r): return {"run_id": r["run_id"], "verdict": verdict(r), "status": r["status"], "started": r["started"],
                          "modes": [f"{m['mode']} {m['passed']}/{m['expected']}" for m in r["modes"]]}

    def state_of(q, depth=0):
        rid = q["id"]
        if rid in rows: return rows[rid]
        name = q.get("suite")
        row = {"id": rid, "suite": name, "title": str(q.get("title") or (SUITES.get(name, {}).get("title", name))),
               "name": str(q.get("name") or q.get("title") or name), "summary": str(q.get("summary") or q.get("reason") or ""),
               "in_batch": (q.get("status", "current") != "superseded") and (batch is None or rid in batch),
               "reason": str(q.get("reason") or q.get("why") or ""), "current": q.get("status", "current") != "superseded",
               "superseded_by": str(q.get("superseded_by", "")), "requires": [x for x in q.get("requires", []) if isinstance(x, str)],
               "prerequisites": str(q.get("prerequisites", "")), "candidate": str(q.get("candidate", SUITES.get(name, {}).get("candidate", ""))),
               "duration": str(q.get("duration", "")), "estimate_s": SUITES.get(name, {}).get("estimate_s"),
               "details": {k: str(q.get(k, "")) for k in RUNLIST_KEYS}, "hold": str(q.get("hold", "")),
               "not_before": str(q.get("not_before", "")), "manual": bool(q.get("manual")), "state": "ready", "state_detail": "", "run_now": False,
               "active_run": None, "satisfied_by": None, "latest_run": None, "identity": None, "waiting_on": []}
        rows[rid] = row
        if name not in SUITES:
            row.update(state="blocked", state_detail=f"suite '{name}' is not registered in the runner"); return row
        s, cur, cur_core, srcs, runs = suite_info(name)
        row["identity"] = cur[:16]; row["suite_title"] = s["title"]
        if not row["current"]:
            row.update(state="superseded", state_detail="superseded" + (f" by {row['superseded_by']}" if row["superseded_by"] else "")); return row
        try: nb = datetime.fromisoformat(row["not_before"]).timestamp() if row["not_before"] else None
        except ValueError: nb = None
        counted = []
        for d, r in runs:
            st = datetime.fromisoformat(r["started"]).timestamp()
            if nb is not None and st < nb: continue
            counted.append((d, r))
        active = [r for _, r in runs if r["status"] == "running"]
        if row["latest_run"] is None and runs: row["latest_run"] = brief(runs[0][1])
        if active:
            row.update(state="running", active_run=brief(active[0]), state_detail=f"run {active[0]['run_id']} is in progress")
            return row
        reason = suite_refusal(s)
        if reason:
            row.update(state="blocked", state_detail="REFUSED: " + reason)
            return row
        latest_cur = None
        for _, r in counted:
            ok, how = run_qualifies(r, s, cur, cur_core, srcs.keys())
            if ok and latest_cur is None: latest_cur = r
            if ok and verdict(r) == "passed":
                row.update(state="passed", satisfied_by=brief(r) | {"how": how},
                           state_detail=f"passed in run {r['run_id']} on the current code; not rerun")
                return row
        if row["hold"]:
            row.update(state="blocked", state_detail=row["hold"]); return row
        for p in row["requires"]:
            pq = by_id.get(p)
            if pq is None:
                row.update(state="blocked", state_detail=f"prerequisite request '{p}' does not exist"); return row
            ps = state_of(pq, depth + 1) if depth < 10 else {"state": "blocked", "title": p}
            if ps["state"] == "passed": continue
            if ps["state"] in ("ready", "running", "waiting"):
                row["waiting_on"].append(p); continue
            row.update(state="blocked", state_detail=f"needs '{ps['title']}' to pass first (it is {ps['state'].replace('_', ' ')})"); return row
        if row["waiting_on"]:
            names = ", ".join(by_id[p].get("title") or p for p in row["waiting_on"])
            row.update(state="waiting", run_now=True, state_detail=f"runs after {names} passes")
            return row
        if latest_cur is not None:
            v = verdict(latest_cur)
            if v == "failed":
                row.update(state="failed", latest_run=brief(latest_cur),
                           state_detail=f"run {latest_cur['run_id']} failed on the current code; needs a fix before rerunning"); return row
            if v in ("setup_failure", "timeout", "incomplete"):
                row.update(state="needs_review", latest_run=brief(latest_cur),
                           state_detail=f"run {latest_cur['run_id']} ended as {v.replace('_', ' ')} (no gameplay verdict); Claude reviews it first"); return row
        row.update(state="ready", run_now=True, state_detail="ready to run" if not runs else "no passing run on the current code")
        return row

    for q in reqs: state_of(q)
    return [rows[q["id"]] for q in reqs]


def runlist():
    """Tests the owner is asked to run (maintained by Claude in runlist.json), each with its latest run.
    Kept for Studio 0.8.0 and older: only CURRENT requests, in the original row format."""
    items = [q for q in load_requests() if q.get("status", "current") != "superseded"]
    ids = {q["id"]: q.get("suite") for q in items}
    rows = []
    for it in items:
        name = it.get("suite")
        if name not in SUITES: continue            # only registered suites; nothing else can be run
        row = {"suite": name, "title": SUITES[name]["title"]} | {k: str(it.get(k, "")) for k in RUNLIST_KEYS}
        row["requires"] = [ids.get(x, x) for x in it.get("requires", []) if ids.get(x, x) in SUITES]
        row["estimate_s"] = SUITES[name].get("estimate_s")
        last = all_run_dirs(name)[:1]
        if last:
            r = refresh(last[0])
            row["last_run"] = {"run_id": r["run_id"], "status": r["status"], "started": r["started"],
                               "verdict": verdict(r),
                               "modes": [f"{m['mode']} {m['passed']}/{m['expected']}" for m in r["modes"]]}
        rows.append(row)
    return rows


def final_overlays(m):
    """One entry per overlaid file: the last OVERLAY line for it (lines are printed in copy order, each
    hashed from the fixture right after its copy, so a later copy of the same file replaced the earlier)."""
    last = {}
    for o in m.get("overlays") or []: last[o["file"]] = o
    return sorted(last.values(), key=lambda o: o["file"])


def provenance_lines(r):
    """Which candidate code each mode loaded. Only OVERLAY lines printed by the harness during THIS run
    count as proof; the runner's candidate_hashes are taken from the worktree when the run started."""
    L = ["## Tested files"]
    for m in r["modes"]:
        ovs = m.get("overlays") or []
        if ovs:
            L.append(f"Mode {m['mode']}: {len(ovs)} overlaid file(s), hashed by the harness after copying:")
            for batch in dict.fromkeys(o["batch"] for o in ovs):
                L.append(f"  {batch}")
                L += [f"    {o['sha256'][:16]}  {o['file']}" for o in ovs if o["batch"] == batch]
        elif m["mode"] in BASELINE_MODES:
            L.append(f"Mode {m['mode']}: copy of the live library, no overlay recorded.")
        else:
            L.append(f"Mode {m['mode']}: overlay provenance NOT recorded by this run's harness.")
        final = final_overlays(m)
        if ovs and len(final) < len(ovs):
            L.append(f"  Final version of each file in mode {m['mode']} (the LAST recorded overlay of that file; "
                     f"{len(ovs) - len(final)} earlier cop{'y was' if len(ovs) - len(final) == 1 else 'ies were'} overwritten):")
            L += [f"    {o['sha256'][:16]}  {o['file']}  from {o['batch']}" for o in final]
    L.append("Runner hashes taken from the candidate worktree when the run started (not proof of what a mode loaded):")
    L += [f"  {v[:16]}  {k}" for k, v in r.get("candidate_hashes", {}).items()]
    return L


def handoff_text(d):
    """Plain-text report for review: what changed, the result per mode, every failure, and a drafted prompt."""
    r = refresh(d)
    item = next((x for x in runlist() if x["suite"] == r["suite"]), {})
    L = [f"# Test handoff: suite {r['suite']} ({r['title']})", "",
         f"Run: {r['run_id']}   Status: {r['status'].upper()}   Started: {r['started']}   Elapsed: {r.get('elapsed_s', 0)} s",
         f"Candidate: {r['candidate']}"]
    L += [""] + provenance_lines(r)
    if r.get("status_detail"): L.append(f"Detail: {r['status_detail']}")
    if item:
        L += ["", f"Change: {item['change']}", f"Why: {item['why']}", f"A pass means: {item['pass_means']}"]
    fails = []
    for m in r["modes"]:
        L += ["", f"## Mode {m['mode']}: {m['status']}, {m['passed']}/{m['expected']} passed, {m['failed']} failed"]
        for x in m["results"]:
            L.append(f"  {'PASS' if x['passed'] else 'FAIL'} {x['name']}")
            if not x["passed"]:
                L.append(f"       {x['detail']}"); fails.append(f"{m['mode']}: {x['name']}")
        if m.get("note"): L.append(f"  NOTE {m['note']}")
        p = d / f"{m['mode']}.out"
        setup = [l for l in (p.read_text(errors="replace").splitlines() if p.exists() else [])
                 if l.startswith("SETUP FAILURE") or l.startswith("Traceback")]
        if setup: L += [f"  SETUP {l}" for l in setup[:5]]
    L += ["", "## Prompt (paste to the assistant)", "",
          f"Results of suite '{r['suite']}' run {r['run_id']} are above (status {r['status']}).",
          "Report briefly: pass or fail against the expectation stated above; which assertions matter;",
          "whether any failure is a setup or harness failure rather than a gameplay result; any real code",
          "defect with file and line; the next bounded change, if any. Do not start or poll any suite.",
          "Failures: " + ("; ".join(fails) if fails else "none")]
    return redact("\n".join(L) + "\n", {})


# Export Review Bundle: an explicit allowlist, relative to the run directory. Nothing else is ever read.
ART_FILE_CAP = 400_000          # bytes kept per file (the tail; the full size and sha256 are reported)
ART_TOTAL_CAP = 12_000_000      # bytes of content in one answer
ART_ERRORS_MAX = 40             # files taken from one fixture's log/errors/
ART_FIXED = ("report.json", "summary.txt", "runner.log")
ART_FIXTURE = ("bin/driver.out", "lib/log/runtime", "lib/log/crashes")


def artifacts(d):
    r = refresh(d)
    if r["status"] == "running": die("run is still active; export only finished runs", 3)
    root = d.resolve()
    modes = list(dict.fromkeys([m["mode"] for m in r["modes"]] + [m for m, _ in SUITES.get(r["suite"], {}).get("modes", [])]))
    want = [(n, d / n) for n in ART_FIXED] + [(f"{m}.out", d / f"{m}.out") for m in modes]
    for m in modes:
        md = d / m
        fx = sorted(p for p in md.iterdir() if p.is_dir() and not p.is_symlink()) if md.is_dir() else []
        if not fx:
            want += [(f"{m}/<fixture>/{f}", None) for f in ART_FIXTURE]
        for f in fx:
            want += [(f"{m}/{f.name}/{x}", f / x) for x in ART_FIXTURE]
            ed = f / "lib/log/errors"
            errs = sorted(p for p in ed.rglob("*") if p.is_file() and not p.is_symlink()) if ed.is_dir() else []
            want += [(f"{m}/{f.name}/lib/log/errors/{p.relative_to(ed)}", p) for p in errs[:ART_ERRORS_MAX]]
    cand = ROOT / r.get("candidate", "")
    for x in ("docs/tested.sha256", "docs/files.txt"):
        want.append((f"worktree/{x}", cand / x))
    files, missing, total = [], [], 0
    for name, p in want:
        if p is None or not p.is_file() or p.is_symlink():
            missing.append(name); continue
        rp = p.resolve()
        base = (ROOT / "worktrees").resolve() if name.startswith("worktree/") else root
        if base not in rp.parents: missing.append(name); continue
        raw = rp.read_bytes(); size = len(raw)
        keep = raw[-ART_FILE_CAP:] if size > ART_FILE_CAP else raw
        if total + len(keep) > ART_TOTAL_CAP:
            files.append({"name": name, "size": size, "sha256": hashlib.sha256(raw).hexdigest(), "omitted": "total export size limit"}); continue
        total += len(keep)
        rc = {}
        txt = redact(keep.decode("utf-8", errors="replace"), rc); n = sum(rc.values())
        files.append({"name": name, "size": size, "sha256": hashlib.sha256(raw).hexdigest(),
                      "truncated_to_tail": size > ART_FILE_CAP, "runner_redactions": n, "runner_redaction_rules": rc, "content": txt})
    rep = json.loads(redact(json.dumps(decorated(d)), {}))     # placeholders hold no quotes: stays valid JSON
    return {"run_id": r["run_id"], "suite": r["suite"], "report": rep, "verdict": rep.get("verdict"),
            "declared_modes": [m for m, _ in SUITES.get(r["suite"], {}).get("modes", [])],
            "files": files, "missing": missing, "file_cap": ART_FILE_CAP,
            "note": "Allowlist only: run reports, mode output, runner.log, fixture driver.out, log/runtime, log/crashes, "
                    "log/errors/, and the candidate worktree's current tested.sha256 and files.txt (current, not proof of what the run loaded)."}


# ---------------------------------------------------------------- report delivery (test-reports/)
REPORT_ROOT = ROOT / "test-reports"
# 2: private save, mail, account and SSH paths are replaced by placeholders (2026-11-23). Reports saved
# under an older policy are regenerated from the run's own files on the next delivery.
REDACTION_POLICY = 2
QUEUE_ID_RE = re.compile(r"^q-\d{8}-\d{6}-[0-9a-f]{6}$")
SAFE_NAME_RE = re.compile(r"^[A-Za-z0-9._\-]+(/[A-Za-z0-9._\-]+)*$")
QUEUE_STATES = ("queued", "starting", "running", "passed", "failed", "setup failure", "timeout", "cancelled",
                "incomplete", "blocked", "could not start")
# The same narrow rules as Studio's Core/ReviewBundle.cs Redactor: credentials and personal contact data
# only; paths, file names, line numbers, assertion text and error messages are evidence and stay.
_P = r"[A-Za-z0-9_.\-/]*"          # any path prefix (absolute lib path, quote-free)
_T = r"(?:/[A-Za-z0-9_.\-]+)*"     # any path tail (the user name and file)
REDACT_RULES = (
    # Private paths: replaced by stable placeholders that keep no user name, account or file name.
    # (The fixture driver names player objects after their save file, e.g. /secure/save/users/m/mdb.)
    ("player save path", re.compile(_P + r"/secure/save/users" + _T + "|" + _P + r"/save/players" + _T), "[player-save-path]"),
    ("mail path", re.compile(_P + r"/secure/save/(?:postal|mail)" + _T), "[mail-path]"),
    ("account save path", re.compile(_P + r"/secure/save/accounts?" + _T), "[account-save-path]"),
    ("other save path", re.compile(_P + r"/secure/save" + _T), "[save-path]"),
    ("ssh path", re.compile(_P + r"/\.ssh" + _T), "[ssh-path]"),
    ("harness fixture password", re.compile(r"\bfx[0-9a-f]{12}\b"), "<password>"),
    ("private key block", re.compile(r"-----BEGIN [A-Z ]*PRIVATE KEY-----[\s\S]*?-----END [A-Z ]*PRIVATE KEY-----"), "<private key removed>"),
    ("ssh public key", re.compile(r"\b(ssh-(?:rsa|ed25519|dss)|ecdsa-sha2-[a-z0-9]+) AAAA[0-9A-Za-z+/=]{20,}"), r"\1 <key removed>"),
    ("password assignment", re.compile(r"(?i)\b(password|passwd|passphrase|pwd)(\s*[:=]\s*)(?!<)[^\s'\",;)]+"), r"\1\2<password>"),
    ("bearer/api token", re.compile(r"(?i)\b(bearer|token|api[_-]?key)(\s*[:=]?\s+|\s*[:=]\s*)[A-Za-z0-9._\-]{16,}"), r"\1\2<token>"),
    ("email address", re.compile(r"\b[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}\b"), "<email>"),
    ("non-loopback IPv4 address", re.compile(r"\b(?!127\.)(?!0\.0\.0\.0\b)(?:25[0-5]|2[0-4]\d|1?\d?\d)(?:\.(?:25[0-5]|2[0-4]\d|1?\d?\d)){3}\b"), "<ip>"),
)


class ReportError(Exception): pass


def redact(text, counts):
    for rule, rx, rep in REDACT_RULES:
        text, n = rx.subn(rep, text)
        if n: counts[rule] = counts.get(rule, 0) + n
    return text


def report_root():
    """The fixed report root. Refused when it (or ROOT) is a symlink or resolves anywhere else."""
    r = REPORT_ROOT
    if r.is_symlink(): raise ReportError(f"{r} is a symlink; refused")
    r.mkdir(mode=0o750, exist_ok=True)
    if r.is_symlink() or not r.is_dir() or r.resolve() != ROOT.resolve() / "test-reports":
        raise ReportError(f"{r} is not a plain directory inside the project; refused")
    return r


def real_dir(base, *parts):
    """A plain directory below base (created if missing). No symlinks, no '..', one name per part."""
    p = base
    for part in parts:
        if not part or part in (".", "..") or "/" in part or "\0" in part: raise ReportError(f"bad path part {part!r}")
        p = p / part
        if p.is_symlink(): raise ReportError(f"{p} is a symlink; refused")
        p.mkdir(mode=0o750, exist_ok=True)
        if not p.is_dir() or p.is_symlink(): raise ReportError(f"{p} is not a directory")
    return p


def write_new(path, text):
    """Creates a NEW file (never follows a symlink, never replaces an existing file)."""
    fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o640)
    with os.fdopen(fd, "w", encoding="utf-8") as f: f.write(text)


class report_lock:
    def __enter__(self):
        import fcntl
        root = report_root()
        fd = os.open(root / ".lock", os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o640)
        fcntl.flock(fd, fcntl.LOCK_EX); self.fd = fd; return root
    def __exit__(self, *_): os.close(self.fd)


def rel(p): return str(p.relative_to(ROOT))


TASK_WORD = {"passed": "PASSED", "failed": "FAILED", "setup_failure": "COULD NOT RUN: setup problem, no pass or fail",
             "timeout": "COULD NOT RUN: time limit, no pass or fail", "cancelled": "STOPPED with Stop Now, no pass or fail",
             "incomplete": "INCOMPLETE, no pass or fail"}


def task_of(suite):
    """The current Run List request for a suite (id and plain name); the suite name when there is none."""
    for q in load_requests():
        if q.get("suite") == suite and q.get("status", "current") == "current" and REQ_ID_RE.match(q["id"]):
            return q["id"], q.get("name") or q.get("title") or suite
    return (suite if REQ_ID_RE.match(suite) else "unnamed"), suite


def task_text(r):
    """One task result as plain text: verdict, each mode, every check, then each failure on its own block."""
    v = verdict(r); tid, tname = task_of(r["suite"])
    L = [f"Task: {tname}", f"Result: {TASK_WORD.get(v, v.upper())}",
         f"Run: {r['run_id']}   suite {r['suite']}   started {r.get('started')}   finished {r.get('finished') or '-'}",
         f"Candidate: {r.get('candidate')}   harness {r.get('script')}", ""]
    if r.get("status_detail"): L += [f"Note: {r['status_detail']}", ""]
    ms = sorted(r.get("modes", []), key=lambda m: m["mode"] in BASELINE_MODES)
    for m in ms:
        cmp_ = m["mode"] in BASELINE_MODES
        L.append(f"{'Comparison' if cmp_ else 'Test'} mode {m['mode']}: {m['status']}, {m['passed']} of {m['expected']} checks passed"
                 + (" (comparison with the old code; it never decides the result)" if cmp_ else "") + (f". {m['note']}" if m.get("note") else ""))
        for x in m.get("results", []): L.append(f"  {'PASS' if x['passed'] else 'FAIL'}  {x['name']}")
        L.append("")
    fails = [(m, x) for m in ms for x in m.get("results", []) if not x["passed"]]
    if fails:
        L.append("Failures, one block each:")
        for m, x in fails:
            L += ["", "-" * 72, f"FAIL [{m['mode']}{', comparison' if m['mode'] in BASELINE_MODES else ''}] {x['name']}", ""]
            L += ["    " + l for l in detail_text(x.get("detail", "")).split("\n")]
        L.append("")
    L.append(f"Full review report: test-reports/runs/{r['run_id']}/handoff.txt")
    return "\n".join(L) + "\n"


def write_task_file(root, r):
    """2026-11-29: test-reports/tasks/<task id>/<run id>.txt (written once) and LATEST.txt (replaced), plain
    text, same redaction as every report. Returns the run file's path."""
    tid, _ = task_of(r["suite"])
    tdir = real_dir(root, "tasks", tid)
    text = redact(task_text(r), {})
    f = tdir / f"{r['run_id']}.txt"
    if f.is_symlink(): raise ReportError(f"{f} is a symlink; refused")
    if not f.exists(): write_new(f, text)
    tmp = tdir / f".tmp-{secrets.token_hex(4)}"
    write_new(tmp, text)
    latest = tdir / "LATEST.txt"
    if latest.exists() and not latest.is_file() and not latest.is_symlink(): os.unlink(tmp); raise ReportError(f"{latest} is not a file")
    os.replace(tmp, latest)              # replaces the name itself, never writes through a symlink
    return str(f)


def deliver_run(d):
    """Saves the review report of one FINISHED run once, assembled on Fedora from the run's own files:
    handoff.txt (deterministic), manifest.txt/.json (included, missing, truncated, omitted, redacted),
    files/<allowlisted artifact>. Never reruns anything and never changes the run's verdict."""
    r = refresh(d)
    rid = r["run_id"]
    if r["status"] == "running":
        return {"run_id": rid, "state": "pending", "detail": "the run is still active; its report is saved when it ends"}
    with report_lock() as root:
        runs = real_dir(root, "runs")
        final = runs / rid
        if final.is_symlink(): raise ReportError(f"{final} is a symlink; refused")
        old = None
        if final.exists():
            if not (final / "manifest.json").is_file():
                raise ReportError(f"{final} exists without a manifest; left untouched")
            try: om = json.loads((final / "manifest.json").read_text())
            except ValueError: om = {}
            if int(om.get("redaction_policy") or 1) >= REDACTION_POLICY:
                try: tp_ = write_task_file(root, r)
                except (ReportError, OSError) as e: tp_ = "not written: " + str(e)[:200]
                return {"run_id": rid, "state": "saved", "already": True, "path": str(final), "verdict": verdict(r), "task_file": tp_}
            old = om          # saved under an older redaction policy: regenerated below (the run's own files are untouched)
        a = artifacts(d)
        tmp = Path(tempfile.mkdtemp(prefix=".tmp-", dir=runs))
        try:
            counts_all, inc, lines = {}, [], []
            c = {}; write_new(tmp / "handoff.txt", redact(handoff_text(d), c))
            if c: counts_all["handoff.txt"] = c
            for f in a["files"]:
                name = f["name"]
                if not SAFE_NAME_RE.match(name) or ".." in name.split("/"):
                    inc.append({"name": name, "omitted": "unsafe file name", "size": f["size"], "sha256": f["sha256"]}); continue
                if f.get("omitted") or f.get("content") is None:
                    inc.append({"name": name, "omitted": f.get("omitted") or "no content", "size": f["size"], "sha256": f["sha256"]}); continue
                c = dict(f.get("runner_redaction_rules") or {})
                if not c and f.get("runner_redactions"): c["harness fixture password (runner)"] = f["runner_redactions"]
                rc2 = {}
                text = redact(f["content"], rc2)       # a second pass (the runner's artifacts are already redacted)
                for k, v in rc2.items(): c[k] = c.get(k, 0) + v
                parts = ("files/" + name).split("/")
                write_new(real_dir(tmp, *parts[:-1]) / parts[-1], text)
                if c: counts_all["files/" + name] = c
                inc.append({"name": name, "entry": "files/" + name, "size": f["size"], "sha256": f["sha256"],
                            "truncated_to_tail": f.get("truncated_to_tail", False), "redactions": c})
            rep = a["report"]
            rev = int((old or {}).get("report_revision") or (1 if old else 0)) + 1
            man = {"redaction_policy": REDACTION_POLICY, "report_revision": rev,
                   "revision_note": (f"revision {rev}: regenerated from the run's own files under redaction policy {REDACTION_POLICY} "
                                     "(private save, mail, account and SSH paths replaced by placeholders); the earlier copy was replaced")
                                    if old else "", "run_id": rid, "suite": r["suite"], "title": r.get("title", ""), "status": r["status"], "verdict": a["verdict"],
                   "candidate": r.get("candidate"), "script": r.get("script"), "script_sha256": r.get("script_sha256"),
                   "identity": r.get("identity"), "started": r.get("started"), "finished": r.get("finished"),
                   "runner_version": RUNNER_VERSION, "declared_modes": a["declared_modes"],
                   "modes": [{"mode": m["mode"], "kind": "comparison" if m["mode"] in BASELINE_MODES else "candidate",
                              "status": m["status"], "passed": m["passed"], "expected": m["expected"], "note": m.get("note", ""),
                              "overlay_provenance_recorded": bool(m.get("overlays")),
                              "final_overlays": final_overlays(m)} for m in rep["modes"]],
                   "baseline": rep.get("baseline", []), "included": inc, "missing": a["missing"], "redactions": counts_all,
                   "file_cap": a["file_cap"], "note": a["note"],
                   "excluded": "Never collected: player and account saves, mail, daemon saves, the game library, whole fixture "
                               "directories, connection profiles, SSH keys or known_hosts, and anything outside the allowlist."}
            write_new(tmp / "manifest.json", json.dumps(man, indent=2, sort_keys=True))
            L = [f"Review report of run {rid} (suite {r['suite']}: {r.get('title', '')})   report revision {rev}, redaction policy {REDACTION_POLICY}",
                 f"Saved on Fedora at {final}", f"Status {r['status']}, verdict {a['verdict']}. Assembled from the run's own files; nothing was rerun.",
                 man["excluded"], "", "Modes:"]
            for m in man["modes"]:
                L.append(f"  {'Comparison' if m['kind'] == 'comparison' else 'Candidate'} mode {m['mode']}: {m['status']}, {m['passed']}/{m['expected']} passed")
            L += ["", "Included (files/):"]
            for x in inc:
                if "omitted" in x: L.append(f"  OMITTED {x['name']}: {x['omitted']} (size {x['size']}, sha256 {x['sha256']})")
                else:
                    L.append(f"  {x['name']}  size {x['size']}  sha256 {x['sha256']}" + ("  TRUNCATED: last part only" if x["truncated_to_tail"] else "") +
                             ("  redacted: " + ", ".join(f"{k} x{v}" for k, v in x["redactions"].items()) if x["redactions"] else ""))
            L.append("Missing allowlisted artifacts: " + ("none" if not a["missing"] else ""))
            L += [f"  {x}" for x in a["missing"]]
            L.append("Redactions: " + ("none" if not counts_all else ""))
            L += [f"  {e}: " + ", ".join(f"{k} x{v}" for k, v in cc.items()) for e, cc in counts_all.items()]
            write_new(tmp / "manifest.txt", "\n".join(L) + "\n")
            if old: (tmp / "manifest.txt").write_text((tmp / "manifest.txt").read_text() + man["revision_note"] + "\n")
            os.chmod(tmp, 0o750)
            if old:
                # swap: the older copy (derived from the same run files, which stay authoritative) is replaced
                aside = runs / f".replaced-{rid}-{secrets.token_hex(4)}"
                os.rename(final, aside); os.rename(tmp, final)
                import shutil
                if aside.parent == runs and aside.name.startswith(".replaced-suite-"): shutil.rmtree(aside)
            else:
                os.rename(tmp, final)          # atomic; fails if another writer got there first
        except BaseException:
            import shutil
            shutil.rmtree(tmp, ignore_errors=True)
            raise
        try: tp_ = write_task_file(root, r)     # a task file problem never fails the delivery or the verdict
        except (ReportError, OSError) as e: tp_ = "not written: " + str(e)[:200]
    return {"run_id": rid, "state": "saved", "already": False, "path": str(final), "verdict": a["verdict"],
            "revision": rev, "regenerated": bool(old), "task_file": tp_}


STATE_WORD = {"passed": "PASSED", "failed": "CANDIDATE ASSERTION FAILURE", "setup_failure": "SETUP FAILURE (no gameplay verdict)",
              "timeout": "TIMEOUT (no gameplay verdict)", "cancelled": "CANCELLED", "incomplete": "INCOMPLETE (no verdict)",
              "running": "UNFINISHED: still running when this report was saved"}


def run_block(d, r, saved):
    """The part of a combined report for one run: verdict, every candidate failure with its detail,
    comparison modes kept apart, setup notes, final overlaid files and the per-run report folder."""
    v = verdict(r)
    L = [f"Run {r['run_id']}: {STATE_WORD.get(v, v.upper())}",
         f"  Candidate: {r.get('candidate')}   harness {r.get('script')} {str(r.get('script_sha256', ''))[:12]}   started {r.get('started')}   finished {r.get('finished') or '-'}"]
    if r.get("status_detail"): L.append(f"  Detail: {r['status_detail']}")
    for m in r["modes"]:
        cmp_ = m["mode"] in BASELINE_MODES
        line = f"  {'Comparison' if cmp_ else 'Candidate'} mode {m['mode']}: {m['status']}, {m['passed']}/{m['expected']} passed"
        if cmp_:
            b = next((x for x in baseline_info(r) if x["mode"] == m["mode"]), None)
            if b and b["expected_pass"] is not None:
                line += (" (NOT comparable: the mode did not finish)" if m["status"] in ("setup_failure", "timeout", "cancelled", "running")
                         else f" (expected {b['expected_pass']} for the old behavior: {'as expected' if b['matches'] else 'DIFFERS'})")
            else: line += " (no fixed expectation; never decides the verdict)"
        L.append(line)
        if m["status"] in ("setup_failure", "timeout"): L.append(f"    {m['status'].upper().replace('_', ' ')} (not a gameplay result): {m.get('note', '')}")
        elif m.get("note"): L.append(f"    note: {m['note']}")
        if not cmp_:
            for x in m["results"]:
                if not x["passed"]: L += [f"    FAIL {x['name']}", f"         {x['detail']}"]
        p = d / f"{m['mode']}.out"
        setup = [l for l in (p.read_text(errors="replace").splitlines() if p.exists() else [])
                 if l.startswith("SETUP FAILURE") or l.startswith("Traceback")]
        L += [f"    output: {l[:300]}" for l in setup[:5]]
        fin = final_overlays(m)
        if fin:
            L.append(f"    files loaded (last recorded overlay of each file, {len(fin)}): " +
                     ", ".join(f"{o['file']} {o['sha256'][:12]} ({o['batch']})" for o in fin))
        elif not cmp_ and m["status"] != "running":
            L.append("    overlay provenance NOT recorded by this run's harness")
    L.append(f"  Full report: {saved}" if saved else "  Full report: not saved yet")
    return L


def deliver_queue(payload):
    """Saves a combined report of one Studio queue: every queued/requested item and its final or
    unfinished state. Run facts come from the runner's own reports; Studio's state is used only for
    items that never got a run. Identical content is saved once; a changed report becomes a new revision."""
    if not isinstance(payload, dict): raise ReportError("payload must be a JSON object")
    qid = str(payload.get("queue_id", ""))
    if not QUEUE_ID_RE.match(qid): raise ReportError("bad queue id")
    event = str(payload.get("event", "manual"))
    if event not in ("finished", "stopped", "manual", "progress"): raise ReportError("bad event")
    client = re.sub(r"[^A-Za-z0-9 ._\-]", "", str(payload.get("client", "")))[:60]
    items = payload.get("items")
    if not isinstance(items, list) or not items or len(items) > 60: raise ReportError("items must be a list of 1 to 60 entries")
    reqs = {q["id"]: q for q in load_requests()}
    clean = []
    for it in items:
        if not isinstance(it, dict): raise ReportError("bad item")
        suite, run, state = str(it.get("suite", "")), it.get("run_id"), str(it.get("state", ""))
        rq = str(it.get("request_id") or "")
        if suite not in SUITES: raise ReportError(f"unknown suite {suite!r}")
        if run is not None and not ID_RE.match(str(run)): raise ReportError("bad run id")
        if state not in QUEUE_STATES: raise ReportError(f"bad state {state!r}")
        if rq and not REQ_ID_RE.match(rq): raise ReportError("bad request id")
        note = re.sub(r"[^\x20-\x7e]", " ", str(it.get("note", "")))[:300]
        clean.append({"request_id": rq, "suite": suite, "run_id": run, "state": state, "note": note})
    # Which items count for the current requests: per request (an item without a request id belongs to the
    # current request of its suite), only the newest run. Earlier runs of the same request are history:
    # still listed with their evidence, never counted. A run that started before the queue was created
    # (an older result Studio carried over) is history too when a newer run of the same request is present.
    cur_req = {}
    for q in reqs.values():
        if q.get("status", "current") == "current" and q.get("suite") in SUITES: cur_req.setdefault(q["suite"], q["id"])
    def started_of(run):
        for s in SUITES.values():
            f = ROOT / s["candidate"] / "run" / str(run) / "report.json"
            if f.is_file():
                try: return str(json.loads(f.read_text()).get("started") or "")
                except Exception: return ""
        return ""
    for it in clean:
        it["key"] = it["request_id"] or cur_req.get(it["suite"]) or ("suite:" + it["suite"])
        it["started"] = started_of(it["run_id"]) if it["run_id"] else ""
    newest = {}
    for i, it in enumerate(clean):
        if it["run_id"]:
            k = it["key"]
            if k not in newest or it["started"] >= clean[newest[k]]["started"]: newest[k] = i
    for i, it in enumerate(clean):
        it["counted"] = (not it["run_id"] and not any(x["run_id"] and x["key"] == it["key"] for x in clean)) or newest.get(it["key"]) == i
        it["replaced_by"] = None if it["counted"] or not it["run_id"] else clean[newest[it["key"]]]["run_id"]
    L = [f"# Combined test report: queue {qid} ({event})", "",
         "Facts come from the runner's saved reports on Fedora. Comparison (unpatched/baseline) modes never count as",
         "candidate failures. SETUP FAILURE, TIMEOUT and unfinished runs establish no gameplay verdict.", ""]
    summary, saved_runs, attempts = [], [], []
    blocks = []
    for n, it in enumerate(clean, 1):
        rq = reqs.get(it["key"], {})
        title = str(rq.get("title") or SUITES[it["suite"]]["title"])
        B = [f"## {n}. {title}" + ("" if it["counted"] else "   [HISTORY: not counted]"),
             f"Request {it['request_id'] or ('(none; current request ' + it['key'] + ')' if it['key'] in reqs else '(none)')}   suite {it['suite']}"]
        if not it["counted"]:
            B.append(f"Earlier attempt: replaced by run {it['replaced_by']} of the same request. Kept as history with its evidence; "
                     "it does not count toward the current requests.")
        summ = summary if it["counted"] else []
        if it["run_id"]:
            d = None
            for s in SUITES.values():
                c = ROOT / s["candidate"] / "run" / it["run_id"]
                if (c / "report.json").exists(): d = c; break
            if d is None:
                B.append(f"Run {it['run_id']}: NOT FOUND on Fedora"); summ.append((title, "run not found"))
                attempts.append((n, it, "run not found")); blocks.append(B); continue
            r = refresh(d)
            if r["suite"] != it["suite"]: raise ReportError(f"run {it['run_id']} belongs to suite {r['suite']}, not {it['suite']}")
            path = None
            if r["status"] != "running":
                try:
                    res = deliver_run(d); path = res.get("path"); saved_runs.append(it["run_id"])
                except Exception as e:
                    B.append(f"Per-run report could not be saved: {str(e)[:200]} (the run's result is unaffected)")
            B += run_block(d, r, rel(Path(path)) if path else None)
            word = STATE_WORD.get(verdict(r), verdict(r)).split(" (")[0].split(":")[0]
            summ.append((title, word)); attempts.append((n, it, word))
        else:
            B.append(f"No run: {it['state'].upper()}" + (f" ({it['note']})" if it["note"] else ""))
            summ.append((title, f"not run ({it['state']})")); attempts.append((n, it, f"not run ({it['state']})"))
        blocks.append(B)
    passed = sum(1 for _, s in summary if s == "PASSED")
    hist = [a for a in attempts if not a[1]["counted"]]
    L.append(f"Overall (current requests, newest run of each): {passed} of {len(summary)} passed." +
             ("" if passed == len(summary) else " NOT all requested tests passed."))
    L += [f"  {s:<28} {t}" for t, s in summary] + [""]
    L.append(f"Queue attempts, in order ({len(attempts)}" + (f", {len(hist)} earlier attempt(s) kept as history and not counted" if hist else "") + "):")
    L += [f"  {n}. {it['run_id'] or '(no run)':<30} {it['suite']:<12} {w}" + ("" if it["counted"] else f"   HISTORY, replaced by {it['replaced_by']}")
          for n, it, w in attempts] + [""]
    for B in blocks: L += B + [""]
    L += ["## Next message (paste to the assistant)",
          f"The combined results of Studio queue {qid} are above. For each test report briefly: pass or fail of the candidate",
          "against its stated expectation; which assertions matter; whether a failure is a setup or harness failure rather",
          "than gameplay; any real code defect with file and line; blocked or unfinished tests and what they need; the next",
          "bounded change. Do not start or poll any suite."]
    c = {}
    text = redact("\n".join(L) + "\n", c)
    digest = hashlib.sha256(text.encode()).hexdigest()
    with report_lock() as root:
        qdir = real_dir(root, "queues", qid)
        revs = sorted(p for p in qdir.iterdir() if p.is_dir() and not p.is_symlink() and re.match(r"^rev-\d{2,3}$", p.name))
        if revs:
            last = revs[-1] / "combined.txt"
            if last.is_file() and not last.is_symlink() and hashlib.sha256(last.read_bytes()).hexdigest() == digest:
                return {"queue_id": qid, "state": "saved", "already": True, "path": str(last), "folder": str(revs[-1]), "runs_saved": saved_runs}
        nxt = (int(revs[-1].name[4:]) + 1) if revs else 1
        if nxt > 999: raise ReportError("too many revisions of one queue report")
        tmp = Path(tempfile.mkdtemp(prefix=".tmp-", dir=qdir))
        try:
            write_new(tmp / "combined.txt", text)
            meta = {"queue_id": qid, "rev": nxt, "event": event, "saved_utc": now(), "sha256": digest,
                    "items": [{k: v for k, v in x.items() if k != "started"} for x in clean],
                    "runs": [x["run_id"] for x in clean if x["run_id"]],
                    "counted_runs": [x["run_id"] for x in clean if x["run_id"] and x["counted"]],
                    "history_runs": [x["run_id"] for x in clean if x["run_id"] and not x["counted"]],
                    "overall": f"{passed} of {len(summary)} passed",
                    "redactions": c}
            write_new(tmp / "combined.json", json.dumps(meta, indent=2, sort_keys=True))
            # 1.8.3 (owner rule 2026-11-30: results reach Fedora with no manual step): each run's raw mode logs and
            # the game error logs its fixture wrote (fixtures start with empty logs, so all of it is from the run),
            # through the same allowlist and redaction as the per-run reports, plus manifest.json.
            run_facts, files_out = [], []
            for x in clean:
                if not x["run_id"]: continue
                d = None
                for sv in SUITES.values():
                    c2 = ROOT / sv["candidate"] / "run" / x["run_id"]
                    if (c2 / "report.json").exists(): d = c2; break
                if d is None: continue
                r2 = refresh(d)
                run_facts.append({"run_id": x["run_id"], "suite": r2.get("suite"), "request_id": x["request_id"], "counted": x["counted"],
                                  "status": r2.get("status"), "verdict": verdict(r2), "started": r2.get("started"), "finished": r2.get("finished"),
                                  "elapsed_s": r2.get("elapsed_s"), "script_sha256": r2.get("script_sha256"), "identity": r2.get("identity"),
                                  "candidate_hashes": r2.get("candidate_hashes"),
                                  "modes": [{"mode": m.get("mode"), "status": m.get("status"), "passed": m.get("passed"), "expected": m.get("expected")}
                                            for m in r2.get("modes", [])],
                                  "baseline": [{"mode": b.get("mode"), "passed": b.get("passed"), "expected_pass": b.get("expected_pass"),
                                                "matches": b.get("matches")} for b in baseline_info(r2)]})
                if r2.get("status") == "running": continue
                a = artifacts(d)
                rd = tmp / "runs" / x["run_id"]
                for f in a["files"]:
                    name = str(f.get("name", ""))
                    if f.get("content") is None or not SAFE_NAME_RE.match(name) or ".." in name.split("/"): continue
                    if not (re.match(r"^[a-z0-9_\-]+\.out$", name) or "/lib/log/errors/" in name): continue
                    dest = rd / ("errors/" + name if "/lib/log/errors/" in name else name)
                    dest.parent.mkdir(parents=True, exist_ok=True, mode=0o750)
                    rc3 = {}; lt = redact(f["content"], rc3)
                    write_new(dest, lt)
                    files_out.append({"path": str(dest.relative_to(tmp)), "size": len(lt.encode()),
                                      "sha256": hashlib.sha256(lt.encode()).hexdigest(), "truncated": bool(f.get("truncated_to_tail"))})
            files_out = [{"path": "combined.txt", "size": (tmp / "combined.txt").stat().st_size,
                          "sha256": digest, "truncated": False},
                         {"path": "combined.json", "size": (tmp / "combined.json").stat().st_size,
                          "sha256": hashlib.sha256((tmp / "combined.json").read_bytes()).hexdigest(), "truncated": False}] + files_out
            manifest = {"queue_id": qid, "rev": nxt, "event": event, "saved_utc": meta["saved_utc"], "client": client,
                        "runner_version": RUNNER_VERSION, "runner_sha256": hashlib.sha256(Path(__file__).read_bytes()).hexdigest(),
                        "overall": meta["overall"], "runs": run_facts, "files": files_out,
                        "folder": str(qdir / f"rev-{nxt:02d}")}
            write_new(tmp / "manifest.json", json.dumps(manifest, indent=2, sort_keys=True))
            os.chmod(tmp, 0o750)
            final = qdir / f"rev-{nxt:02d}"
            os.rename(tmp, final)
        except BaseException:
            import shutil
            shutil.rmtree(tmp, ignore_errors=True)
            raise
        path = final / "combined.txt"
        latest = {"queue_id": qid, "rev": nxt, "path": str(path), "folder": str(final), "saved_utc": meta["saved_utc"], "overall": meta["overall"], "sha256": digest}
        replace_file(root / "latest.json", json.dumps(latest, indent=2))
        replace_file(qdir / "latest.json", json.dumps(latest, indent=2))
        replace_file(root / "LATEST.txt", f"Latest combined report: {path}\nSaved {meta['saved_utc']}. Earlier reports: index.txt\n\n" + text)
        idx = []
        ip = root / "index.json"
        if ip.is_file() and not ip.is_symlink():
            try: idx = json.loads(ip.read_text())
            except Exception: idx = []
        idx = [latest] + [x for x in idx if isinstance(x, dict)]
        replace_file(ip, json.dumps(idx, indent=2))
        replace_file(root / "index.txt", "Combined reports, newest first (per-run reports: runs/<run id>/)\n" +
                     "".join(f"{x.get('saved_utc')}  {x.get('overall'):<16}  {x.get('path')}\n" for x in idx))
    return {"queue_id": qid, "state": "saved", "already": False, "path": str(path), "folder": str(final), "rev": nxt, "runs_saved": saved_runs}


def replace_file(path, text):
    """Replaces one of the root's own pointer files (latest.json, LATEST.txt, index.*) atomically."""
    if path.is_symlink(): raise ReportError(f"{path} is a symlink; refused")
    tmp = path.with_name(path.name + f".tmp-{secrets.token_hex(4)}")
    write_new(tmp, text); os.replace(tmp, path)


def latest_report():
    root = report_root()
    lp = root / "latest.json"
    if not lp.is_file() or lp.is_symlink(): return {"state": "none", "detail": "no combined report has been saved yet"}
    j = json.loads(lp.read_text())
    p = Path(str(j.get("path", "")))
    if p.is_symlink() or not p.is_file() or root.resolve() not in p.resolve().parents:
        return {"state": "error", "detail": "latest.json points outside the report root or to a missing file"}
    return j | {"state": "saved", "text": p.read_text(errors="replace")}


def main(a):
    if not a: print(__doc__); sys.exit(2)
    if a[0] == "runlist" and len(a) == 1: out(runlist()); return
    if a[0] == "requests" and len(a) == 1: out(request_states()); return
    if a[0] == "latest-report" and len(a) == 1:
        try: out(latest_report())
        except ReportError as e: out({"state": "error", "detail": str(e)})
        return
    if a[0] == "deliver" and len(a) == 2:
        d = find_run(a[1])
        try: out(deliver_run(d))
        except (ReportError, OSError) as e: out({"run_id": a[1], "state": "failed", "detail": str(e)[:300]}); sys.exit(3)
        return
    if a[0] == "deliver-queue" and len(a) == 1:
        raw = sys.stdin.read(400_001)
        try:
            if len(raw) > 400_000: raise ReportError("queue payload too large")
            out(deliver_queue(json.loads(raw)))
        except (ReportError, OSError, ValueError) as e: out({"state": "failed", "detail": str(e)[:300]}); sys.exit(3)
        return
    if a[0] == "handoff" and len(a) == 2: sys.stdout.write(handoff_text(find_run(a[1]))); return
    if a[0] == "artifacts" and len(a) == 2: out(artifacts(find_run(a[1]))); return
    c = a[0]
    if c == "_worker":
        d = find_run(a[1]); w = Worker(d)
        try: w.run()
        except Exception as e:
            r = load(d); r["status"] = "setup_failure"; r["status_detail"] = f"runner error: {e}"[:300]
            r["finished"] = now(); r["exit_status"] = 3; save(d, r); write_summary(d, r)
        return
    if c == "suites":
        out([{"id": k, "title": v["title"], "candidate": v["candidate"], "modes": [m for m, _ in v["modes"]],
              "estimate_s": v.get("estimate_s"), "baseline_expect": v.get("baseline_expect", {})}
             for k, v in SUITES.items()]); return
    if c == "start" and len(a) == 2: return cmd_start(a[1])
    if c == "start-exclusive" and len(a) == 2: return cmd_start(a[1], exclusive=True)
    if c == "status" and len(a) == 2: out(decorated(find_run(a[1]))); return
    if c == "active" and len(a) == 1: out(active_runs()); return
    if c == "tail" and len(a) in (2, 3):
        d = find_run(a[1]); r = load(d); n = min(int(a[2]) if len(a) == 3 and a[2].isdigit() else 60, 400)
        mode = r["modes"][-1]["mode"] if r["modes"] else None
        p = d / f"{mode}.out" if mode else None
        txt = redact(p.read_text(errors="replace"), {}) if p and p.exists() else ""
        sys.stdout.write("\n".join(txt.splitlines()[-n:]) + ("\n" if txt else "")); return
    if c == "wait" and len(a) in (2, 3):
        d = find_run(a[1]); end = time.time() + min(int(a[2]) if len(a) == 3 else 1800, 3600)
        while refresh(d)["status"] == "running" and time.time() < end: time.sleep(2)
        r = refresh(d); out(r); sys.exit(0 if r["status"] == "success" else 3)
    if c == "cancel" and len(a) == 2: return cmd_cancel(a[1])
    if c == "list":
        name = a[1] if len(a) > 1 and a[1] in SUITES else None
        lim = int(a[-1]) if len(a) > 1 and a[-1].isdigit() else 30
        rows = []
        for d in all_run_dirs(name)[:lim]:
            r = refresh(d)
            rows.append({k: r.get(k) for k in ("run_id", "suite", "status", "started", "finished", "elapsed_s")} |
                        {"verdict": verdict(r)} |
                        {"passed": sum(m["passed"] for m in r["modes"]),
                         "expected": sum(m["expected"] or 0 for m in r["modes"])})
        out(rows); return
    if c == "log" and len(a) == 3:
        d = find_run(a[1])
        if a[2] not in [m for m, _ in SUITES[load(d)["suite"]]["modes"]]: die("unknown mode")
        p = d / f"{a[2]}.out"
        sys.stdout.write(redact(p.read_text(errors="replace"), {}) if p.exists() else ""); return
    if c == "summary" and len(a) == 2:
        d = find_run(a[1]); r = refresh(d)
        if not (d / "summary.txt").exists() or r["status"] == "running": write_summary(d, r)
        sys.stdout.write(redact((d / "summary.txt").read_text(), {})); return
    print(__doc__); sys.exit(2)


if __name__ == "__main__":
    main(sys.argv[1:])
