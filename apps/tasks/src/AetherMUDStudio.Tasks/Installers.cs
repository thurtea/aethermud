using AetherMUDStudio.Core;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace AetherMUDStudio.Tasks;

/// <summary>Owner amendment 2026-11-28 (install from Studio): only an existing scripts/apply-&lt;name&gt;.sh from a
/// fixed list (tools/studio/installers.txt), always --check first with its output shown, then that one install only
/// after the owner confirms it; rollback the same way. No other command, and the installers themselves refuse while
/// anyone is connected. The queue asks for each install separately; Install All (owner 2026-12-08, see InstallAll)
/// asks once for the whole list after every --check said ready.</summary>
public enum InstState { NotChecked, Ready, AlreadyInstalled, Refused, Installing, Installed, Failed, RolledBack }

public sealed class Installer
{
    public required string Name { get; init; }        // e.g. defects-20261129
    public required string Script { get; init; }      // absolute path of scripts/apply-<name>.sh
    public string Sha { get; set; } = "";
    public InstState State { get; set; } = InstState.NotChecked;
    public string LastOutput { get; set; } = "";
    public DateTime? CheckedAt { get; set; }
    /// <summary>Whether the install stops and starts the game, as the installer's own --check output says it.</summary>
    public string RestartText { get; set; } = "not known until Check has run";
    /// <summary>The file holding the full, unedited output of the last check, install or rollback.</summary>
    public string? LastLogFile { get; set; }
    public string CheckedSha { get; set; } = "";
    public string Word => State switch
    {
        InstState.NotChecked => "not checked", InstState.Ready => "READY to install", InstState.AlreadyInstalled => "already installed",
        InstState.Refused => "check REFUSED", InstState.Installing => "RUNNING", InstState.Installed => "INSTALLED now",
        InstState.Failed => "FAILED", InstState.RolledBack => "rolled back", _ => "?",
    };
}

public sealed class InstallCatalog
{
    public static readonly Regex NameRe = new(@"^[a-z0-9]+(-[a-z0-9]+)*$");
    public const int CheckValidMinutes = 15;
    readonly string _root;
    readonly IProc _proc;
    readonly Func<DateTime> _now;
    public List<Installer> Items { get; } = new();
    public List<string> Problems { get; } = new();
    public bool Busy { get; private set; }
    public string LogFile { get; }

    public InstallCatalog(string root, IProc proc, string logFile, Func<DateTime>? now = null)
    {
        _root = root; _proc = proc; LogFile = logFile; _now = now ?? (() => DateTime.Now);
    }

    public string ListFile => Path.Combine(_root, "tools", "studio", "installers.txt");

    /// <summary>Loads the fixed list. Names that are malformed, missing, symlinks or outside scripts/ are listed as
    /// problems and never offered.</summary>
    public void Load()
    {
        Items.Clear(); Problems.Clear();
        if (!File.Exists(ListFile)) { Problems.Add("The installer list tools/studio/installers.txt is missing."); return; }
        foreach (var raw in File.ReadAllLines(ListFile))
        {
            var n = raw.Trim();
            if (n == "" || n.StartsWith("#")) continue;
            if (!NameRe.IsMatch(n)) { Problems.Add($"'{n}': not a valid installer name; skipped."); continue; }
            var script = Path.Combine(_root, "scripts", "apply-" + n + ".sh");
            var fi = new FileInfo(script);
            if (!fi.Exists) { Problems.Add($"{n}: scripts/apply-{n}.sh does not exist; skipped."); continue; }
            if (fi.LinkTarget != null) { Problems.Add($"{n}: the script is a symlink; skipped."); continue; }
            if (Items.Any(i => i.Name == n)) continue;
            Items.Add(new Installer { Name = n, Script = script, Sha = Sha(script) });
        }
    }

