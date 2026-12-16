using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AetherMUDStudio.Core;

namespace AetherMUDStudio.Tasks;

/// <summary>1.4.0 (owner 2026-12-10): Run in background. Tasks (or ./studio.sh background) builds a job list, shows it,
/// takes one typed y (and a typed y to "everyone logged out?" when a job restarts the game), writes the confirmed list
/// to test-reports/background/&lt;stamp&gt;/jobs.json and hands it to a detached runner: a transient systemd user unit
/// (systemd-run --user, the same user manager that runs aethermud.service; linger keeps it alive without a login).
/// The runner is this same program (--background-run) and uses the same test queue, installer --check, test gate,
/// reboot window and install code as the Tasks page. One runner at a time (an exclusive lock file); it never starts a
/// list that was not confirmed within the last two minutes, never kills an installer, stops at the first failure and
/// writes summary.txt after every job.</summary>
public sealed record BgJob(string Kind, string Name, bool Restarts, IReadOnlyList<string> TestIds, string Plan, string ScriptSha)
{
    public const string Tests = "tests", Install = "install";
    public string Text => Kind == Tests
        ? $"Run the test{(TestIds.Count == 1 ? "" : "s")}: {string.Join(", ", TestIds)}"
        : $"Install {Name}" + (Restarts ? " (stops and starts the game; runs last)" : " (no game restart)") +
          (TestIds.Count > 0 ? $" (needs {string.Join(", ", TestIds)})" : "");

    public JsonObject ToJson() => new()
    {
        ["kind"] = Kind, ["name"] = Name, ["restarts"] = Restarts, ["plan"] = Plan, ["script_sha"] = ScriptSha,
        ["test_ids"] = new JsonArray(TestIds.Select(t => (JsonNode)JsonValue.Create(t)!).ToArray()),
    };

    public static BgJob? FromJson(JsonNode? n)
    {
        if (n is not JsonObject o) return null;
        var kind = o["kind"]?.ToString() ?? "";
        if (kind is not (Tests or Install)) return null;
        var ids = (o["test_ids"] as JsonArray)?.Select(x => x?.ToString() ?? "").Where(x => x != "").ToList() ?? new();
        var name = o["name"]?.ToString() ?? "";
        if (kind == Install && !InstallCatalog.NameRe.IsMatch(name)) return null;
        return new BgJob(kind, name, o["restarts"]?.GetValue<bool>() ?? true, ids, o["plan"]?.ToString() ?? "all", o["script_sha"]?.ToString() ?? "");
    }
}

public sealed class BgPaths(string root, string state)
{
    public string Root => root;
    public string State => state;
    public string Reports => Path.Combine(root, "test-reports", "background");
    public string Lock => Path.Combine(state, "background.lock");
    public string Current => Path.Combine(state, "background-current.json");
    public string StopFile => Path.Combine(state, "background.stop");
    public static readonly Regex StampRe = new(@"^\d{8}-\d{6}$");
}

public static class BgPlanner
{
    public static readonly string[] Kinds = { "overnight", "tests", "test-install" };

    /// <summary>The installer's own header line "# restart-count: N" (every installer since 2026-12-07 has it).
    /// No such line: treated as restarting the game (asked about, and run last).</summary>
    public static int? RestartCount(string script)
    {
        try
        {
            foreach (var l in File.ReadLines(script).Take(80))
            {
                var m = Regex.Match(l, @"^#\s*restart-count:\s*(\d+)\s*$");
                if (m.Success) return int.Parse(m.Groups[1].Value);
            }
        }
        catch { }
        return null;
    }

    /// <summary>1.4.1: the batches an installer needs installed first, from its header lines "# REQUIRES <name> ..."
    /// (workroomcoding, workroomdomain, workroomadmin need workroomrp; apprenticeadmin needs workroomadmin).</summary>
    public static List<string> Requires(string script)
    {
        var r = new List<string>();
        try
        {
            foreach (var l in File.ReadLines(script).Take(80))
            {
                var m = Regex.Match(l, @"^#\s*REQUIRES\s+([a-z0-9]+(?:-[a-z0-9]+)*)");
                if (m.Success && !r.Contains(m.Groups[1].Value)) r.Add(m.Groups[1].Value);
            }
        }
        catch { }
        return r;
    }

