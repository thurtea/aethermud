"""Studio review area check (suite "studio-review" of tools/testsuite/run_suite.py).
Usage (by the runner, inside `unshare -rn`): review_check.py <fixture dir> check
Checks the exact revision registered from Studio (apps/studio/staging/review/registered.json): the files
of lib/domains/review/<area>/ must equal that registration before and after one isolated driver copy of the
lib loads every room. Prints AREA, REVISION and OVERLAY lines (file hashes). Nothing in the lib or the live
game is touched."""
import json, os, re, subprocess, sys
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
reg = ROOT / "apps/studio/staging/review/registered.json"
try:
    r = json.loads(reg.read_text()); area = str(r.get("area", "")); rev = str(r.get("revision", ""))
except Exception:
    area = rev = ""
print("area", area or "(none)", "revision", rev[:12] or "(none)", "mode", mode, flush=True)
ok = (mode == "check" and re.fullmatch(r"[a-z][a-z0-9_]{0,40}(/[a-z][a-z0-9_]{0,40}){0,3}", area)
      and re.fullmatch(r"[0-9a-f]{64}", rev) and DLL.exists())
if not ok:
    print("PLAN 1")
    print("RESULT FAIL review check could start :: " + ("no review revision registered from Studio (Test This Area)" if not area else
          f"Studio tools not built: {DLL}" if not DLL.exists() else "bad mode, area or revision"))
    print("SUMMARY check 0 / 1"); sys.exit(3)
env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
p = subprocess.run(["dotnet", str(DLL), "--review-check", area, rev, "--sandbox", str(fx)],
                   cwd=str(ROOT), env=env, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE,
                   stderr=subprocess.STDOUT, text=True, errors="replace", timeout=240)
sys.stdout.write(p.stdout); sys.stdout.flush()
sys.exit(p.returncode)
