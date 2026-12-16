#!/usr/bin/env python3
"""Offline checks of run_suite.py's requests and report delivery (test-reports/).
Imports the runner, points ROOT, the request list and the report root at a DISPOSABLE directory and
uses fake suites and fake run folders. No harness, driver or gameplay suite is started.
Usage: python3 -I check_reports.py [path/to/run_suite.py]"""
import hashlib, importlib.util, json, os, subprocess, sys, tempfile, time, zipfile
from pathlib import Path

runner = Path(sys.argv[1] if len(sys.argv) > 1 else Path(__file__).resolve().parent / "run_suite.py")
spec = importlib.util.spec_from_file_location("run_suite", runner)
rs = importlib.util.module_from_spec(spec); spec.loader.exec_module(rs)

P = F = 0
def check(name, ok, detail=""):
    global P, F
    if ok: P += 1
    else: F += 1
    print(("PASS " if ok else "FAIL ") + name + ("" if ok or not detail else " :: " + str(detail)[:600]))

tmp = Path(tempfile.mkdtemp(prefix="amreports-"))
rs.ROOT = tmp
rs.REPORT_ROOT = tmp / "test-reports"
rs.RUNLIST = tmp / "runlist.json"
ID = iter(range(100))
def rid(): return f"suite-20261123-10{next(ID):02d}00-{os.urandom(3).hex()}"

def wt(name, files):
    w = tmp / "worktrees" / name
    (w / "evidence").mkdir(parents=True); (w / "docs").mkdir()
    (w / "evidence/t.py").write_text("# harness " + name)
    for f, body in files.items():
        p = w / "lib" / f; p.parent.mkdir(parents=True, exist_ok=True); p.write_text(body)
    (w / "docs/files.txt").write_text("\n".join(files) + "\n")
    return w

for n in ("a", "b", "c", "d", "e", "f"): wt(f"cand-{n}", {"x.c": f"int {n};"})
wt("shared", {"s.c": "int s;"})
rs.SUITES = {f"s{n}": {"title": f"Suite {n}", "candidate": f"worktrees/cand-{n}", "script": "evidence/t.py",
                       "modes": [["unpatched", 2], ["candidate", 2]], "estimate_s": 60, "mode_timeout": 60,
                       "baseline_expect": {"unpatched": 1}} for n in "abcdef"}
rs.SUITES["sb"]["identity_sources"] = ["wt:shared"]

