# Tutorial: AetherMUD Studio for Windows (1.8.x)

Staff-internal. Contains server details; do not publish.

## What it is

A Windows app for staff: a MUD client, the test Tasks page, the Area Editor, and a Staff tab after a one-time in-game
login. It reaches the Fedora server only through SSH with your own key and only runs a fixed set of scripts there. It
never asks for, sends or stores a wizard password and never runs commands inside the game.

Current builds: 1.8.0 (released 2026-11-29) and 1.8.1 (built 2026-11-30, not Accepted):
`worktrees/studio181-20261130/releases-out/AetherMUDStudio-1.8.1-win-x64.zip` with its `.sha256`.

## 1. Install

1. Copy the zip to the Windows machine and check it: `Get-FileHash .\AetherMUDStudio-1.8.1-win-x64.zip` must match the
   `.sha256` file.
2. Unzip anywhere and run `AetherMUDStudio.exe`. It is self-contained: no .NET install is needed.

## 2. Connect to the server

1. Once, in a Windows terminal, run `ssh <user>@<host>` and accept the host key. Studio uses `StrictHostKeyChecking=yes`
   and `BatchMode=yes`: it never accepts a new key and never prompts.
2. In Studio, fill in the connection settings: **Host**, **SSH user**, **Port**, **Project directory** (the project
   root on the server). They are saved in `%APPDATA%\AetherMUDStudio\connection.json`; no password or key is stored.
3. Connect. The status line turns green and names the host.

## 3. Tasks: run the tests

The Tasks tab lists the tests the server wants run (the Run List batch).

- **Run This** runs one; **Run All** runs every one still without a result, one at a time.
- **Stop After Current** finishes the running test and starts nothing more; **Stop Now** ends it at once (no verdict).
- **View Result** shows each failed check in its own box with **Copy** and **Copy All Failures**.
- Only one test runs at a time on the server, whichever app starts it. Tests never touch the live game.

## 4. Area Editor: copy and change an area

1. Open the Area Editor tab. In 1.8.1 the right-hand column lists every domain and area folder on the server by itself.
2. Select a folder and press **Copy Selected Area** (or double-click it), or type a folder with **Copy Existing Area**.
   Studio copies the rooms into a new local draft; the originals are only read.
3. Edit short and long descriptions, exits, examinable items, smell, listen and search on the map and in the inspector.
   **Save Draft** keeps it on your computer.
4. **Export to Fedora** shows a summary, then writes only under `/domains/review/<area>/`.
5. **Test This Area** registers that exact export for an isolated test.
6. In the game, staff type the `update` commands and `goto` path Studio shows; Studio never reloads anything.

Export is not approval: nothing moves from review into the public world without a separate decision.

## 5. Client

A plain telnet MUD client. You log in at the game's own prompt; the input line masks your password when the game asks
for it, and nothing is logged or stored. Font and size are settings (monospace fonts, 8 to 32).

## 6. Staff tab

1. In the game type `studio login`. The game shows a one-time code (valid five minutes, single use).
2. In Studio, **Staff > Log In** and enter the code.
3. A tab named after your rank appears with what the game allows you. **Put in Client input** types a command into the
   client's input line without sending it: check it and press Enter yourself.

## 7. When something goes wrong

- "Host key" errors: verify the server's key with `ssh` in a terminal first; Studio will not accept it for you.
- After a crash Studio shows a crash notice on the next start; read it before reporting the problem.