    /// <summary>Builds the job list. runAllIds: the test ids Run All would start now; runThisIds: the ids Run This would
    /// start for one request (the request and any prerequisite). Returns the jobs, the lines saying what was left out,
    /// and a refusal (null when there is something to do).</summary>
    public static (List<BgJob> Jobs, List<string> LeftOut, string? Why) Build(string kind, string? name,
        IReadOnlyList<TestRequest> all, IReadOnlyList<Installer> installers, ISet<string> live,
        IReadOnlyList<string> runAllIds, Func<string, IReadOnlyList<string>> runThisIds)
    {
        var jobs = new List<BgJob>(); var left = new List<string>();
        BgJob InstallJob(Installer i) => new(BgJob.Install, i.Name, RestartCount(i.Script) != 0, Requires(i.Script), "", i.Sha);
        switch (kind)
        {
            case "tests":
                if (runAllIds.Count == 0) return (jobs, left, "Nothing to run: every test in the batch already has a result on the current version.");
                jobs.Add(new BgJob(BgJob.Tests, "run-all", false, runAllIds.ToList(), "all", ""));
                return (jobs, left, null);
            case "test-install":
                {
                    var i = installers.FirstOrDefault(x => x.Name == name);
                    if (i == null) return (jobs, left, $"{name} is not on the installer list.");
                    if (live.Contains(i.Name)) return (jobs, left, $"{name} is already live.");
                    var req = TestGates.RequestFor(i.Name, all);
                    if (req != null && req.State != "passed")
                    {
                        var ids = runThisIds(req.Id);
                        if (ids.Count == 0) return (jobs, left, $"The test {req.Id} cannot run now (state: {req.StateWord}).");
                        jobs.Add(new BgJob(BgJob.Tests, req.Id, false, ids.ToList(), "this", ""));
                    }
                    jobs.Add(InstallJob(i));
                    return (jobs, left, null);
                }
            case "overnight":
                {
                    if (runAllIds.Count > 0) jobs.Add(new BgJob(BgJob.Tests, "run-all", false, runAllIds.ToList(), "all", ""));
                    var willRun = new HashSet<string>(runAllIds);
                    var plain = new List<BgJob>(); var restart = new List<BgJob>();
                    foreach (var i in installers)
                    {
                        if (live.Contains(i.Name)) continue;
                        var req = TestGates.RequestFor(i.Name, all);
                        if (req != null && req.State != "passed" && !willRun.Contains(req.Id))
                        { left.Add($"{i.Name}: left out, its test {req.Id} is {req.StateWord} and is not in this run."); continue; }
                        var missing = Requires(i.Script).FirstOrDefault(d => !live.Contains(d) && left.Any(l => l.StartsWith(d + ":")));
                        if (missing != null) { left.Add($"{i.Name}: left out, it needs {missing}, which is left out."); continue; }
                        (RestartCount(i.Script) != 0 ? restart : plain).Add(InstallJob(i));
                    }
                    jobs.AddRange(plain); jobs.AddRange(restart);
                    if (jobs.Count == 0) return (jobs, left, "Nothing to do: no test needs a result and nothing on the installer list is waiting.");
                    return (jobs, left, null);
                }
        }
        return (jobs, left, $"Unknown kind '{kind}'. Use overnight, tests or test-install <name>.");
    }

    public static string ConfirmText(string kind, List<BgJob> jobs, List<string> left)
    {
        var lines = string.Join("\n", jobs.Select((j, n) => $"  {n + 1}. {j.Text}"));
        return $"Run in background ({kind}): {jobs.Count} job(s), in this order, one at a time:\n\n{lines}\n" +
               (left.Count > 0 ? "\nNot included:\n" + string.Join("\n", left.Select(l => "  " + l)) + "\n" : "") +
               "\nThe runner keeps going when this terminal, SSH or your PC goes away. A failed test or install skips only that batch and the " +
               "batches that need it; everything else still installs. Every install runs its --check first and makes its own backup. " +
               "A batch that stops and starts the game runs last, only if every install before it succeeded and the game is up; it waits up " +
               "to 60 minutes for everyone to log out. Only a failed restart install, or a game that is not up after it, stops the run. " +
               "Result: test-reports/background/<stamp>/summary.txt; ./studio.sh status shows progress from any terminal.";
    }
}