def make_run(suite, verdict_ok=True, status=None, started=None, identity=True, running_pid=None, fixture=True):
    s = rs.SUITES[suite]; r_id = rid()
    d = tmp / s["candidate"] / "run" / r_id; d.mkdir(parents=True)
    ch = rs.candidate_hashes(s); srcs = rs.identity_sources(s)
    res = lambda ok: [{"name": "C01 first", "passed": True, "detail": "ok"},
                      {"name": "C02 second", "passed": ok, "detail": "expected 5 got 4 | password=hunter2xyz | /home/u/lib/secure/save/postal/p/pta.o"}]
    modes = [{"mode": "unpatched", "expected": 2, "status": "assertion_failure", "exit_code": 0, "passed": 1, "failed": 1,
              "results": res(False), "summary_line": "SUMMARY unpatched 1 / 2", "out_file": "unpatched.out"},
             {"mode": "candidate", "expected": 2, "status": "success" if verdict_ok else "assertion_failure", "exit_code": 0,
              "passed": 2 if verdict_ok else 1, "failed": 0 if verdict_ok else 1, "results": res(verdict_ok),
              "summary_line": "SUMMARY candidate", "out_file": "candidate.out",
              "overlays": [{"batch": "comms", "file": "std/user.c", "sha256": "a" * 64},
                           {"batch": "death", "file": "std/user.c", "sha256": "b" * 64},
                           {"batch": "pets", "file": "std/pet.c", "sha256": "c" * 64}]}]
    rep = {"runner_version": "2", "suite": suite, "title": s["title"], "run_id": r_id, "run_dir": str(d),
           "candidate": s["candidate"], "script": s["script"], "script_sha256": rs.sha(rs.script_of(s)),
           "suite_version": "x", "candidate_hashes": ch, "started": started or rs.now(), "finished": rs.now(),
           "elapsed_s": 5, "status": status or ("success" if verdict_ok else "assertion_failure"), "exit_status": 0,
           "modes": modes, "worker_pid": running_pid, "child_pgid": None}
    if identity: rep |= {"identity_sources": srcs, "identity": rs.identity_of(rep["script_sha256"], ch, srcs)}
    if status == "running": rep["finished"] = None
    if status == "setup_failure":
        rep["modes"][1]["status"] = "setup_failure"; rep["modes"][1]["note"] = "incomplete: 0 of 2 assertions reported"
    (d / "report.json").write_text(json.dumps(rep))
    (d / "summary.txt").write_text("summary of " + r_id + " contact admin@example.org from 192.168.1.20\n")
    (d / "runner.log").write_text("worker log\n")
    (d / "candidate.out").write_text("isolated True lo\nlogin with password fx0123456789ab\nRESULT PASS C01 first :: ok\n"
                                     "SETUP FAILURE (not a gameplay result): example\nssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIOMqqnkVzrm0SdG6UOoqKLsabgH5C9okWi0dh2l9GKJl user@host\n")
    (d / "unpatched.out").write_text("unpatched output\n")
    if fixture:
        fx = d / "candidate" / "tpfix"
        (fx / "bin").mkdir(parents=True); (fx / "bin/driver.out").write_text("driver ok\n")
        (fx / "lib/log/errors").mkdir(parents=True); (fx / "lib/log/runtime").write_text("runtime\n'cmd_hook' at /secure/save/users/p/pta (/std/living.c) at line 153\n"
                                            "save to /home/u/lib/secure/save/accounts/realuser.o failed; key /home/u/.ssh/id_ed25519\n")
        (fx / "lib/log/errors/std").write_text("error in std/user.c line 10\n")
        (fx / "lib/secure/save/users/p").mkdir(parents=True); (fx / "lib/secure/save/users/p/pta.o").write_text("#/std/user.c\npassword \"SECRETHASH\"\n")
        (fx / "lib/secure/save/postal").mkdir(parents=True); (fx / "lib/secure/save/postal/pta.o").write_text("MAILBODY private\n")
        (fx / ".ssh").mkdir(); (fx / ".ssh/id_ed25519").write_text("-----BEGIN OPENSSH PRIVATE KEY-----\nKEYDATA\n-----END OPENSSH PRIVATE KEY-----\n")
    return r_id, d

def requests(reqs):
    rs.RUNLIST.write_text(json.dumps({"version": 2, "requests": reqs}))
    return {r["id"]: r for r in rs.request_states()}

def req(i, suite, **kw): return {"id": i, "suite": suite, "title": f"Request {i}", "reason": "because"} | kw

# ---------------------------------------------------------------- requests
st = requests([req("ra", "sa"), req("rb", "sb", requires=["ra"]), req("rc", "sc", hold="harness correction pending"),
               req("rd", "sd", requires=["rc"]), req("old", "se", status="superseded", superseded_by="ra")])
check("P01 an unrun request is ready and must run now", st["ra"]["state"] == "ready" and st["ra"]["run_now"], st["ra"])
check("P02 a request whose prerequisite is ready waits for it (runs after it), it is not ready on its own",
      st["rb"]["state"] == "waiting" and st["rb"]["waiting_on"] == ["ra"], st["rb"])
check("P03 a hold keeps a request blocked with Claude's reason", st["rc"]["state"] == "blocked" and "harness correction" in st["rc"]["state_detail"])
check("P04 a request needing a blocked request is blocked too", st["rd"]["state"] == "blocked" and not st["rd"]["run_now"], st["rd"])
check("P05 a superseded request is marked superseded and never runs", st["old"]["state"] == "superseded" and not st["old"]["current"] and not st["old"]["run_now"])
check("P06 the old 'runlist' verb lists only current requests (Studio 0.8.0)", [r["suite"] for r in rs.runlist()] == ["sa", "sb", "sc", "sd"],
      [r["suite"] for r in rs.runlist()])