    public static string Sha(string path)
    {
        try { using var f = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(f)).ToLowerInvariant(); }
        catch { return ""; }
    }

    public Installer? Find(string name) => Items.FirstOrDefault(i => i.Name == name);

    public string OutputDir => Path.Combine(Path.GetDirectoryName(LogFile)!, "install-output");

    /// <summary>Saves the complete output of one run exactly as the installer printed it, with a header line.</summary>
    string SaveOutput(Installer it, string verb, IReadOnlyList<string> args, int code, string outp)
    {
        var f = Path.Combine(OutputDir, $"{_now():yyyyMMdd-HHmmss}-{it.Name}-{verb}.log");
        try
        {
            Directory.CreateDirectory(OutputDir);
            File.WriteAllText(f, $"# {_now():yyyy-MM-dd HH:mm:ss} scripts/apply-{it.Name}.sh {string.Join(" ", args)} (sha256 {it.Sha}) exit {code}\n" + outp);
            it.LastLogFile = f;
            return f;
        }
        catch (Exception e) { return "(output could not be saved: " + e.Message + ")"; }
    }

    void Log(string what) { try { Directory.CreateDirectory(Path.GetDirectoryName(LogFile)!); File.AppendAllText(LogFile, $"{_now():yyyy-MM-dd HH:mm:ss} {what}\n"); } catch { } }

    /// <summary>Runs scripts/apply-&lt;name&gt;.sh --check (read only) and records what it said.</summary>
    public async Task<InstState> Check(Installer it, Action<string>? onLine = null)
    {
        if (Busy) return it.State;
        Busy = true;
        try
        {
            it.Sha = Sha(it.Script);
            var (code, outp) = await _proc.Run(it.Script, new[] { "--check" }, _root, 300, onLine: onLine);
            it.LastOutput = outp; it.CheckedAt = _now(); it.CheckedSha = it.Sha;
            it.State = Classify(code, outp);
            it.RestartText = Restart(outp);
            var f = SaveOutput(it, "check", new[] { "--check" }, code, outp);
            Log($"check {it.Name} sha {it.Sha[..Math.Min(16, it.Sha.Length)]}: exit {code} -> {it.State}; output {f}");
            return it.State;
        }
        finally { Busy = false; }
    }

    /// <summary>The two --check wordings in scripts/: "check OK: ready ..." / "check OK: already installed" or
    /// "Everything is already installed" (single-file and restart installers), and "&lt;tag&gt;: N new file(s), state
    /// ready|applied" (apply-new-files.lib.sh, e.g. castle). Anything else, or a non-zero exit, is a refusal.</summary>
    public static string Restart(string outp)
    {
        if (Regex.IsMatch(outp, @"stops and starts the game|one stop and one start", RegexOptions.IgnoreCase)) return "YES: the installer stops and starts the game";
        if (Regex.IsMatch(outp, @"No stop or start is needed|No restart is needed|never stops or starts", RegexOptions.IgnoreCase)) return "no: the installer does not stop or start the game";
        return "not stated by the installer's check (read its header before installing)";
    }

    public static InstState Classify(int code, string outp)
    {
        if (code != 0) return InstState.Refused;
        if (Regex.IsMatch(outp, @"check OK: ready to install|new file\(s\), state ready\b")) return InstState.Ready;
        if (Regex.IsMatch(outp, @"check OK: already installed|already installed\. Nothing to do|new file\(s\), state applied\b", RegexOptions.IgnoreCase))
            return InstState.AlreadyInstalled;
        return InstState.Refused;
    }

    /// <summary>Why an install may not start now, or null. Needs a --check that said ready, in this session,
    /// less than CheckValidMinutes old, on the same script bytes; nothing else running; not in the reboot window.</summary>
    /// <summary>1.3.0 (owner 2026-12-08): test before install. Returns why this installer's test does not allow an
    /// install yet, or null. Set by TasksApp from the runner's request states (TestGates.Blocker).</summary>
    public Func<string, string?>? TestGate { get; set; }

    public string? InstallBlocker(Installer it, RebootWindow clock)
    {
        if (Busy) return "Another installer is running.";
        if (TestGate?.Invoke(it.Name) is { } gate) return gate;
        if (it.State != InstState.Ready || it.CheckedAt == null) return "Run Check first; install is offered only after a check that says ready.";
        if (_now() - it.CheckedAt.Value > TimeSpan.FromMinutes(CheckValidMinutes)) return $"The check is older than {CheckValidMinutes} minutes; run Check again.";
        if (Sha(it.Script) != it.CheckedSha) return "The installer changed since it was checked; run Check again.";
        return clock.Blocker();
    }

    /// <summary>The install itself. The caller has already shown the check output and the owner confirmed this one
    /// install. Never killed by a timeout: the installer stops and starts the game itself.</summary>
    public async Task<InstState> Install(Installer it, RebootWindow clock, Action<string>? onLine = null)
    {
        var why = InstallBlocker(it, clock);
        if (why != null) { onLine?.Invoke("Not started: " + why); return it.State; }
        Busy = true; it.State = InstState.Installing;
        try
        {
            Log($"install {it.Name} sha {it.Sha[..16]}: started by the owner");
            var (code, outp) = await _proc.Run(it.Script, Array.Empty<string>(), _root, 6 * 3600, onLine: onLine);
            it.LastOutput = outp;
            it.State = code == 0 ? InstState.Installed : InstState.Failed;
            it.CheckedAt = null;                    // a new install always needs a new check
            var f = SaveOutput(it, "install", Array.Empty<string>(), code, outp);
            Log($"install {it.Name}: exit {code} -> {it.State}; output {f}");
            return it.State;
        }
        finally { Busy = false; }
    }

    // ------------------------------------------------------------------ rollback
    public List<string> Backups(Installer it)
    {
        var dir = Path.Combine(_root, "backups");
        if (!Directory.Exists(dir)) return new();
        var re = new Regex("^" + Regex.Escape(it.Name) + @"-\d{8}-\d{6}\.tgz$");
        return Directory.GetFiles(dir).Select(Path.GetFileName).Where(f => f != null && re.IsMatch(f!))
                        .Select(f => "backups/" + f).OrderByDescending(f => f).ToList()!;
    }

    public async Task<(bool Ok, string Out)> RollbackCheck(Installer it, string backup, Action<string>? onLine = null)
    {
        if (Busy || !Backups(it).Contains(backup)) return (false, "Not a backup of this installer.");
        Busy = true;
        try
        {
            var (code, outp) = await _proc.Run(it.Script, new[] { "--rollback", backup, "--check" }, _root, 300, onLine: onLine);
            var f = SaveOutput(it, "rollback-check", new[] { "--rollback", backup, "--check" }, code, outp);
            Log($"rollback check {it.Name} {backup}: exit {code}; output {f}");
            return (code == 0 && outp.Contains("rollback check OK"), outp);
        }
        finally { Busy = false; }
    }

    public async Task<bool> Rollback(Installer it, string backup, RebootWindow clock, Action<string>? onLine = null)
    {
        if (Busy || !Backups(it).Contains(backup)) { onLine?.Invoke("Not started: not a backup of this installer, or something is running."); return false; }
        if (clock.Blocker() is { } why) { onLine?.Invoke("Not started: " + why); return false; }
        Busy = true;
        try
        {
            Log($"rollback {it.Name} {backup}: started by the owner");
            var (code, outp) = await _proc.Run(it.Script, new[] { "--rollback", backup }, _root, 6 * 3600, onLine: onLine);
            it.LastOutput = outp; it.CheckedAt = null;
            it.State = code == 0 ? InstState.RolledBack : InstState.Failed;
            var f = SaveOutput(it, "rollback", new[] { "--rollback", backup }, code, outp);
            Log($"rollback {it.Name}: exit {code}; output {f}");
            return code == 0;
        }
        finally { Busy = false; }
    }
}

