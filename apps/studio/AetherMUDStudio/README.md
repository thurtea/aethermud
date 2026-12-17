# AetherMUD Studio

AetherMUD Studio is a separate, staging-only LPC MUD content editor inspired by the Chopper TerminalGUI workflow. It does not modify the active mudlib or the bundled driver.

## Prototype scope

The first slice supports conventional `inherit ROOM;` files such as Splynn's `splynn_entry.c`:

1. Browse Splynn room files from the configured source lib.
2. Parse literal `set_short`, `set_long`, simple `set_exits`, literal room properties, and direct `clone_object` spawns.
3. Edit short description, long description, and simple exits in a Terminal.Gui interface.
4. Generate LPC by replacing only those three calls in the original source, preserving unsupported functions and other source text.
5. Show a source/generated diff.
6. Statistically validate references and stage generated LPC under `AetherMUDStudio/staging/lib/`.
7. Optionally create a disposable driver sandbox, preload the staged room, and collect driver logs.

`Parsed partially` means the tool found editable room data but detected custom behavior such as dynamic exits or `init()` actions. `Not supported yet` means the object cannot be safely generated as a room draft.

## Run

```bash
cd /home/thurtea/servers/am/AetherMUDStudio
dotnet run --project src/AetherMUDStudio.Terminal
```

Headless static validation:

```bash
dotnet run --project src/AetherMUDStudio.Terminal -- --check --room \
  ../nightmare3_fluffos_v2/lib/domains/Praxis/areas/splynn/splynn_entry.c
```

Stage generated LPC:

```bash
dotnet run --project src/AetherMUDStudio.Terminal -- --check --stage --room \
  ../nightmare3_fluffos_v2/lib/domains/Praxis/areas/splynn/splynn_entry.c
```

Driver validation is explicit because it copies the configured source lib into a disposable sandbox before launching the configured driver:

```bash
dotnet run --project src/AetherMUDStudio.Terminal -- --check --stage --validate-driver --room \
  ../nightmare3_fluffos_v2/lib/domains/Praxis/areas/splynn/splynn_entry.c
```

The sandbox is created under `/tmp/aethermud-studio/<id>/` so its paths stay inside the 120-character config line limit of the 2.9 driver. The copy excludes `secure/save/users/`, `secure/save/postal/`, and all files under `log/` (the log directory tree is recreated empty). The copied configuration uses ports `21222` and `21299`, `/daemon/intermud` is commented out in the copied preload list, and the staged rooms are appended to it. The run waits up to 60 seconds, reports an early driver exit with its output, captures logs, and deletes the sandbox. The live lib and configuration are only read; by default they are the copy source and the config template, so pass `--lib` and `--config` to validate against an isolated lib instead.

## Path policy

- **Read boundary:** `--room`, area loading, and staging resolve paths with a realpath-style walk and refuse anything outside the configured `--lib` root, including `..` escapes, absolute paths elsewhere, and symlinks whose target leaves that root. The check runs before file contents are opened. Area loading also skips directory symlinks.
- **Write boundary:** generated LPC is written only under `--staging`/`lib/`. A staging path whose real target leaves that root is refused before the write.
- **Symlinks:** containment uses the resolved target, not the lexical path. A symlink planted inside `--lib` or the staging tree that points outside is refused. This is not a claim about time-of-check races after the check returns.
- **"Read-only mudlib"** means both: the tool does not write into the source lib, and allowed source reads are limited to that configured root.

## Splynn area graph

The room index now loads every `.c` file below `domains/Praxis/areas/splynn/` without aborting on non-room or partially supported LPC. Each entry reports its parse state, literal and dynamic exits, parsed NPC spawns, parsed examine items, and graph diagnostics.

The terminal UI shows:

- a room list with parse state, NPC/item count, exit count, validation-error count, and changed marker;
- an ASCII graph with literal in-area, valid outside-area, missing, and dynamic exit markers;
- cross-room warnings for one-way literal exits;
- one action to stage only changed room documents;
- batch driver validation that preloads every persisted staged Splynn room in one sandbox.