rs.RUNLIST.write_text(json.dumps({"version": 2, "batch": ["rb"], "requests": [req("ra", "sa", name="Plain A", summary="What changed in A."), req("rb", "sb", requires=["ra"])]}))
bt = {r["id"]: r for r in rs.request_states()}
check("P10 the batch decides what Ready to Test shows; a request outside it stays available as a prerequisite",
      not bt["ra"]["in_batch"] and bt["rb"]["in_batch"] and bt["rb"]["waiting_on"] == ["ra"] and bt["ra"]["name"] == "Plain A"
      and bt["ra"]["summary"] == "What changed in A." and bt["rb"]["name"] == "Request rb", bt)
ra_id, ra_dir = make_run("sa", verdict_ok=True)
st = requests([req("ra", "sa"), req("rb", "sb", requires=["ra"])])
check("P07 a pass on the current code satisfies the request; it is not rerun",
      st["ra"]["state"] == "passed" and st["ra"]["satisfied_by"]["run_id"] == ra_id and not st["ra"]["run_now"], st["ra"])
check("P08 once its prerequisite passed, the dependent is ready", st["rb"]["state"] == "ready", st["rb"])
(tmp / "worktrees/cand-a/lib/x.c").write_text("int a_changed;")
st = requests([req("ra", "sa")])
check("P09 a pass on older code (candidate changed since) is stale and does not satisfy", st["ra"]["state"] == "ready", st["ra"])
(tmp / "worktrees/cand-a/lib/x.c").write_text("int a;")
make_run("sa", verdict_ok=False)
st = requests([req("ra", "sa")])
check("P10 a newer failed run does not hide the older qualifying pass (the code did not change)", st["ra"]["state"] == "passed")
st_ = requests([req("rf", "sf")]); make_run("sf", verdict_ok=False); st = requests([req("rf", "sf")])
check("P11 a failed run on the current code is 'failed', not satisfied and not queued again", st["rf"]["state"] == "failed" and not st["rf"]["run_now"], st["rf"])
make_run("se", status="setup_failure", verdict_ok=False)
st = requests([req("re", "se")])
check("P12 a setup failure is 'needs review': no gameplay verdict, not queued blindly", st["re"]["state"] == "needs_review" and not st["re"]["run_now"], st["re"])
st = requests([req("re", "se", not_before="2099-01-01T00:00:00+00:00")])
check("P13 not_before makes earlier runs not count (a corrected request becomes ready)", st["re"]["state"] == "ready", st["re"])
# shared identity source: a change in another worktree makes an earlier pass stale
make_run("sb", verdict_ok=True)
st = requests([req("rb", "sb")])
check("P14 identity covers declared extra sources: pass counts while they are unchanged", st["rb"]["state"] == "passed", st["rb"])
(tmp / "worktrees/shared/lib/s.c").write_text("int s2;")
st = requests([req("rb", "sb")])
check("P15 ... and is stale once an extra source changed", st["rb"]["state"] == "ready", st["rb"])
# legacy run (no recorded identity): matches by recorded hashes and file times only
legacy_id, _ = make_run("sb", verdict_ok=True, identity=False, started="2000-01-01T00:00:00+00:00")
st = requests([req("rb", "sb")])
check("P16 a legacy pass started before an extra source changed does not satisfy", st["rb"]["state"] == "ready", st["rb"])
legacy2, _ = make_run("sb", verdict_ok=True, identity=False, started="2099-01-01T00:00:00+00:00")
st = requests([req("rb", "sb")])
check("P17 a legacy pass whose sources are older than its start satisfies, and says how",
      st["rb"]["state"] == "passed" and "file times" in st["rb"]["satisfied_by"]["how"], st["rb"])