/// <summary>The install queue: the owner lines installers up in order. Running it checks the first one and then
/// waits for the owner's confirmation of that one install (Confirm or Skip); nothing installs without it. A refused
/// check or a failed install stops the queue. "Already installed" entries are passed over.</summary>
public sealed class InstallQueue(InstallCatalog cat)
{
    public List<string> Names { get; } = new();
    public string? Waiting { get; private set; }        // checked ready, waiting for the owner's yes or no
    public bool Running { get; private set; }

    public string Add(string name)
    {
        if (cat.Find(name) == null) return "Not in the installer list.";
        if (Names.Contains(name)) return "Already queued.";
        Names.Add(name); return $"Queued {name} (position {Names.Count}).";
    }
    public void Remove(string name) { Names.Remove(name); if (Waiting == name) Waiting = null; }
    public void Move(string name, int d)
    {
        var i = Names.IndexOf(name); var j = i + d;
        if (i < 0 || j < 0 || j >= Names.Count) return;
        (Names[i], Names[j]) = (Names[j], Names[i]);
    }
    public void Stop() { Running = false; Waiting = null; }

    /// <summary>Checks queue entries from the top until one is ready (then waits for the owner) or the queue is
    /// empty or stopped. Returns a sentence for the status line.</summary>
    public async Task<string> Advance(RebootWindow clock, Action<string>? onLine = null)
    {
        Running = true;
        while (Running && Names.Count > 0)
        {
            var it = cat.Find(Names[0]);
            if (it == null) { Names.RemoveAt(0); continue; }
            onLine?.Invoke($"== {it.Name}: --check");
            var st = await cat.Check(it, onLine);
            if (st == InstState.AlreadyInstalled) { onLine?.Invoke($"== {it.Name}: already installed, passed over"); Names.RemoveAt(0); continue; }
            if (st != InstState.Ready) { Running = false; return $"Queue stopped: the check of {it.Name} did not say ready. Nothing was installed."; }
            if (clock.Blocker() is { } why) { Running = false; return "Queue stopped: " + why; }
            Waiting = it.Name;
            return $"{it.Name} is ready. Confirm installs this one; Skip leaves it out.";
        }
        Running = false;
        return Names.Count == 0 ? "Install queue finished." : "Install queue stopped.";
    }

