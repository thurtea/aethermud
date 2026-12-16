"""Studio grid editor check (suite "studio-grid" of tools/testsuite/run_suite.py).
Usage (by the runner, inside `unshare -rn`): grid_check.py <fixture dir> check
Checks the staged rooms of the area last saved from the grid editor
(apps/studio/staging/grid/current-area.txt): static validation, then one isolated
driver copy of the lib with the staged rooms overlaid and preloaded. Nothing in the
lib or the live game is touched; the driver copy is built under the fixture dir."""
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
cur = ROOT / "apps/studio/staging/grid/current-area.txt"
area = cur.read_text().strip() if cur.exists() else ""
print("area", area or "(none)", "mode", mode, flush=True)
if mode != "check" or not re.fullmatch(r"[A-Za-z0-9_]+(/[A-Za-z0-9_]+)*", area) or not DLL.exists():
    print("PLAN 1")
    print("RESULT FAIL grid check could start :: " + ("no area saved from the grid editor yet" if not area else
          f"Studio tools not built: {DLL} (dotnet build apps/studio/AetherMUDStudio/src/AetherMUDStudio.Terminal -c Release)" if not DLL.exists() else "bad mode or area"))
    print("SUMMARY check 0 / 1"); sys.exit(3)
env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
p = subprocess.run(["dotnet", str(DLL), "--grid-check", area, "--sandbox", str(fx)],
                   cwd=str(ROOT), env=env, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE,
                   stderr=subprocess.STDOUT, text=True, errors="replace", timeout=240)
sys.stdout.write(p.stdout); sys.stdout.flush()
sys.exit(p.returncode)