# an active run is reported as running (attach, never start another)
dummy = subprocess.Popen([sys.executable, "-c", "import time,sys; time.sleep(60)", "_worker", "PLACEHOLDER"])
act_id, act_dir = make_run("sc", status="running", running_pid=dummy.pid)
dummy.kill(); dummy.wait()
dummy = subprocess.Popen([sys.executable, "-c", "import time,sys; time.sleep(60)", "_worker", act_id])
r = json.loads((act_dir / "report.json").read_text()); r["worker_pid"] = dummy.pid; (act_dir / "report.json").write_text(json.dumps(r))
st = requests([req("rc", "sc"), req("rx", "sd", requires=["rc"])])
check("P18 a request with an active run is 'running' with that run id", st["rc"]["state"] == "running" and st["rc"]["active_run"]["run_id"] == act_id, st["rc"])
check("P19 its dependent waits for it", st["rx"]["state"] == "waiting", st["rx"])

# ---------------------------------------------------------------- delivery
res = rs.deliver_run(act_dir)
check("D01 an active run is never delivered: pending, nothing written", res["state"] == "pending" and not (tmp / "test-reports/runs" / act_id).exists(), res)
dummy.kill(); dummy.wait()
res = rs.deliver_run(ra_dir)
out = Path(res["path"])
check("D02 a finished run is saved under test-reports/runs/<run id>/", res["state"] == "saved" and out == tmp / "test-reports/runs" / ra_id and (out / "manifest.json").is_file(), res)
names = sorted(str(p.relative_to(out)) for p in out.rglob("*") if p.is_file())
print("   files:", names)
check("D03 handoff, manifest and the allowlisted artifacts are included",
      {"handoff.txt", "manifest.txt", "manifest.json", "files/report.json", "files/summary.txt", "files/candidate.out",
       "files/candidate/tpfix/lib/log/errors/std", "files/candidate/tpfix/bin/driver.out"} <= set(names), names)
blob = "\n".join((out / n).read_text(errors="replace") for n in names)
check("D04 saves, mail and SSH material are never exported", not any(x in blob for x in ("SECRETHASH", "MAILBODY", "KEYDATA")) and
      not any("secure/save" in n or ".ssh" in n for n in names), [n for n in names if "save" in n or "ssh" in n])
check("D05 credentials and contact data are redacted; failure evidence kept",
      "fx0123456789ab" not in blob and "admin@example.org" not in blob and "192.168.1.20" not in blob and "hunter2xyz" not in blob
      and "AAAAC3Nza" not in blob and "error in std/user.c line 10" in blob and "C02 second" in blob, "")
man = json.loads((out / "manifest.json").read_text())
check("D06 the manifest records missing, truncation and redactions, and candidate vs comparison modes",
      "missing" in man and any(x.get("redactions") for x in man["included"]) and
      isinstance(man["missing"], list) and any("<fixture>" in x or "crashes" in x for x in man["missing"]) and
      [m["kind"] for m in man["modes"]] == ["comparison", "candidate"] and "files/candidate.out" in man["redactions"], (man["missing"], man.get("redactions")))
check("D07 final overlaid files: the last copy of each file is named", [ (o["file"], o["batch"]) for o in man["modes"][1]["final_overlays"]] == [("std/pet.c", "pets"), ("std/user.c", "death")],
      man["modes"][1]["final_overlays"])