    /// <summary>The owner's answer for the entry that is waiting. Yes installs exactly that one.</summary>
    public async Task<string> Answer(bool yes, RebootWindow clock, Action<string>? onLine = null)
    {
        var name = Waiting; Waiting = null;
        if (name == null) return "Nothing is waiting for confirmation.";
        var it = cat.Find(name)!;
        Names.Remove(name);
        if (!yes) { onLine?.Invoke($"== {name}: skipped by the owner"); return await Advance(clock, onLine); }
        onLine?.Invoke($"== {name}: installing (confirmed by the owner)");
        var st = await cat.Install(it, clock, onLine);
        if (st != InstState.Installed) { Running = false; return $"Queue stopped: {name} did not install ({it.Word}). Read its output; the installer printed what it did."; }
        onLine?.Invoke($"== {name}: installed. Do its after-boot checklist (above) before relying on it.");
        return await Advance(clock, onLine);
    }
}

/// <summary>Install All (owner decision 2026-12-08, replacing "never a batch of installs on one click"): every
/// installer on the list is --checked first and nothing installs unless every check says ready or already installed.
/// The owner then confirms the whole list once. Each install is preceded by a fresh --check (read only, no new
/// question); the first check that is not ready, or the first install that does not finish, stops the rest.</summary>
public sealed class InstallAll(InstallCatalog cat)
{
    public List<Installer> Ready { get; } = new();
    public bool Running { get; private set; }
    public void Stop() => Running = false;

    /// <summary>Checks every installer in list order (or only those named in <paramref name="only"/>). Returns null
    /// when at least one is ready and none refused (Ready then holds them in order), otherwise the sentence saying
    /// why nothing will install. An installer whose test has not passed stops it before any --check runs.</summary>
    public async Task<string?> CheckAll(RebootWindow clock, Action<string>? onLine = null, IReadOnlyCollection<string>? only = null)
    {
        Ready.Clear();
        var items = cat.Items.Where(i => only == null || only.Contains(i.Name)).ToList();
        if (items.Count == 0) return only == null ? "The installer list is empty." : "None of those has an installer on the list.";
        if (cat.Busy) return "An installer is running.";
        foreach (var it in items)
            if (cat.TestGate?.Invoke(it.Name) is { } gate) return $"Nothing installed: {it.Name}: {gate}";
        foreach (var it in items)
        {
            onLine?.Invoke($"== {it.Name}: --check");
            var st = await cat.Check(it, onLine);
            if (st == InstState.AlreadyInstalled) { onLine?.Invoke($"== {it.Name}: already installed, passed over"); continue; }
            if (st != InstState.Ready) { Ready.Clear(); return $"Nothing installed: the check of {it.Name} did not say ready."; }
            Ready.Add(it);
        }
        if (clock.Blocker() is { } why) { Ready.Clear(); return "Nothing installed: " + why; }
        return Ready.Count == 0 ? "Everything on the list is already installed." : null;
    }