public sealed record GameState(bool Up, int Connections, string Raw)
{
    public static GameState Parse(string statusOut)
    {
        var up = statusOut.Contains("[mud] RUNNING");
        var m = Regex.Match(statusOut, @"\[mud\] Connections:\s*(\d+)");
        return new GameState(up, m.Success ? int.Parse(m.Groups[1].Value) : 0, statusOut.Trim());
    }
}

/// <summary>What the runner needs from the tests; the real one wraps ReadyToTest, the self-test fakes it.</summary>
public interface IBgTests
{
    Task<string?> Refresh();
    IReadOnlyList<TestRequest> All { get; }
    Task<bool> AnyRunActive();
    /// <summary>Starts the confirmed tests (plan "all" = Run All, "this" = Run This of TestIds[0]) and waits until they
    /// ended and their reports are saved. Returns null, or why it did not run them.</summary>
    Task<string?> RunAndWait(BgJob job, Func<bool> stopRequested, Action<string> log);
}

public sealed class BgTests(ReadyToTest tests, IQueueRunner runner, Func<TimeSpan, Task> sleep) : IBgTests
{
    public Task<string?> Refresh() => tests.Refresh();
    public IReadOnlyList<TestRequest> All => tests.AllRequests;

    public async Task<bool> AnyRunActive()
    {
        var r = await runner.Active();
        return !r.ConnectionOk || r.Json() is not JsonArray a || a.Count > 0;
    }

    public async Task<string?> RunAndWait(BgJob job, Func<bool> stopRequested, Action<string> log)
    {
        if (await tests.Refresh() is { } err) return err;
        var plan = job.Plan == "this" ? tests.PlanRunThis(job.Name) : tests.PlanRunAll();
        var extra = plan.Run.Select(r => r.Id).Where(id => !job.TestIds.Contains(id)).ToList();
        if (extra.Count > 0) return $"the test batch changed since you confirmed (not confirmed: {string.Join(", ", extra)}); nothing was started";
        if (plan.Empty) { log("Nothing to run: these tests already have a result on the current version."); return null; }
        log(tests.Start(plan, approved: true));
        string? last = null; var stopSent = false;
        while (tests.Running)
        {
            if (!stopSent && stopRequested()) { log("Stop requested: " + tests.StopAfterCurrent()); stopSent = true; }
            await tests.Tick();
            var cur = tests.NowAndNext().Current;
            var now = cur != null ? $"Now running: {cur.Title} ({cur.StateWord})" : null;
            if (now != null && now != last) { log(now); last = now; }
            await sleep(TimeSpan.FromSeconds(5));
        }
        for (var n = 0; n < 60 && tests.Report().State == ReadyToTest.ReportState.Saving; n++) { await tests.Tick(); await sleep(TimeSpan.FromSeconds(5)); }
        log(tests.Report().Text);
        return await tests.Refresh();
    }
}

public static class BgLock
{
    /// <summary>The runner holds this open with FileShare.None for its whole life (.NET takes an exclusive flock).</summary>
    public static FileStream? TryTake(string path)
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(path)!); return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { return null; }
    }

    public static bool Held(string path)
    {
        if (!File.Exists(path)) return false;
        using var f = TryTake(path);
        return f == null;
    }
}

public static class BgStatus
{
    /// <summary>The status file, only when it names a run folder of this project (anything else is ignored).</summary>
    public static JsonObject? ReadCurrent(BgPaths p)
    {
        try
        {
            var o = JsonNode.Parse(File.ReadAllText(p.Current)) as JsonObject;
            var d = o?["dir"]?.ToString();
            return d != null && Path.GetDirectoryName(Path.GetFullPath(d)) == Path.GetFullPath(p.Reports) ? o : null;
        }
        catch { return null; }
    }

    /// <summary>One line for Tasks and ./studio.sh status.</summary>
    public static string Line(BgPaths p)
    {
        var c = ReadCurrent(p);
        if (BgLock.Held(p.Lock))
            return c == null ? "Background: a run is starting." :
                $"Background: running job {c["job"]} of {c["total"]} ({c["text"]}) since {c["started_local"]}. Summary so far: {c["summary"]}";
        if (c == null) return "Background: no run yet.";
        if (c["done"]?.GetValue<bool>() != true)
            return $"Background: the run {c["stamp"]} ended without finishing (runner gone). Read {c["summary"]}";
        return $"Background: last run {c["stamp"]}: {c["result"]}. Summary: {c["summary"]}";
    }