mt = (out / "handoff.txt").stat().st_mtime_ns
res2 = rs.deliver_run(ra_dir)
check("D08 a second delivery says 'already saved' and rewrites nothing", res2["state"] == "saved" and res2["already"] and (out / "handoff.txt").stat().st_mtime_ns == mt, res2)
sf_id, sf_dir = make_run("sd", status="setup_failure", verdict_ok=False)
fail_id, fail_dir = make_run("sf", verdict_ok=False)
# symlink safety
evil = tmp / "evil"; evil.mkdir()
(tmp / "test-reports/runs" / sf_id).symlink_to(evil)
try: rs.deliver_run(sf_dir); refused = False
except rs.ReportError: refused = True
check("D09 a symlink planted at a run's report folder is refused; nothing written through it", refused and not any(evil.iterdir()))
(tmp / "test-reports/runs" / sf_id).unlink()
# privacy: private paths become placeholders everywhere a report goes; evidence around them is kept
allrep = "\n".join(p.read_text(errors="replace") for p in out.rglob("*") if p.is_file())
ho = rs.handoff_text(ra_dir)
check("D10 player save, mail, account and SSH paths are replaced by placeholders (no user or file name) in the run report and the handoff verb",
      "secure/save" not in allrep and ".ssh" not in allrep and "realuser" not in allrep and "[player-save-path]" in allrep and "[mail-path]" in allrep
      and "[account-save-path]" in allrep and "[ssh-path]" in allrep and "(/std/living.c) at line 153" in allrep and "secure/save" not in ho and "[mail-path]" in ho,
      [l for l in allrep.splitlines() if "save" in l][:5])
art = rs.artifacts(ra_dir)
check("D11 the artifacts verb (Studio's Export Review Bundle source) is redacted the same way and says so",
      "secure/save" not in json.dumps(art) and any(f.get("runner_redaction_rules", {}).get("player save path") for f in art["files"]))
mf = out / "manifest.json"; m0 = json.loads(mf.read_text()); m0.pop("redaction_policy"); m0.pop("report_revision")
os.chmod(mf, 0o640); mf.write_text(json.dumps(m0)); (out / "old-marker.txt").write_text("policy 1 copy")
run_before = sorted((p.name, p.read_bytes()) for p in ra_dir.rglob("*") if p.is_file())
res3 = rs.deliver_run(ra_dir); m3 = json.loads(mf.read_text())
check("D12 a report saved under the older policy is regenerated under the same run id with a revision marker; the run's own files are untouched",
      res3["regenerated"] and res3["revision"] == 2 and m3["report_revision"] == 2 and "revision 2" in (out / "manifest.txt").read_text()
      and not (out / "old-marker.txt").exists() and not any(p.name.startswith(".replaced-") for p in out.parent.iterdir())
      and sorted((p.name, p.read_bytes()) for p in ra_dir.rglob("*") if p.is_file()) == run_before, res3)
check("D13 the regenerated report is delivered once (a further call says already saved)", rs.deliver_run(ra_dir)["already"])
# queue report
payload = {"queue_id": "q-20261123-120000-abcdef", "event": "finished", "items": [
    {"request_id": "ra", "suite": "sa", "run_id": ra_id, "state": "passed"},
    {"request_id": "rd", "suite": "sd", "run_id": sf_id, "state": "setup failure"},
    {"request_id": "rf", "suite": "sf", "run_id": fail_id, "state": "failed"},
    {"request_id": "rc", "suite": "sc", "run_id": act_id, "state": "running"},
    {"request_id": "rx", "suite": "sb", "run_id": None, "state": "blocked", "note": "needs rc to pass first"}]}
# the 'active' run's worker is gone now: refresh() reports it as a setup failure (runner disappeared), never as a pass
q = rs.deliver_queue(payload)
txt = Path(q["path"]).read_text()
print("   combined:", q["path"])
check("Q01 the combined report names every queued item and its final or unfinished state",
      all(x in txt for x in (ra_id, sf_id, fail_id, act_id, "No run: BLOCKED (needs rc to pass first)")) and "NOT all requested tests passed" in txt, txt[:1500])
check("Q02 setup failure stays distinct from assertion failure; comparison modes never count as failures",
      "SETUP FAILURE (no gameplay verdict)" in txt and "CANDIDATE ASSERTION FAILURE" in txt and "Comparison mode unpatched" in txt and "FAIL C02 second" in txt, "")
check("Q03 each finished run's own report was saved once and referenced; since 1.8.3 (owner rule 2026-11-30) the queue folder also holds each run's raw logs",
      (tmp / "test-reports/runs" / sf_id / "manifest.json").is_file() and "Full report: test-reports/runs/" in txt and
      (Path(q["folder"]) / "runs" / ra_id / "candidate.out").is_file(), "")
