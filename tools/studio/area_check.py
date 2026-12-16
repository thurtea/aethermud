"""Studio sandbox area check (suite "studio-area" of tools/testsuite/run_suite.py).
Usage (by the runner, inside `unshare -rn`): area_check.py <fixture dir> check
Checks the staged sandbox rooms of the area last saved from Studio
(apps/studio/staging/sandbox/current-area.txt): static checks, then one isolated driver copy of
the lib with those rooms overlaid and preloaded. Prints AREA and OVERLAY lines (file hashes), which
publish requires to match. Nothing in the lib or the live game is touched."""
import os, re, subprocess, sys
from pathlib import Path

def _am_root():
    """AM_ROOT: the repo root derived from this file's location; the AM_ROOT environment variable overrides it.
    Refuses unless the directory holds mud.sh and nightmare3_fluffos_v2/lib."""
    r = Path(os.environ.get("AM_ROOT") or Path(__file__).resolve().parents[2]).resolve()
    if not ((r / "mud.sh").is_file() and (r / "nightmare3_fluffos_v2/lib").is_dir()):
        print(f"REFUSED: {r} is not an AetherMUD root (needs mud.sh and nightmare3_fluffos_v2/lib)", file=sys.stderr)
        sys.exit(2)
    return r


ROOT = _am_root()
DLL = ROOT / "apps/studio/AetherMUDStudio/src/AetherMUDStudio.Terminal/bin/Release/net9.0/AetherMUDStudio.Terminal.dll"
fx = Path(sys.argv[1]); mode = sys.argv[2]
cur = ROOT / "apps/studio/staging/sandbox/current-area.txt"
area = cur.read_text().strip() if cur.exists() else ""
print("area", area or "(none)", "mode", mode, flush=True)
if mode != "check" or not re.fullmatch(r"[a-z][a-z0-9_]{0,40}(/[a-z][a-z0-9_]{0,40}){0,3}", area) or not DLL.exists():
    print("PLAN 1")
    print("RESULT FAIL sandbox check could start :: " + ("no sandbox area saved from Studio yet" if not area else
          f"Studio tools not built: {DLL}" if not DLL.exists() else "bad mode or area"))
    print("SUMMARY check 0 / 1"); sys.exit(3)
env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
p = subprocess.run(["dotnet", str(DLL), "--sandbox-check", area, "--sandbox", str(fx)],
                   cwd=str(ROOT), env=env, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE,
                   stderr=subprocess.STDOUT, text=True, errors="replace", timeout=240)
sys.stdout.write(p.stdout); sys.stdout.flush()
sys.exit(p.returncode)
