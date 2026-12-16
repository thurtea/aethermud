# studioxp-20261209: cross-platform Studio, step 0 (owner go 2026-12-09; plan: docs/studio-staff-login-design.md section 8)

New worktree; AetherMUDStudio/ and worktrees/studio186-20261201 were only read. Nothing published, run, installed.

Merge: AetherMUDStudio/ (root) is Studio 1.6.1 (last source commit 2026-11-26); studio186 is 1.8.7 (2026-12-01), its
descendant. This tree = studio186's AetherMUDStudio (src, sln, global.json, README, evidence; no bin/obj) plus the
root's connection.json (both copies) and .gitignore, plus tools/studio/make_icon.sh (the Desktop build calls
../../../tools/studio/make_icon.sh; identical to the repo copy).
Only in root 1.6.1, dropped (replaced in the 1.8.x line): Core/LocalDraft.cs, Core/ReviewBundle.cs,
Desktop/ReviewBundleView.cs, Desktop/StaffWindow.cs (StaffView.cs replaces it).
Only in 1.8.7, kept: Core/MudClient.cs, Core/LibraryAreas.cs, Core/Redactor.cs, Core/StudioLog.cs,
Desktop/ClientView.cs, Desktop/CrashNotice.cs, Desktop/StaffView.cs.
Changed in both (1.8.7 kept): Checks/Program.cs, Core EndpointPrivacy, ReadyToTest, SandboxArea, ShellLayout,
StaffSession, TestQueue, TestRequests; Desktop csproj (Version 1.6.1 -> 1.8.7), AreaAuthoringView, AuthoringSelfTest,
MainWindow (.cs, .Menu, .Shell), Program, ReadyView, Remote, SandboxEditorView; README.md.

Build (2026-12-09, Fedora, SDK 9.0.122, packages from the local NuGet cache): dotnet build AetherMUDStudio.sln -c Release:
succeeded, 0 errors, 1 warning (first try failed only because make_icon.sh was missing here).
Self-test: AetherMUDStudio.Checks (fake runner, no SSH): SUMMARY checks 205 / 205 with AMS_REAL_LIB set to the current
lib (docs/checks-20261209.txt). Without it, P01 fails and the run aborts: the default path is the old root.
Old root /home/thurtea/servers/aethermud still hard-coded (fix in step 1): Remote.cs ProjectDir default
(connection.json overrides it), MainWindow.Shell.cs welcome file, Checks defaults (AMS_REAL_LIB, AMS_CASTLE_DRAFTS,
fake report paths).
Desktop AuthoringSelfTest not run (it needs the GUI app started; step 0 says no run).

## Step 1 (owner go 2026-12-09): smallest first version. Staged only: nothing published, run, installed or committed.

Changed in this worktree:
- Old root /home/thurtea/servers/aethermud -> /home/thurtea/servers/am in src (Remote.cs ProjectDir default,
  MainWindow.Shell.cs welcome file and fake report paths, Checks defaults, AuthoringSelfTest text) and README.md.
  Only evidence/selftest.txt (a 1.8.7 record) still names the old root.
- Remote.cs: staff verb allow-list gains browse, and commands (1.8.5 sent it but the 1.8.7 allow-list refused it).
- New Core/BrowseRules.cs and Desktop/FilesView.cs; Section gains Files and Help; two new tabs after Staff:
  Files (whole lib) and Help (doc/help). Both need a Studio staff login, are read only, have Up, Refresh, a path box,
  a folder filter and a monospace viewer. Client and login are the existing 1.8.7 Client and Staff tabs.
- Server (staged copies, baselines in baseline/tools/studio/): tools/studio/staff.sh lists browse;
  staff_endpoint.py gains cmd_browse (refuses /secure, /log, save folders, .o, hidden, links; 256 KB text cap).
  New offline check tools/studio/staff_browse_check.py.
Results 2026-12-09: dotnet build -c Release 0 errors, 4 warnings (all older code); Checks 209/209 with no
environment override (docs/checks-step1-20261209.txt; 4 new BR01-BR04); staff_browse_check.py 13/13 and the
existing staff_commands_check.py 10/10 against the staged endpoint (AM_ROOT=/home/thurtea/servers/am).
Not done: Desktop window self-test (needs the app started); no installer yet for the two tools/studio files
(the live staff.sh and staff_endpoint.py are unchanged, so browse does not exist on Fedora until one is written).

2026-12-09 (step 2): the Fedora half moved to worktrees/studiobrowse-20261209 (its own installer and suite); the
staged copies of staff.sh, staff_endpoint.py and staff_browse_check.py and baseline/ were removed from this worktree.
BrowseRules.cs now mirrors the server: case-insensitive blocks, no trimming of spaces. Checks 209/209 (BR02 gained
case, space, encoded, backslash and look-alike cases).

## Release build 1.9.0 (2026-12-09, owner go: finish the first release; staged only)
Version 1.8.7 -> 1.9.0 (Desktop csproj). dotnet build -c Release: 0 errors; Checks 209/209 (docs/checks-1.9.0.txt).
Published self-contained into publish/ (ignored by Git: .gitignore /worktrees/*/publish/): linux-x64, win-x64,
osx-x64, osx-arm64, each with its native Skia/HarfBuzz (and AvaloniaNative on Mac) libraries; packages
AetherMUDStudio-1.9.0-*.zip/.tar.gz and SHA256SUMS. Install and test steps for each machine: publish/README.md.
Not run here: the desktop self-test (--selftest-shell opens a window) and any build on Windows or Mac. The Mac builds
are unsigned; the README gives the ad-hoc codesign step Apple silicon needs.