qf = Path(q["folder"]); man = json.loads((qf / "manifest.json").read_text())
facts = {x["run_id"]: x for x in man["runs"]}
check("Q12 the revision folder has combined.txt, manifest.json (runner version and hash, every run with its modes, pass counts, timestamps, identity) and each finished run's raw mode logs",
      (qf / "combined.txt").is_file() and man["runner_version"] == rs.RUNNER_VERSION and len(man["runner_sha256"]) == 64
      and set(facts) == {ra_id, sf_id, fail_id, act_id} and facts[ra_id]["modes"][1]["passed"] == 2 and facts[ra_id]["modes"][1]["expected"] == 2
      and facts[fail_id]["verdict"] == "failed" and facts[ra_id]["started"] and facts[ra_id]["identity"]
      and (qf / "runs" / ra_id / "unpatched.out").is_file() and (qf / "runs" / fail_id / "candidate.out").is_file(), json.dumps(man)[:600])
check("Q12b manifest.json carries each run's baseline comparison as the status output computes it (baseline_info)",
      facts[ra_id]["baseline"] == [{"mode": x.get("mode"), "passed": x.get("passed"), "expected_pass": x.get("expected_pass"), "matches": x.get("matches")}
                                   for x in rs.baseline_info(rs.refresh(tmp / rs.SUITES["sa"]["candidate"] / "run" / ra_id))], facts[ra_id]["baseline"])
check("Q13 the game error logs the run's fixture wrote are in the folder (runs/<id>/errors/...)",
      (qf / "runs" / ra_id / "errors" / "candidate/tpfix/lib/log/errors/std").read_text().startswith("error in std/user.c line 10"),
      [str(p.relative_to(qf)) for p in qf.rglob("*") if p.is_file()][:20])
listed = {f["path"]: f for f in man["files"]}
on_disk = {str(p.relative_to(qf)) for p in qf.rglob("*") if p.is_file() and p.name != "manifest.json"}
check("Q14 manifest.json lists every other file of the folder with its size and sha256, and they match",
      set(listed) == on_disk and all(hashlib.sha256((qf / n).read_bytes()).hexdigest() == listed[n]["sha256"] and (qf / n).stat().st_size == listed[n]["size"] for n in on_disk),
      sorted(on_disk ^ set(listed)))
alltext = "".join(p.read_text(errors="replace") for p in qf.rglob("*") if p.is_file())
check("Q15 the copied logs are redacted like every report (no fixture password, no SSH key, no save path)",
      "fx0123456789ab" not in alltext and "AAAAC3NzaC1lZDI1NTE5AAAA" not in alltext and "secure/save" not in alltext, "")
ql = json.loads((tmp / "test-reports/queues" / payload["queue_id"] / "latest.json").read_text())
check("Q16 latest.json (root and per queue) names the revision folder", ql["folder"] == q["folder"] and json.loads((tmp / "test-reports/latest.json").read_text())["folder"] == q["folder"], ql)
lt = json.loads((tmp / "test-reports/latest.json").read_text())
check("Q04 latest.json and LATEST.txt point to the new combined report; index lists it", lt["path"] == q["path"] and
      (tmp / "test-reports/LATEST.txt").read_text().startswith("Latest combined report: " + q["path"]) and q["path"] in (tmp / "test-reports/index.txt").read_text())
q2 = rs.deliver_queue(payload)
check("Q05 delivering the same queue again saves nothing new (already saved)", q2["already"] and q2["path"] == q["path"], q2)
payload2 = dict(payload, event="stopped")
q3 = rs.deliver_queue(payload2)
check("Q06 a changed queue report becomes a new revision; the earlier one is preserved",
      q3["rev"] == 2 and Path(q["path"]).is_file() and Path(q3["path"]).is_file() and q3["path"] != q["path"], q3)