Headless area report:

```bash
dotnet run --project src/AetherMUDStudio.Terminal -- --area-report
```

Batch-validate all existing staged Splynn rooms:

```bash
dotnet run --project src/AetherMUDStudio.Terminal -- --validate-staged-set
```

`--stage` is an explicit request to stage the selected headless room. The interactive **Stage changed rooms** workflow never stages an unchanged room.

## Desktop app: 1.6.2 (staff login crash fix)

- Staff > Log In or Staff Tools after closing the login window no longer exits Studio with
  "Cannot re-show a closed window" (MainWindow.ShowStaff). The closed window is dropped and a new one opens.
- No change to the login itself: still the in-game one-time code, no password. Window self-test L10.

## Desktop app (Windows): Tests screen

`src/AetherMUDStudio.Desktop` is an Avalonia desktop application (the Terminal.Gui app above is
unchanged). It runs the established test suites on the Fedora machine over SSH and shows the reports.

- Launch: double-click `AetherMUDStudio.exe` from the portable ZIP (self-contained; no .NET install,
  no administrator rights).
- Connection profile: host, SSH user, port, server-side Studio project directory, library directory,
  driver executable and driver configuration file. Saved in
  `%APPDATA%\AetherMUDStudio\connection.json`; no passwords or keys are stored.
- Connection validates that the server-side paths exist and have the expected basic structure. Existing
  profiles need the three new paths filled in. Draft staging is separated by the selected library, driver
  and config paths; changing the target clears the staff session.
- The legacy test suites do not yet support these configurable targets and are refused rather than run
  against a different game. Studio area validation and the isolated Godling/hawk test are not yet available.
- SSH: the Windows OpenSSH client (`C:\Windows\System32\OpenSSH\ssh.exe`) with your existing key or
  ssh-agent, `BatchMode=yes` (never prompts) and `StrictHostKeyChecking=yes` (unknown or changed host
  keys are refused, never accepted). Verify the host key once with `ssh user@host` in a terminal.
- It only ever runs `python3 -I <project>/tools/testsuite/run_suite.py <verb> <validated args>`; there is no
  free-form command field.
- Saved reports: `Documents\AetherMUDStudio\reports\<run id>\` (summary.txt, report.json, raw output).

Build the Windows package (from Fedora):

```bash
dotnet publish src/AetherMUDStudio.Desktop -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o <outdir>
```

## Desktop app: Wizard's Castle support (1.5.0)

- Core/CastleRules.cs: `SandboxRoom.Castle`, `Secrets`, `Locks`, `Triggers`. A castle room generates
  `#define CASTLE_ROOM "/domains/castle/std/castle_room"` + `inherit CASTLE_ROOM;` and one literal call per entry
  (`set_secret_exit`, `set_locked_exit`, `set_trigger`, the API of castle-20261126). New rooms only. Read back exactly.
- Export: castle rooms refused while castle_room.c is absent on Fedora; secret and locked ways resolve like exits;
  plan `Features` adds "castle" (client refuses castle data to an older Fedora build). The review validator
  accepts `inherit CASTLE_ROOM;` with that define.
- CastleTemplate (File > Generate Floor from Template): castle/fNNN (0 = castle/lobby), corridor, side pairs,
  stair with a way down; text "PLACEHOLDER" counts as unfinished. File > Import Draft copies a draft file into
  the drafts folder (never overwrites).
- Fedora Terminal rebuilt again 2026-11-26 after backup `backups/studio-terminal-20261126-e2/` (Terminal.dll
  1d026f9d960b -> 05b141ea74ee, Core.dll 07a51d2d5141).
- Checks C01-C09 (C09 exports the four first-slice drafts bottom-up); window self-test U25.

## Desktop app: existing-area editing, batch E2 (1.4.0)