    /// <summary>Why a new background run may not start now, or null.</summary>
    public static string? StartBlocker(BgPaths p, bool testRunActive, bool installerRunning)
    {
        if (BgLock.Held(p.Lock)) return "A background run is already active. ./studio.sh status shows it; ./studio.sh stop-background stops it after the current job.";
        if (testRunActive) return "A test is running now. Start the background run when it has ended.";
        if (installerRunning) return "An installer is running now. Start the background run when it has ended.";
        return null;
    }

    public static bool InstallerRunning()
    {
        try
        {
            var psi = new ProcessStartInfo("pgrep", new[] { "-f", "scripts/apply-[a-z0-9-]+\\.sh" }) { RedirectStandardOutput = true, UseShellExecute = false };
            using var pr = Process.Start(psi)!;
            pr.StandardOutput.ReadToEnd(); pr.WaitForExit(5000);
            return pr.ExitCode == 0;
        }
        catch { return false; }
    }

    public static string RequestStop(BgPaths p)
    {
        var c = ReadCurrent(p);
        if (!BgLock.Held(p.Lock) || c?["stamp"]?.ToString() is not { } stamp) return "No background run is active.";
        File.WriteAllText(p.StopFile, stamp + "\n");
        return $"Stop requested for background run {stamp}: the job running now finishes (a running test finishes, an installer is never interrupted), nothing after it starts.";
    }
}

/// <summary>Writes the confirmed list and starts the detached runner.</summary>
public static class BgLaunch
{
    public static string NewStamp(DateTime now) => now.ToString("yyyyMMdd-HHmmss");

    public static JsonObject JobsFile(string stamp, string token, string kind, IReadOnlyList<BgJob> jobs, bool loggedOut, DateTime utc) => new()
    {
        ["stamp"] = stamp, ["token"] = token, ["kind"] = kind, ["state"] = "confirmed",
        ["confirmed_utc"] = utc.ToString("o"), ["logged_out_confirmed"] = loggedOut,
        ["jobs"] = new JsonArray(jobs.Select(j => (JsonNode)j.ToJson()).ToArray()),
    };

    /// <summary>The unit gets the state folder explicitly: the user manager does not pass this terminal's environment
    /// on, and the runner must use the same install log, lock and status file as the Tasks that confirmed it.</summary>
    public static List<string> UnitArgs(string root, string stamp, string dotnet, string dll, string dir, string token, string stateHome) => new()
    {
        "--user", "--unit=aethermud-bg-" + stamp, "--collect", "--property=KillMode=process", "--quiet",
        "--working-directory=" + root, "--setenv=AETHERMUD_ROOT=" + root, "--setenv=XDG_STATE_HOME=" + stateHome, "--",
        dotnet, dll, "--background-run", dir, token,
    };

    /// <summary>Writes jobs.json and starts the unit. Returns (ok, message).</summary>
    public static (bool Ok, string Msg) Start(BgPaths p, string kind, IReadOnlyList<BgJob> jobs, bool loggedOut)
    {
        var stamp = NewStamp(DateTime.Now);
        var dir = Path.Combine(p.Reports, stamp);
        if (Directory.Exists(dir)) return (false, "A background folder with this time stamp exists; try again in a second.");
        Directory.CreateDirectory(dir);
        var token = Guid.NewGuid().ToString("N");
        File.WriteAllText(Path.Combine(dir, "jobs.json"), JobsFile(stamp, token, kind, jobs, loggedOut, DateTime.UtcNow).ToJsonString(new() { WriteIndented = true }));
        var dotnet = Environment.ProcessPath ?? "dotnet";
        var dll = typeof(BgLaunch).Assembly.Location;
        try
        {
            var psi = new ProcessStartInfo("systemd-run") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, WorkingDirectory = p.Root };
            foreach (var a in UnitArgs(p.Root, stamp, dotnet, dll, dir, token, Path.GetDirectoryName(p.State)!)) psi.ArgumentList.Add(a);
            using var pr = Process.Start(psi)!;
            var err = pr.StandardError.ReadToEnd(); pr.StandardOutput.ReadToEnd();
            pr.WaitForExit(30_000);
            if (pr.ExitCode != 0) return (false, "The background runner did not start (systemd-run: " + err.Trim() + "). Nothing ran.");
        }
        catch (Exception e) { return (false, "The background runner did not start: " + e.Message + ". Nothing ran."); }
        for (var n = 0; n < 20; n++)
        {
            Thread.Sleep(500);
            if (BgStatus.ReadCurrent(p)?["stamp"]?.ToString() == stamp) break;
        }
        return (true, $"Background run {stamp} started (unit aethermud-bg-{stamp}). You can close this terminal. " +
                      $"Progress: ./studio.sh status. Result: test-reports/background/{stamp}/summary.txt");
    }
}