qp = rs.deliver_queue(dict(payload, event="progress", client="AetherMUD Studio 1.8.3; rm -rf /"))
mp = json.loads((Path(qp["folder"]) / "manifest.json").read_text())
check("Q17 a 'progress' upload (after each run) is accepted as a new revision; the client name is kept, stripped to safe characters",
      qp["rev"] == 3 and mp["event"] == "progress" and mp["client"] == "AetherMUD Studio 1.8.3 rm -rf " and "folder" in qp, mp.get("client"))
lr = rs.latest_report()
check("Q07 latest-report returns the newest path and its text", lr["state"] == "saved" and lr["path"] == qp["path"] and "queue q-20261123" in lr["text"])
pointers = "".join((tmp / "test-reports" / n).read_text() for n in ("LATEST.txt", "latest.json", "index.txt", "index.json"))
check("Q07b the combined report, LATEST.txt and the indexes carry no private paths", "secure/save" not in txt + lr["text"] + pointers and "[mail-path]" in txt)
# an obsolete run carried into a later queue (no request id, started earlier) next to its replacement
requests([req("ra", "sa"), req("rf", "sf")])
old_id, _ = make_run("sf", verdict_ok=False, started="2026-11-23T08:00:00+00:00")
new_id, _ = make_run("sf", verdict_ok=True)
qh = rs.deliver_queue({"queue_id": "q-20261123-130000-abcdef", "event": "finished", "items": [
    {"request_id": "", "suite": "sf", "run_id": old_id, "state": "failed"},
    {"request_id": "rf", "suite": "sf", "run_id": new_id, "state": "passed"},
    {"request_id": "ra", "suite": "sa", "run_id": ra_id, "state": "passed"}]})
th = Path(qh["path"]).read_text(); jh = json.loads((Path(qh["path"]).parent / "combined.json").read_text())
check("Q10 a superseded earlier run is excluded from the current-request aggregate (2 of 2 passed)",
      "2 of 2 passed" in th and "NOT all" not in th and jh["overall"] == "2 of 2 passed", th[:900])
check("Q11 the earlier run stays listed as history with its evidence, and queue attempts are shown separately",
      f"HISTORY, replaced by {new_id}" in th and "[HISTORY: not counted]" in th and f"Run {old_id}:" in th and "FAIL C02 second" in th
      and "Queue attempts, in order (3, 1 earlier attempt(s)" in th and jh["history_runs"] == [old_id] and old_id not in jh["counted_runs"]
      and (tmp / "test-reports/runs" / old_id / "manifest.json").is_file(), th[:1600])
for bad in ({"queue_id": "../x", "items": payload["items"]}, {"queue_id": "q-20261123-120000-abcdef", "items": [{"suite": "nope", "state": "passed"}]},
            {"queue_id": "q-20261123-120000-abcdef", "items": [{"suite": "sa", "run_id": "../../etc", "state": "passed"}]},
            {"queue_id": "q-20261123-120000-abcdef", "items": [{"suite": "sa", "run_id": None, "state": "rm -rf"}]}):
    try: rs.deliver_queue(bad); ok = False
    except rs.ReportError: ok = True
    check("Q08 malformed queue payload refused: " + json.dumps(bad)[:70], ok)
# report root itself a symlink
import shutil
shutil.move(str(tmp / "test-reports"), str(tmp / "moved"))
(tmp / "test-reports").symlink_to(tmp / "moved")
try: rs.report_root(); ok = False
except rs.ReportError: ok = True
check("Q09 a symlinked report root is refused", ok)
(tmp / "test-reports").unlink(); shutil.move(str(tmp / "moved"), str(tmp / "test-reports"))
# CLI: a delivery failure answers 'failed' with exit 3 and never touches the run report
fail_id, fail_dir = make_run("sf", verdict_ok=False)
before = (fail_dir / "report.json").read_bytes()
os.chmod(tmp / "test-reports/runs", 0o500)
try:
    try: rs.deliver_run(fail_dir); failed = False
    except (OSError, rs.ReportError): failed = True
