# AetherMUD Studio 2.0.1: install notes

Studio is self-contained: no .NET install is needed. None of the builds is code-signed yet.
Checksums are in SHA256SUMS in this folder (`sha256sum -c SHA256SUMS`).

| File | For |
|---|---|
| AetherMUDStudio-2.0.1-win-x64.zip | Windows 10/11, 64-bit |
| AetherMUDStudio-2.0.1-osx-arm64.tar.gz | Mac with Apple silicon (M1 and later) |
| AetherMUDStudio-2.0.1-osx-x64.tar.gz | Mac with an Intel CPU |
| AetherMUDStudio-2.0.1-linux-x64.tar.gz | Linux, 64-bit |

## Before you start

Studio connects to the game server over SSH with your own key and never asks for a password. The owner gives you
the server address, your SSH user and the project folder, and adds your key. Check it first: `ssh <user>@<server>
echo ok` must print ok without asking for anything.

## Windows

1. Right-click the zip, Extract All.
2. Open the win-x64 folder and double-click AetherMUDStudio.exe. SmartScreen warns because the build is unsigned:
   More info, then Run anyway.
3. Connection Settings: the server, your SSH user, port 22, and the project folder the owner gave you.

## Mac

In Terminal, in the folder with the file (use osx-x64 instead of osx-arm64 on an Intel Mac):

    tar -xzf AetherMUDStudio-2.0.1-osx-arm64.tar.gz
    xattr -dr com.apple.quarantine osx-arm64
    codesign --force --deep -s - osx-arm64/AetherMUDStudio
    ./osx-arm64/AetherMUDStudio

The codesign line gives the build a local signature; Apple silicon will not start unsigned programs. Then set the
connection as on Windows.

## Linux

    tar -xzf AetherMUDStudio-2.0.1-linux-x64.tar.gz
    ./linux-x64/AetherMUDStudio

## Self-test (offline, about a minute)

Opens the window, clicks through every tab against a pretend server, saves screenshots and a transcript, and closes.
Nothing on the real server is touched.

    Windows:  win-x64\AetherMUDStudio.exe --selftest-shell C:\temp\studio-shots C:\temp\studio-selftest.txt
    Mac:      ./osx-arm64/AetherMUDStudio --selftest-shell /tmp/studio-shots /tmp/studio-selftest.txt
    Linux:    ./linux-x64/AetherMUDStudio --selftest-shell /tmp/studio-shots /tmp/studio-selftest.txt

Pass: the transcript says "SUMMARY shell checks 125 / 125". Send the transcript to the owner. Check S01 (window
position) may fail on a first run.

## Trying it on the live game (about fifteen minutes)

1. Client tab: the game address and port the owner gave you, Connect, log in with your staff character.
2. Type `studio login` in the game. Put the code and your character name in the Staff tab, Log in.
3. Files and Help tabs: browse and open std/room.c (read only). /secure is refused.
4. Editor tab: "You may write in" lists your folders. Open a file in your realm, change a line, press Diff, then
   Compile check (about a minute). Typing /std/room.c and pressing Open is refused.
5. Send for review with a short note. Admins: Staff tab, List pending, the id in Request, View file change, Approve.
6. Log out on the Staff tab: Files, Help and Editor ask you to log in again.

Tell the owner what you saw at each step and which machine you used.