/// <summary>The detached runner. Every dependency is passed in so the self-test drives it with fakes.
/// 1.4.1 (owner 2026-12-10): a failed test or install skips only that batch and the batches that need it (REQUIRES);
/// the rest still installs in list order. A restart batch runs last, only if no install before it failed and the game
/// is up. Only a failed restart install, or a game that is not up after it, stops the run.</summary>
public sealed class BgWorker(BgPaths p, string dir, string stamp, IBgTests tests, InstallCatalog cat, RebootWindow clock,
                             Func<Task<GameState>> game, Func<TimeSpan, Task> sleep, Func<DateTime> now)
{
    public static readonly TimeSpan MaxRebootWait = TimeSpan.FromMinutes(75), MaxLogoutWait = TimeSpan.FromMinutes(60),
                                     MaxRunWait = TimeSpan.FromMinutes(60), UpWait = TimeSpan.FromMinutes(5);
    public const string NotRun = "NOT RUN (stopped before it)";
    sealed class Row { public required BgJob Job; public string Word = NotRun; public string Detail = ""; public string File = ""; }
    readonly List<Row> _rows = new();
    readonly List<string> _installed = new();
    readonly List<(string Name, string Why)> _skipped = new(), _failed = new();
    readonly List<string> _failedTests = new();
    string _result = "running", _next = "";
    DateTime _started;
    GameState? _lastGame;

    public string SummaryPath => Path.Combine(dir, "summary.txt");
    bool StopRequested()
    {
        try { return File.Exists(p.StopFile) && File.ReadAllText(p.StopFile).Trim() == stamp; } catch { return false; }
    }

    /// <summary>Validates the confirmed list; returns the jobs or why it refuses (nothing runs then).</summary>
    public static (List<BgJob>? Jobs, string? Why) Validate(string jobsJson, string token, string stamp, DateTime utcNow)
    {
        JsonObject? o;
        try { o = JsonNode.Parse(jobsJson) as JsonObject; } catch { o = null; }
        if (o == null) return (null, "jobs.json is not readable");
        if (o["token"]?.ToString() != token) return (null, "the token does not match the confirmed list");
        if (o["stamp"]?.ToString() != stamp) return (null, "the folder is not the confirmed list's");
        if (o["state"]?.ToString() != "confirmed") return (null, $"the list was already used (state {o["state"]})");
        if (!DateTime.TryParse(o["confirmed_utc"]?.ToString(), null, System.Globalization.DateTimeStyles.RoundtripKind, out var t) ||
            utcNow - t.ToUniversalTime() > TimeSpan.FromMinutes(2) || utcNow < t.ToUniversalTime() - TimeSpan.FromMinutes(1))
            return (null, "the confirmation is older than two minutes; confirm again");
        var jobs = (o["jobs"] as JsonArray)?.Select(BgJob.FromJson).ToList();
        if (jobs == null || jobs.Count == 0 || jobs.Any(j => j == null)) return (null, "the job list is empty or malformed");
        if (jobs.Any(j => j!.Kind == BgJob.Install && j.Restarts) && o["logged_out_confirmed"]?.GetValue<bool>() != true)
            return (null, "a job restarts the game and 'everyone logged out' was not confirmed");
        return (jobs.Select(j => j!).ToList(), null);
    }

    void Current(int job, string text, bool done = false)
    {
        var o = new JsonObject
        {
            ["stamp"] = stamp, ["dir"] = dir, ["summary"] = SummaryPath, ["job"] = job, ["total"] = _rows.Count, ["text"] = text,
            ["pid"] = Environment.ProcessId, ["started_local"] = _started.ToString("ddd HH:mm"), ["done"] = done, ["result"] = _result,
        };
        try { var tmp = p.Current + ".tmp"; File.WriteAllText(tmp, o.ToJsonString()); File.Move(tmp, p.Current, true); } catch { }
    }

    void WriteSummary()
    {
        var s = new System.Text.StringBuilder();
        s.AppendLine($"AetherMUD background run {stamp}");
        s.AppendLine($"Started:  {_started:yyyy-MM-dd HH:mm}");
        s.AppendLine(_result == "running" ? "Finished: not yet (still running)" : $"Finished: {now():yyyy-MM-dd HH:mm}");
        s.AppendLine($"Result:   {_result}");
        s.AppendLine();
        s.AppendLine("Installed: " + (_installed.Count == 0 ? "nothing" : string.Join(", ", _installed)));
        s.AppendLine("Skipped:   " + (_skipped.Count == 0 ? "nothing" : ""));
        foreach (var (n, w) in _skipped) s.AppendLine($"  {n}: {w}");
        s.AppendLine("Failed:    " + (_failed.Count == 0 && _failedTests.Count == 0 ? "nothing" : ""));
        foreach (var t in _failedTests) s.AppendLine($"  test {t}");
        foreach (var (n, w) in _failed) s.AppendLine($"  {n}: {w}");
        s.AppendLine("Game:      " + (_lastGame == null ? "not checked" : _lastGame.Up ? $"up ({_lastGame.Connections} connection(s))" : "DOWN"));
        s.AppendLine();
        s.AppendLine("Next step for you:");
        foreach (var l in (_next != "" ? _next : "Nothing yet; the run is still going. ./studio.sh status shows the job running now.").Split('\n'))
            s.AppendLine("  " + l);
        s.AppendLine();
        s.AppendLine("Jobs:");
        for (var i = 0; i < _rows.Count; i++)
        {
            var r = _rows[i];
            s.AppendLine($"  {i + 1}. {r.Job.Text}");
            s.AppendLine($"     {r.Word}" + (r.Detail != "" ? ": " + r.Detail : ""));
            if (r.File != "") s.AppendLine($"     Report: {r.File}");
        }
        try { var tmp = SummaryPath + ".tmp"; File.WriteAllText(tmp, s.ToString()); File.Move(tmp, SummaryPath, true); } catch { }
    }

    public async Task<int> Run(IReadOnlyList<BgJob> jobs)
    {
        _started = now();
        foreach (var j in jobs) _rows.Add(new Row { Job = j });
        Current(0, "starting"); WriteSummary();
        try
        {
            for (var i = 0; i < _rows.Count; i++)
            {
                var r = _rows[i];
                if (StopRequested())
                    return Finish($"STOPPED by you before job {i + 1} of {_rows.Count}", Tail("Nothing after that ran. Start a new background run when you want the rest."), ok: false);
                r.File = Path.Combine(dir, $"job-{i + 1:00}-{(r.Job.Kind == BgJob.Tests ? "tests" : r.Job.Name)}.txt");
                Current(i + 1, r.Job.Text);
                r.Word = "RUNNING"; WriteSummary();
                var log = new List<string>();
                void L(string line) { log.Add($"{now():HH:mm:ss} {line}"); try { File.WriteAllLines(r.File, log); } catch { } }
                L(r.Job.Text);
                if (r.Job.Kind == BgJob.Tests) await TestJob(r, L);
                else if (await InstallJob(r, L, i) is { } halt) return Finish(halt.Why, halt.Next, ok: false);
                WriteSummary();
            }
            _lastGame ??= await game();
            var clean = _skipped.Count == 0 && _failed.Count == 0 && _failedTests.Count == 0;
            return Finish(clean ? "FINISHED: every job passed" : $"FINISHED with problems: {_installed.Count} installed, {_skipped.Count} skipped, {_failed.Count + _failedTests.Count} failed",
                          Tail(""), ok: clean);
        }
        catch (Exception e)
        {
            return Finish("STOPPED: the runner hit an error: " + e.Message, Tail("Nothing after the job shown as RUNNING was started."), ok: false);
        }
    }

    /// <summary>The next owner step from what happened.</summary>
    string Tail(string lead)
    {
        var l = new List<string>();
        if (lead != "") l.Add(lead);
        if (_failedTests.Count > 0 || _failed.Count > 0 || _skipped.Count > 0)
        {
            l.Add($"Tell Claude: read {SummaryPath}. Claude fixes " +
                  string.Join(", ", _failedTests.Concat(_failed.Select(f => f.Name)).Distinct()) + (_failedTests.Count + _failed.Count == 0 ? "what was skipped" : "") +
                  " in the worktrees.");
            l.Add("Then run ./studio.sh background again: it does only what is still waiting.");
        }
        else if (_installed.Count > 0) l.Add($"Installed {string.Join(", ", _installed)}. Log in and look around; tell Claude: read {SummaryPath}");
        else l.Add("Nothing needed installing. Tell Claude: read " + SummaryPath);
        return string.Join("\n", l);
    }

    int Finish(string result, string next, bool ok)
    {
        foreach (var r in _rows.Where(r => r.Word == "RUNNING")) r.Word = "STOPPED";
        _result = result; _next = next;
        WriteSummary();
        Current(_rows.Count(r => r.Word != NotRun), result, done: true);
        return ok ? 0 : 1;
    }

    async Task TestJob(Row r, Action<string> L)
    {
        var why = await tests.RunAndWait(r.Job, StopRequested, L);
        if (why != null)
        {
            r.Word = "NOT RUN"; r.Detail = why;
            _failedTests.AddRange(r.Job.TestIds.Where(id => tests.All.FirstOrDefault(x => x.Id == id)?.State != "passed"));
            return;
        }
        var bad = new List<string>();
        foreach (var id in r.Job.TestIds)
        {
            var q = tests.All.FirstOrDefault(x => x.Id == id);
            L($"{id}: {q?.StateWord ?? "not listed"}" + (q?.LatestCounts is { Length: > 0 } c ? $" ({c})" : "") +
              (q?.LatestRunId is { } run ? $", report test-reports/runs/{run}/" : ""));
            if (q?.State != "passed")
            {
                bad.Add($"{id} {q?.StateWord ?? "not listed"}" + (q?.LatestRunId is { } lr ? $" (test-reports/runs/{lr}/)" : ""));
                _failedTests.Add(id + (q?.LatestRunId is { } lr2 ? $" (test-reports/runs/{lr2}/)" : ""));
            }
        }
        r.Word = bad.Count == 0 ? "PASSED" : "SOME FAILED";
        r.Detail = bad.Count == 0 ? $"{r.Job.TestIds.Count} of {r.Job.TestIds.Count} passed"
                                  : $"{r.Job.TestIds.Count - bad.Count} of {r.Job.TestIds.Count} passed; not passed: {string.Join("; ", bad)}. Their batches are skipped";
    }

    bool NotInstalled(string name) => _skipped.Any(x => x.Name == name) || _failed.Any(x => x.Name == name);

    /// <summary>Returns a halt (the run stops) only for a failed restart install or a game that is not up after one.</summary>
    async Task<(string Why, string Next)?> InstallJob(Row r, Action<string> L, int index)
    {
        var name = r.Job.Name;
        void Skip(string why) { r.Word = "SKIPPED"; r.Detail = why; _skipped.Add((name, why)); L("Skipped: " + why); }
        void Fail(string why) { r.Word = "FAILED"; r.Detail = why; _failed.Add((name, why)); L("Failed: " + why); }

        var dep = r.Job.TestIds.FirstOrDefault(NotInstalled);
        if (dep != null) { Skip($"it needs {dep}, which was not installed in this run"); return null; }
        if (await tests.Refresh() is { } err) { Skip("test results could not be read: " + err); return null; }
        cat.Load();
        var it = cat.Find(name);
        if (it == null) { Skip("no longer on tools/studio/installers.txt"); return null; }
        if (r.Job.ScriptSha != "" && it.Sha != r.Job.ScriptSha) { Skip("the installer changed after you confirmed"); return null; }
        if (TestGates.Blocker(name, tests.All, true) is { } gate)
        {
            var q = TestGates.RequestFor(name, tests.All);
            Skip($"its test {q?.Id ?? name} did not pass ({q?.StateWord ?? "unknown"})" + (q?.LatestRunId is { } lr ? $", report test-reports/runs/{lr}/" : ""));
            return null;
        }

        for (var waited = TimeSpan.Zero; await tests.AnyRunActive(); waited += TimeSpan.FromMinutes(1))
        {
            if (waited >= MaxRunWait) { Skip("a test run stayed active for 60 minutes; no install runs while a test runs"); return null; }
            if (waited == TimeSpan.Zero) L("A test is running; no install starts while a test runs. Waiting.");
            await sleep(TimeSpan.FromMinutes(1));
        }

        if (r.Job.Restarts)
        {
            if (_failed.Count > 0) { Skip("an install before it failed (" + string.Join(", ", _failed.Select(f => f.Name)) + "), so the game is not restarted"); return null; }
            _lastGame = await game();
            if (!_lastGame.Up) { Skip("the game was not running before it, so nothing was restarted. Check: ./mud.sh status"); return null; }
            for (var waited = TimeSpan.Zero; _lastGame.Connections > 0; waited += TimeSpan.FromMinutes(2))
            {
                if (waited >= MaxLogoutWait || StopRequested())
                { Skip($"{_lastGame.Connections} connection(s) stayed open for 60 minutes; install it when everyone is logged out"); return null; }
                L($"{_lastGame.Connections} connection(s) open; waiting for everyone to log out (up to 60 minutes).");
                await sleep(TimeSpan.FromMinutes(2));
                _lastGame = await game();
            }
        }

        for (var waited = TimeSpan.Zero; ; waited += TimeSpan.FromMinutes(1))
        {
            L("--check (read only)");
            var st = await cat.Check(it, L);
            if (st == InstState.AlreadyInstalled) { r.Word = "ALREADY INSTALLED"; r.Detail = "its check said so; passed over"; return null; }
            if (st != InstState.Ready) { Fail("its --check did not say ready; output " + it.LastLogFile); return null; }
            if (clock.Blocker() is not { } b) break;
            if (waited >= MaxRebootWait) { Skip("the automatic reboot window did not pass within 75 minutes"); return null; }
            L("Waiting: " + b);
            await sleep(TimeSpan.FromMinutes(1));
        }

        L("installing");
        var done = await cat.Install(it, clock, L);
        if (done != InstState.Installed)
        {
            Fail("the install did not finish (the installer restores its own backup on failure); output " + it.LastLogFile);
            if (r.Job.Restarts)
            {
                _lastGame = await game();
                return ($"STOPPED: {name} did not install" + (_lastGame.Up ? "" : " and the game is not running"),
                        (_lastGame.Up ? "The game is up. " : Recovery(name, it.LastLogFile) + "\n") + Tail(""));
            }
            return null;
        }
        _installed.Add(name);
        r.Word = "INSTALLED"; r.Detail = "output " + it.LastLogFile;
        if (r.Job.Restarts)
        {
            for (var waited = TimeSpan.Zero; ; waited += TimeSpan.FromSeconds(10))
            {
                _lastGame = await game();
                if (_lastGame.Up) { L("The game is up."); break; }
                if (waited >= UpWait)
                {
                    r.Detail += "; the game is NOT up after it";
                    return ($"STOPPED: {name} installed but the game is not running 5 minutes later", Recovery(name, it.LastLogFile) + "\n" + Tail(""));
                }
                await sleep(TimeSpan.FromSeconds(10));
            }
        }
        return null;
    }

    /// <summary>The recovery steps (docs/game-session.md, Rollback and After a reboot; mud.sh).</summary>
    public static string Recovery(string name, string? output) => string.Join("\n", new[]
    {
        "THE GAME IS DOWN. In the VS Code terminal, in /home/thurtea/servers/am:",
        "  1) ./mud.sh status",
        "  2) systemctl --user status aethermud.service   and   journalctl --user -u aethermud.service -n 50",
        "  3) ./mud.sh doctor",
        "  4) ./mud.sh start   (with gameunit installed it starts through aethermud.service), then ./mud.sh status",
        $"  5) Still down: roll {name} back with the rollback line at the end of its output ({output ?? "install-output"}),",
        $"     scripts/apply-{name}.sh --rollback backups/{name}-<stamp>.tgz, then ./mud.sh start",
        "  6) If the service itself is the problem: ./scripts/apply-gameunit-20261210.sh --rollback backups/gameunit-20261210-<stamp>.tgz,",
        "     then ./mud.sh start (docs/game-session.md, Rollback). Tell Claude what each step printed.",
    });
}