finally: os.chmod(tmp / "test-reports/runs", 0o750)
check("Q10 a report write failure raises (shown as 'save failed') and leaves the run's own result untouched",
      failed and (fail_dir / "report.json").read_bytes() == before and rs.verdict(rs.load(fail_dir)) == "failed")
res = rs.deliver_run(fail_dir)
check("Q11 retrying the delivery afterwards saves it, without rerunning anything", res["state"] == "saved" and not res["already"], res)

# ---------------------------------------------------------------- task files and readable details (2026-11-29)
requests([req("task-a", "sa", name="Task A plain name")])
ta_id, ta_dir = make_run("sa", verdict_ok=False)
res = rs.deliver_run(ta_dir)
tf = tmp / "test-reports/tasks/task-a" / f"{ta_id}.txt"
txt = tf.read_text() if tf.is_file() else ""
check("K01 delivery also writes test-reports/tasks/<task id>/<run id>.txt and LATEST.txt, named by the Run List request",
      tf.is_file() and (tf.parent / "LATEST.txt").read_text() == txt and res.get("task_file") == str(tf), res)
check("K02 the task file is plain text: task name, result word, each mode, every check, failures one block each",
      txt.startswith("Task: Task A plain name\nResult: FAILED") and "  FAIL  C02 second" in txt and txt.count("FAIL [candidate] C02 second") == 1
      and "comparison" in txt and "Full review report: test-reports/runs/" in txt, txt[:600])
check("K03 the task file is redacted like every report (no password, no save path)",
      "hunter2xyz" not in txt and "secure/save" not in txt and "<password>" in txt, txt[-400:])
c_id, c_dir = make_run("sa", status="cancelled")
rep = json.loads((c_dir / "report.json").read_text()); rep["modes"][1]["status"] = "cancelled"; (c_dir / "report.json").write_text(json.dumps(rep))
rs.deliver_run(c_dir)
ct = (tmp / "test-reports/tasks/task-a/LATEST.txt").read_text()
check("K04 a stopped run reads 'STOPPED with Stop Now, no pass or fail', and LATEST.txt follows the newest run", "Result: STOPPED with Stop Now" in ct and c_id in ct, ct[:300])
again = rs.deliver_run(ta_dir)
check("K05 delivering again keeps the run's task file as written (no rerun, no second copy)", again["already"] and tf.read_text() == txt)
sl_id, sl_dir = make_run("sa")
(tmp / "test-reports/tasks/task-a" / f"{sl_id}.txt").symlink_to(tmp / "elsewhere.txt")
r_sl = rs.deliver_run(sl_dir)
check("K06 a symlink in the task folder is refused; the delivery itself still succeeds and says so",
      r_sl["state"] == "saved" and str(r_sl.get("task_file", "")).startswith("not written") and not (tmp / "elsewhere.txt").exists(), r_sl)
dt = rs.detail_text(repr(str((["cast: You don't know the spell", "cost: PPE 56 -> 56"], {"output": "line one\nline two", "before": {}}))))
check("K07 detail_text turns a harness repr into plain lines (no quotes, no \\n, one item per line)",
      "- cast: You don't know the spell" in dt and "line two" in dt and "\\n" not in dt and "before: (none)" in dt and not dt.startswith("'"), dt)
cut = "'(\\'a\\', 1' + ' ... ' + 'tail\\nend)'"
check("K08 a cut detail that is not a literal is kept as readable text, never dropped or executed", "tail\nend" in rs.detail_text(cut), rs.detail_text(cut))
st_out = rs.decorated(ta_dir)
check("K09 status output adds detail_text to every check; report.json itself is unchanged",
      all("detail_text" in x for m in st_out["modes"] for x in m["results"]) and "detail_text" not in (ta_dir / "report.json").read_text())

shutil.rmtree(tmp, ignore_errors=True)
print(f"SUMMARY report checks {P} / {P + F}")
sys.exit(0 if F == 0 else 1)