- New rooms: `Smell`, `Listen`, `Search` (the "default" entry of set_smell/set_listen/set_search), written only when
  non-empty, so rooms from earlier versions generate unchanged; read back by `SandboxRules.ReadSense`.
- Copies (Core/PreservedRoom.cs `Parts`): set_items and the three senses are editable when each is one plain
  literal call in create() (senses: key "default"; items: string or `({ names })` keys, literal texts, no
  add_item/remove_item), or absent with a plain set_long() statement to insert after. Otherwise locked with a reason.
  Emptying an existing sense call is refused (Studio never removes code). The marker header is unchanged since 1.2.0.
- Compatibility: `SandboxRoom.PreservedVersion` (2 = items and senses read from source). Copies from older clients
  (0) are treated as unchanged on Fedora; `AreaDraft` upgrades older drafts on open. The review plan reports
  `Features: ["e2"]`; a client refuses to export E2 fields to a Fedora build without it.
- Fedora Terminal rebuilt 2026-11-26 (backup `backups/studio-terminal-20261126/`, SHA256SUMS; previous
  Terminal.dll ae49fd78605b, new 1d026f9d960b, Core.dll e3bf4d72f3d2).
- Checks F01-F13 (F13 compares with the real sample_lonestar_e1 export, read only); P01 and P12 updated to the E2 rule;
  window self-test U24.

## Desktop app: 1.3.1 (quality of life)

Blue icon (SVG source; .ico regenerated by the StudioIcon build step). Inspector exit and item lists without a
height cap, labelled with their count ("Exits (N)"). Find Room box and Edit > Find Room (Ctrl+F): selects the next
room whose ID or short contains the text, on any floor, and scrolls to it (selection only). Help > Keyboard
Shortcuts generated from the command table. Shortcuts in button tooltips. The last opened draft is kept in
layout.json (LastDraft, sanitized) and preselected on the start page. Self-test M16-M20; M01 lists the new items.

## Desktop app: application shell, batch S1 (1.3.0)

- Desktop/MainWindow.Menu.cs: menu bar File, Edit, View, Help with shortcuts. Each command presses an existing
  page button or tab (same code) and is enabled exactly when that button is; a shortcut for a disabled command
  does nothing, and a text box that uses a key (Ctrl+Z, Ctrl+Delete) keeps it. Help shows a quick guide, the
  version, and the connection line plus the review-root state Fedora last reported (Check Review Root Now uses
  the read-only `review.sh load`); the endpoint is never shown (1.0.1 rule).
- Reset View (toolbar and View menu): zoom 100% and scroll the drawn rooms into view; never changes the draft
  or the floor.
- Icon: hand-written `Desktop/Assets/studio-icon.svg`. Build step: target StudioIcon in the Desktop .csproj runs
  `tools/studio/make_icon.sh` (ImageMagick `magick`, SVG reader) when the SVG changed, writing
  `obj/studio-icon/studio-icon.ico` (256 to 16 px). It is the window icon (embedded resource) and the
  ApplicationIcon of AetherMUDStudio.exe.
- Removed: Desktop/AreaEditorView.cs (0.3 grid editor, no page since 1.1.0) with its `--selftest-grid` and
  `--selftest-theme` flags. Core/GridArea.cs, tools/studio/grid.sh and suite studio-grid are kept.
- Window self-test checks M01-M15 (inside `--selftest-shell`); S02 now expects the one menu bar.

## Desktop app: existing-area editing, batch E1 (1.2.0)

Copy Existing Area (start page) makes an explicit COPY of a hand-written area folder below domains/ into a new
review draft (`review.sh copy-source <domains/...>`, read only; the review and sandbox roots, traversal and
symlinks are refused on the client, in review.sh and in Core/SandboxService.cs CopySource).