    /// <summary>After the owner's one confirmation: installs Ready in order, re-checking each first.</summary>
    public async Task<string> InstallChecked(RebootWindow clock, Action<string>? onLine = null)
    {
        var done = new List<string>();
        Running = true;
        try
        {
            foreach (var it in Ready.ToList())
            {
                if (!Running) return Stopped(done, "stopped by the owner");
                onLine?.Invoke($"== {it.Name}: --check again before installing");
                var st = await cat.Check(it, onLine);
                if (st == InstState.AlreadyInstalled) { onLine?.Invoke($"== {it.Name}: already installed, passed over"); continue; }
                if (st != InstState.Ready) return Stopped(done, $"the check of {it.Name} no longer says ready");
                onLine?.Invoke($"== {it.Name}: installing");
                st = await cat.Install(it, clock, onLine);
                if (st != InstState.Installed) return Stopped(done, $"{it.Name} did not install ({it.Word}); read its output");
                done.Add(it.Name);
                onLine?.Invoke($"== {it.Name}: installed");
            }
            return done.Count == 0 ? "Nothing needed installing." : $"Install All finished: {string.Join(", ", done)}. Do each after-boot checklist.";
        }
        finally { Running = false; Ready.Clear(); }
    }

    static string Stopped(List<string> done, string why) =>
        $"Install All stopped: {why}." + (done.Count > 0 ? $" Installed before that: {string.Join(", ", done)}." : " Nothing was installed.");
}

/// <summary>The game reboots itself about 24 h after each start, after a 20-minute Armageddon countdown
/// (secure/daemon/events.c; docs/STATUS.md 2026-11-29). Installs are not started from 5 minutes before the
/// countdown until the game has rebooted. Uptime comes from ./mud.sh status (ps etime).</summary>
public sealed class RebootWindow(Func<TimeSpan?> uptime)
{
    public static readonly TimeSpan Interval = TimeSpan.FromHours(24), Countdown = TimeSpan.FromMinutes(20), Margin = TimeSpan.FromMinutes(5);
    public TimeSpan? Uptime => uptime();

    public string? Blocker()
    {
        var u = Uptime;
        if (u == null) return null;           // game not running: the installer reports that itself
        if (u.Value >= Interval - Margin) return $"The game has been up {Fmt(u.Value)}; its automatic reboot countdown is due or running. Wait until it has rebooted.";
        return null;
    }

    public string Describe(DateTime now)
    {
        var u = Uptime;
        if (u == null) return "Game: not running (or status unknown).";
        var start = now - u.Value;
        return $"Game up {Fmt(u.Value)}. Automatic reboot countdown about {start + Interval:ddd HH:mm}, reboot about {start + Interval + Countdown:HH:mm}.";
    }

    static string Fmt(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes} min" : $"{t.Minutes} min";

    /// <summary>ps etime: [[dd-]hh:]mm:ss.</summary>
    public static TimeSpan? ParseEtime(string s)
    {
        var m = Regex.Match(s.Trim(), @"^(?:(\d+)-)?(?:(\d+):)?(\d+):(\d+)$");
        if (!m.Success) return null;
        int G(int i) => m.Groups[i].Success ? int.Parse(m.Groups[i].Value) : 0;
        return new TimeSpan(G(1), G(2), G(3), G(4));
    }

    /// <summary>Reads "[mud] RUNNING" and "[mud] Uptime: ..." from ./mud.sh status output.</summary>
    public static TimeSpan? FromStatus(string statusOut)
    {
        if (!statusOut.Contains("[mud] RUNNING")) return null;
        var m = Regex.Match(statusOut, @"\[mud\] Uptime: (\S+)");
        return m.Success ? ParseEtime(m.Groups[1].Value) : null;
    }
}

/// <summary>1.3.0 (owner 2026-12-08): an installer may install only after its test passed on the current code. The
/// test is the Run List request with the installer's name, or else the current request whose candidate folder is
/// worktrees/&lt;name&gt;. An installer with no request at all (a Studio tool) is not held back.</summary>
public static class TestGates
{
    public static TestRequest? RequestFor(string name, IReadOnlyList<TestRequest> all) =>
        all.FirstOrDefault(r => r.Id == name && r.State != "superseded") ??
        all.FirstOrDefault(r => r.State != "superseded" && r.Candidate.TrimEnd('/') == "worktrees/" + name);

    public static string? Blocker(string name, IReadOnlyList<TestRequest> all, bool loaded)
    {
        if (!loaded) return "Test results are not loaded yet; press Refresh in Tests first.";
        var r = RequestFor(name, all);
        if (r == null || r.State == "passed") return null;
        return $"its test ({r.Id}) has not passed on the current version (state: {r.StateWord}). Run it in Tests first; install only after it passes.";
    }
}