- Core/PreservedRoom.cs: each copied room carries its whole source. A masked lexer (comments, strings, character
  literals and preprocessor lines blanked) finds set_short, set_long and set_exits in create(). A field is
  editable only when it is one unconditional top-level literal call; otherwise it is locked with a reason
  (conditional, inside a block or expression, repeated, in a #define, a function or macro value, add_exit or
  other exit functions present, a name or path Studio cannot write). A source Studio cannot read safely (an @ text
  block, an unterminated string) is a read-only entry. Items, smell, listen and properties are kept as written and
  locked in this batch; a request that changes them is refused, never dropped.
- Writing: only changed calls are replaced; every other byte stays; the result is analysed again and must read
  back exactly. The file carries the normal Studio marker plus `studio-kind: preserved studio-origin: <path>
  origin-sha256: <hash>`; the marker hash covers the body, so a hand edit makes it read-only as before.
- Copy: exits between copied rooms whose exits are editable point at the copies (listed); others keep their path.
- Export (all drafts): an exit that would not resolve (not in the export and no file on Fedora) is refused in the
  plan; the review summary also flags exits to read-only rooms that are never exported. A client without copy
  support (1.1.1) cannot overwrite a copied room (conflict). Drafts with copies save as `<area>.area2.json`.
- Checks P01-P14 (disposable lib with the 7 LoneStar rooms; round trip, edit isolation, export, reopen, old-client
  conflict, unsupported constructs, unresolved exits, path confinement, items/props refusal, drafts, locks);
  G16 now expects its copy with unresolved exits to be refused; window self-test U23 (Copy Existing Area).

## Desktop app: Area Editor with review export (1.1.0)

1.1.1 (usability): with no area open the page is "Create an Area" (name, suggested editable ID, destination
preview, inline reason when Create Area is unavailable; Open Draft, Open from Fedora and Copy from Sandbox as
secondary actions). A dismissible one-line hint names the next action (Core AreaHints). Test This Area stays
on the page (Core AreaTestController): one click requests one studio-review run of the exact exported
revision through the runner's start-exclusive; if any run is active nothing starts and Run After It waits,
then registers the revision captured at the click (a newer export is refused, never tested silently); the
panel shows Running with elapsed time, Passed, Failed (failed checks first) or Could not run, with View
Report, Copy for Assistant (redacted) and Export Review Bundle. Checks H01-H09; window self-test U01-U22.
The editor states that it authors areas and rooms; quests and campaigns are not implemented.

The Area Editor tab builds whole areas on a grid and exports them to /domains/review/<area>/ (owner decision
2026-11-24). Export is not approval and not promotion; nothing connects a review area to the game world.

- Grid (Core/AreaDraft.cs): Paint Rooms (click or drag; one undo step per stroke), Select / Move (drag a room;
  its stable key and its file name stay), Connect (adjacent compass rooms, or up/down across floors; Two-way on
  or off). Adjacent rooms are never connected unless the author connects them or ticks Join painted
  neighbours for a stroke. Custom names, diagonals, far rooms and other-area paths: Add Exit. Pan with a
  right or middle drag, zoom, floors, undo/redo (text typing coalesces per field).
- Inspector: room ID (renamable until the first export; exits of the draft follow), short, long, examinable
  items (generated as `set_items` with array keys, one entry per item, all aliases), light, indoors, no attack,
  no magic, no teleport, exits with one-way and broken-reference markers, Delete Room (lists affected links,
  removes the draft's own inbound exits after confirmation, never touches Fedora).
- Drafts (Core/AreaProjectStore.cs): `Documents\AetherMUDStudio\areas\<area>.area.json`, saved at any time,
  also on close. The review summary lists unfinished, invalid and broken references; export waits for them and
  never invents text. Projects keep Source metadata (kind, source, creator, permission, license, attribution).
- Export to Fedora (tools/studio/review.sh preview/export, Core/SandboxService.cs with the fixed root
  domains/review): the summary shows the destination and new/changed/unchanged/kept files; the owner confirms;
  the server recomputes the plan and refuses unless its hash equals the confirmed one. Only new and changed
  Studio rooms are written; hand-written, externally edited or base-mismatched files are conflicts; files not
  in the project are kept; traversal and symlinks are refused; the root is never created by export
  (Provision Review Root, owner-confirmed, creates exactly lib/domains/review).
- Test This Area: `review.sh register <area> <revision>` records the exact revision (sha256 over every .c file
  of the area and its hash) in staging/review/registered.json, refused if Fedora differs or a check is running;
  then the runner suite `studio-review` (tools/studio/review_check.py) loads every room of that revision in an
  isolated driver copy, checking the files before and after. The editor shows whether the last test covers
  the current revision; any change needs a new export and test.
- Open from Fedora (read only), Copy from Sandbox (explicit copy of a sandbox area's Studio rooms into a new
  review draft; sandbox files untouched). The 0.8 sandbox editor is under Advanced, unchanged.
- Checks G01-G18 (disposable lib); window self-test U01-U20 under `--selftest-shell` (in-process Fedora
  stand-in on a disposable lib, no SSH).

## Desktop app: Ready to Test (1.0.0)

The testing workflow is one page: open Studio, it lands on Ready to Test and connects to Fedora by itself;
Run All or Run This; View Result. Reports save to Fedora automatically.

- The batch: Claude lists the requests to run now in tools/testsuite/runlist.json (`batch`, plus a plain `name`
  and one-sentence `summary` per request). The runner's `requests` verb computes each state; a pass counts only
  on the current code identity, so older attempts never decide what is shown. Changing the batch needs no rebuild.
- Each test: name, what changed, status (Not run, Running, Passed, Failed, Could not run), Run This (Run Again
  after a failure or an unfinished run), View Result after it finishes.
- Run All runs every batch test that still needs a result, one at a time; passed tests are skipped, failed ones
  are only rerun with Run Again. Prerequisites are ordered automatically; one outside the batch is shown and run
  only after the owner approves it. Stop After Current lets the running test finish and starts nothing more.
- Connection: the page uses the saved settings; on failure it says "Could not connect to Fedora." with the
  error, Retry and Connection Settings. A run restored while disconnected is never shown as Running; on
  reconnection the exact run is checked, never started again.
- View Result: failed checks first, the comparison with the old code kept separate, raw log under Details.
  Footer: report state (Retry if saving failed; retrying never reruns a test), View Report, Copy for
  Assistant, Export Review Bundle.
- Code: Core/ReadyToTest.cs (logic; Checks K01-K24 with a fake runner), Desktop/ReadyView.cs (page),
  Desktop/MainWindow.Shell.cs (three tabs: Ready to Test, Area Editor, Advanced). Advanced holds the single
  suite page (catalog, history, technical controls) and the Review Bundle page. The 0.9 Requested Tests page,
  menus, toolbar and status band were removed. State file: `%APPDATA%\AetherMUDStudio\ready.json`.

## Desktop app: connection privacy (1.0.1)

The connection address is never shown by default: "Connected to <SSH alias>" or "Connected" when the Host is
an IP literal. ssh errors keep their type and explanation with the endpoint and addresses hidden; Redactor
drops the configured endpoint from copies and exports. Connection Settings mask the Host (Show address,
hidden again on close). SSH arguments and saved settings are unchanged. Core/EndpointPrivacy.cs; Checks
X01-X12; window self-test S19-S22.

## Desktop app: sandbox Area Editor (0.8.0)

The Area Editor page edits areas under /domains/sandbox only (Core/SandboxArea.cs, Core/SandboxService.cs,
Desktop/SandboxEditorView.cs; Fedora entry point tools/studio/area.sh; check suite studio-area via
tools/studio/area_check.py). Studio generates whole room files with a marker carrying the hash of the body;
only intact marked files are editable, everything else opens read-only. Save stages with an external-edit
guard; publish (owner-confirmed) copies only the files a passing studio-area run checked, with the same
hashes, into lib/domains/sandbox/<area>/, refusing traversal and symlinks, never deleting, and returns
update commands and a goto path. The 0.3 grid editor is no longer on the page list (kept for its
self-tests). Offline checks A01-A21 (disposable lib) and E01-E06 (UI, under --selftest-shell).

## Desktop app: window placement (0.7.0)

Core/ShellLayout.cs keeps pane sizes and window bounds in `%APPDATA%\AetherMUDStudio\layout.json` and clamps
restored bounds to the available monitors (off-screen, removed monitors, small displays, per-monitor scaling).
Checks W01-W12; `--selftest-shell <png dir> <transcript>` drives the real window under Xvfb (no SSH).

## Desktop app: Review Bundle (0.6.0)

Exports finished runs as one ZIP on Windows for the owner to attach to a browser conversation (never
uploaded). Uses the runner's read-only `artifacts <run_id>` verb (explicit allowlist, per-file and total
size caps, refuses active runs) plus `handoff`. Core/ReviewBundle.cs builds a deterministic handoff and
manifest and redacts narrowly; any download failure saves nothing. Optional drafting with a local Ollama
on 127.0.0.1 (Core/LocalDraft.cs): unverified, separate, constraints appended outside the model text.
Offline checks: `dotnet run --project src/AetherMUDStudio.Checks` (B01-B11, L01-L07; set
`AMS_REAL_ARTIFACTS=<dir>` with saved `artifacts`/`handoff` output to include real runs).

## Desktop app: Area Editor (grid map, first slice)

Second tab of the desktop app. Rooms sit on a grid; adjacent rooms are joined with ordinary two-way
compass exits (north/south/east/west and diagonals).

- Load Area: `tools/studio/grid.sh load <area>` on Fedora (area = lib-relative folder, e.g.
  `realms/thurtea/myarea`; a folder that does not exist yet starts a new area). Existing rooms are parsed
  with the same Core parser as the terminal Studio; a staged copy, if any, is shown instead of the lib file.
- Create Room Here (empty cell), edit Name (set_short) and Description (set_long), tick exit boxes.
- Save to Staging: `grid.sh save` (JSON on stdin). New/changed rooms are generated and written ONLY to
  `AetherMUDStudio/staging/lib/...`; grid positions go to `staging/grid/<area>.layout.json`. Only the
  calls that changed are rewritten; everything else in an existing file stays byte for byte.
- Unsupported LPC is reported, never overwritten: files that do not `inherit ROOM` with one literal
  set_short/set_long/set_exits are grey and read-only; rooms with macro, callback or dynamic exits keep
  their exits read-only (name/description still editable). Refused rooms are listed as REFUSED.
- Check in Isolated Driver: starts suite `studio-grid` (`tools/studio/grid_check.py`) through the shared
  runner; the report appears on the Tests tab like any other run. It copies the lib to a sandbox in the
  run's fixture dir, overlays the staged rooms and preloads them, inside `unshare -rn`.
- Nothing is deployed or updated live. Moving rooms, deleting staged rooms, NPCs, items and named exits
  are not in this slice.

Fedora needs the Terminal tools built once: `dotnet build AetherMUDStudio/src/AetherMUDStudio.Terminal -c Release`.

## Shared test runner (Fedora)

`tools/testsuite/run_suite.py` (project root) is the single runner used by the desktop app and by Claude:

```bash
python3 tools/testsuite/run_suite.py suites
python3 tools/testsuite/run_suite.py start testarea      # prints the run id, runs in the background
python3 tools/testsuite/run_suite.py wait <run id> 1800  # or: status <run id>
python3 tools/testsuite/run_suite.py summary <run id>
python3 tools/testsuite/run_suite.py cancel <run id>
python3 tools/testsuite/run_suite.py list testarea
```

Each run gets a fresh `<candidate worktree>/run/suite-<UTC>-<id>/` with `report.json`, `summary.txt`
and `<mode>.out`. Status is one of success, assertion_failure, setup_failure, timeout, cancelled
(connection failures are reported by the desktop app). Modes run only inside `unshare -rn`; if that
isolation is unavailable the run fails closed and nothing is started.
