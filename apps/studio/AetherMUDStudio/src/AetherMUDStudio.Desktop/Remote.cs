using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AetherMUDStudio.Desktop;

/// <summary>Explicit connection profile, saved per Windows user. Holds no secrets.</summary>
public sealed class ConnectionProfile
{
    public string Host { get; set; } = "";
    public string User { get; set; } = "thurtea";
    public int Port { get; set; } = 22;
    public string ProjectDir { get; set; } = "";
    public string LibDir { get; set; } = "";
    public string DriverPath { get; set; } = "";
    public string ConfigPath { get; set; } = "";

    // Create: GetFolderPath returns "" for a missing folder, which made the profile land in a relative path.
    static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "AetherMUDStudio");
    static string FilePath => Path.Combine(Dir, "connection.json");

    public static ConnectionProfile Load()
    {
        try { return JsonSerializer.Deserialize<ConnectionProfile>(File.ReadAllText(FilePath)) ?? new(); }
        catch { return new(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Returns null when valid, else what is wrong. Strict character sets: nothing here
    /// can smuggle shell syntax into the remote command.</summary>
    public string? Validate()
    {
        if (!Regex.IsMatch(Host, @"^[A-Za-z0-9][A-Za-z0-9.\-]*$|^[0-9a-fA-F:]+$")) return "Host: enter a host name or IP address.";
        if (!Regex.IsMatch(User, @"^[a-z_][a-z0-9_.\-]{0,31}$")) return "SSH user: letters, digits, _ . - only.";
        if (Port < 1 || Port > 65535) return "Port must be 1-65535.";
        if (!Regex.IsMatch(ProjectDir, @"^/[A-Za-z0-9_./\-]+$") || ProjectDir.Contains("..")) return "Project directory: an absolute Linux path (letters, digits, _ . - /).";
        if (!ValidPath(LibDir)) return "Library directory: enter an absolute Linux path (letters, digits, _ . - /).";
        if (!ValidPath(DriverPath)) return "Driver file: enter an absolute Linux path (letters, digits, _ . - /).";
        if (!ValidPath(ConfigPath)) return "Driver config: enter an absolute Linux path (letters, digits, _ . - /).";
        return null;
    }

    static bool ValidPath(string? value) => value != null &&
        Regex.IsMatch(value, @"^/[A-Za-z0-9_./\-]+$") && !value.Contains("..");
}

public enum RemoteFailure { None, Connection, HostKey, Auth, Remote }

public sealed record RemoteResult(int ExitCode, string Stdout, string Stderr, RemoteFailure Failure, string Message)
{
    public bool Ok => Failure == RemoteFailure.None && ExitCode == 0;
    public JsonNode? Json() { try { return JsonNode.Parse(Stdout); } catch { return null; } }
}

/// <summary>Runs ONLY the fixed runner verbs on the Fedora machine, through the system OpenSSH
/// client (Windows: C:\Windows\System32\OpenSSH\ssh.exe). Uses the user's existing keys/agent
/// and known_hosts. BatchMode: never prompts; StrictHostKeyChecking=yes: an unknown or changed
/// host key is refused, never accepted.</summary>
public sealed class RemoteRunner
{
    static readonly Regex RunId = new(@"^suite-\d{8}-\d{6}-[0-9a-f]{6}$");
    static readonly Regex Word = new(@"^[a-z][a-z0-9_\-]{0,40}$");
    readonly ConnectionProfile _p;
    public RemoteRunner(ConnectionProfile p) { _p = p; }

    public static string SshExe()
    {
        if (OperatingSystem.IsWindows())
        {
            var sys = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "OpenSSH", "ssh.exe");
            if (File.Exists(sys)) return sys;
        }
        return "ssh";
    }

    string RunnerPath => _p.ProjectDir.TrimEnd('/') + "/tools/testsuite/run_suite.py";

    public Task<RemoteResult> ValidatePaths() => Call(new[] { "validate" }, 30, script: _p.ProjectDir.TrimEnd('/') + "/tools/studio/paths.py");
    public Task<RemoteResult> Suites(CancellationToken ct = default) => Call(new[] { "suites" }, 30, ct);
    public Task<RemoteResult> Start(string suite) => Safe(() => Call(new[] { "start", CheckWord(suite) }, 60));
    public Task<RemoteResult> Status(string runId) => Safe(() => Call(new[] { "status", CheckRun(runId) }, 30));
    public Task<RemoteResult> Cancel(string runId) => Safe(() => Call(new[] { "cancel", CheckRun(runId) }, 60));
    public Task<RemoteResult> List(string suite) => Safe(() => Call(new[] { "list", CheckWord(suite), "40" }, 30));
    public Task<RemoteResult> Log(string runId, string mode) => Safe(() => Call(new[] { "log", CheckRun(runId), CheckWord(mode) }, 60));
    public Task<RemoteResult> Summary(string runId) => Safe(() => Call(new[] { "summary", CheckRun(runId) }, 30));
    // Run List tab: the tests Claude asked the owner to run, and a paste-ready report of one run.
    public Task<RemoteResult> RunList() => Call(new[] { "runlist" }, 30);
    public Task<RemoteResult> Handoff(string runId) => Safe(() => Call(new[] { "handoff", CheckRun(runId) }, 30));
    // Test queue (0.5.0): one suite at a time; the runner refuses a start while any run is active.
    public Task<RemoteResult> StartExclusive(string suite) => Safe(() => Call(new[] { "start-exclusive", CheckWord(suite) }, 60));
    public Task<RemoteResult> Active() => Call(new[] { "active" }, 30);
    public Task<RemoteResult> Latest(string suite) => Safe(() => Call(new[] { "list", CheckWord(suite), "1" }, 30));
    // Review bundle (0.6.0): allowlisted artifacts of one finished run, and the run history across suites.
    public Task<RemoteResult> History(int limit) => Call(new[] { "list", Math.Clamp(limit, 1, 400).ToString() }, 60);
    public Task<RemoteResult> Tail(string runId, int lines) => Safe(() => Call(new[] { "tail", CheckRun(runId), Math.Clamp(lines, 1, 400).ToString() }, 30));
    // Requested Tests and report delivery (0.9.0). Reports are assembled and saved on Fedora under the
    // fixed root <project>/test-reports; nothing is downloaded and uploaded again for that.
    public Task<RemoteResult> Requests() => Call(new[] { "requests" }, 60);
    public Task<RemoteResult> Deliver(string runId) => Safe(() => Call(new[] { "deliver", CheckRun(runId) }, 180));
    public Task<RemoteResult> DeliverQueue(string payloadJson) => payloadJson.Length > 400_000
        ? Task.FromResult(new RemoteResult(-1, "", "", RemoteFailure.Remote, "Studio refused to send it: queue payload too large"))
        : Call(new[] { "deliver-queue" }, 300, stdin: payloadJson);
    public Task<RemoteResult> LatestReport() => Call(new[] { "latest-report" }, 30);

    // Grid editor: a second fixed entry point (tools/studio/grid.sh). load prints the area JSON;
    // save takes the edited area JSON on stdin and stages it on Fedora (never the live lib).
    static readonly Regex Area = new(@"^[A-Za-z0-9_]+(/[A-Za-z0-9_]+)*$");
    string GridPath => _p.ProjectDir.TrimEnd('/') + "/tools/studio/grid.sh";
    public Task<RemoteResult> GridLoad(string area) => Safe(() => Call(new[] { "load", CheckArea(area) }, 90, script: GridPath));
    public Task<RemoteResult> GridSave(string json) => Safe(() => Call(new[] { "save" }, 120, stdin: json, script: GridPath));
    static string CheckArea(string? s) => s != null && s.Length <= 120 && Area.IsMatch(s) ? s : throw new ArgumentException("bad area path");

    // Sandbox area editor (0.8.0): tools/studio/area.sh. The sandbox root is fixed on the server; these
    // names are only the area below it, checked here AND again by area.sh and the server code.
    static readonly Regex SbArea = new(@"^[a-z][a-z0-9_]{0,40}(/[a-z][a-z0-9_]{0,40}){0,3}$");
    string SbPath => _p.ProjectDir.TrimEnd('/') + "/tools/studio/area.sh";
    static string CheckSb(string? s) => s != null && SbArea.IsMatch(s) ? s : throw new ArgumentException("bad sandbox area name");
    public Task<RemoteResult> SbLoad(string area) => Safe(() => Call(new[] { "load", CheckSb(area) }, 90, script: SbPath));
    public Task<RemoteResult> SbSave(string json) => Safe(() => Call(new[] { "save" }, 120, stdin: json, script: SbPath));
    public Task<RemoteResult> SbReview(string area) => Safe(() => Call(new[] { "review", CheckSb(area) }, 90, script: SbPath));
    public Task<RemoteResult> SbPublish(string area, string runId) => Safe(() => Call(new[] { "publish", CheckSb(area), CheckRun(runId) }, 120, script: SbPath));
    public Task<RemoteResult> SbProvisionRoot() => Call(new[] { "provision-root", "/domains/sandbox" }, 60, script: SbPath);

    // Review export (1.1.0): tools/studio/review.sh. The review root (domains/review) is fixed on the server;
    // only the area below it, a revision hash or the project JSON on stdin are sent.
    static readonly Regex Rev = new(@"^[0-9a-f]{64}$");
    string RvPath => _p.ProjectDir.TrimEnd('/') + "/tools/studio/review.sh";
    static string CheckRev(string? s) => s != null && Rev.IsMatch(s) ? s : throw new ArgumentException("bad revision");
    public Task<RemoteResult> RvLoad(string area) => Safe(() => Call(new[] { "load", CheckSb(area) }, 90, script: RvPath));
    public Task<RemoteResult> RvPreview(string json) => json.Length > 3_000_000 ? TooLarge() : Safe(() => Call(new[] { "preview" }, 120, stdin: json, script: RvPath));
    public Task<RemoteResult> RvExport(string json) => json.Length > 3_000_000 ? TooLarge() : Safe(() => Call(new[] { "export" }, 180, stdin: json, script: RvPath));
    public Task<RemoteResult> RvRegister(string area, string revision) => Safe(() => Call(new[] { "register", CheckSb(area), CheckRev(revision) }, 90, script: RvPath));
    public Task<RemoteResult> RvProvisionRoot() => Call(new[] { "provision-root", "/domains/review" }, 60, script: RvPath);
    // 1.2.0: read-only copy source (an existing area folder below domains/), checked here, in review.sh and on the server
    static readonly Regex CopyDir = new(@"^domains/[A-Za-z][A-Za-z0-9_]{0,40}(/[A-Za-z0-9_]{1,41}){0,5}$");
    public static string CheckCopyDir(string? s) => s != null && CopyDir.IsMatch(s) ? s : throw new ArgumentException("bad area folder");
    public Task<RemoteResult> RvCopySource(string dir) => Safe(() => Call(new[] { "copy-source", CheckCopyDir(dir) }, 120, script: RvPath));
    // 1.8.1: read-only list of every area folder below domains/ (tools/studio/library.sh areas, library.py cmd_areas; one fixed word, no argument)
    string LibPath => _p.ProjectDir.TrimEnd('/') + "/tools/studio/library.sh";
    public Task<RemoteResult> LibAreas() => Safe(() => Call(new[] { "areas" }, 60, script: LibPath));
    // 1.6.0: staff login. The JSON is the whole stdin. The verb is one fixed word.
    // 2.0.0: draft-* and file-* (editor and write requests); apply is never sent from Studio (owner only, on Fedora).
    static readonly Regex StaffVerb = new(@"^(status|redeem|rank|submit|review|approve|reject|commands|browse|draft-save|draft-load|draft-list|draft-delete|draft-diff|draft-check|file-request|file-status|file-view)$");
    string StaffPath => _p.ProjectDir.TrimEnd('/') + "/tools/studio/staff.sh";
    public Task<RemoteResult> Staff(string verb, string json) =>
        !StaffVerb.IsMatch(verb) ? Task.FromResult(new RemoteResult(-1, "", "", RemoteFailure.Remote, "Studio refused to send it: bad staff verb")) :
        json.Length > (verb == "draft-save" ? 524_288 : 8000) ? Task.FromResult(new RemoteResult(-1, "", "", RemoteFailure.Remote, "Studio refused to send it: staff payload too large")) :
        Safe(() => Call(new[] { verb }, verb == "draft-check" ? 330 : 60, stdin: json, script: StaffPath));
    // 1.6.3: crash report to Fedora (tools/studio/crash.sh save; the text is stdin, at most 256 KB, already redacted).
    string CrashPath => _p.ProjectDir.TrimEnd('/') + "/tools/studio/crash.sh";
    public Task<RemoteResult> SendCrash(string text) =>
        Encoding.UTF8.GetByteCount(text) > 262_144 ? Task.FromResult(new RemoteResult(-1, "", "", RemoteFailure.Remote, "Studio refused to send it: the report is larger than 256 KB")) :
        Safe(() => Call(new[] { "save" }, 60, stdin: text, script: CrashPath));
    static Task<RemoteResult> TooLarge() => Task.FromResult(new RemoteResult(-1, "", "", RemoteFailure.Remote, "Studio refused to send it: the project is larger than 3 MB"));

    static string CheckRun(string? s) => s != null && RunId.IsMatch(s) ? s : throw new ArgumentException("bad run id");
    static string CheckWord(string? s) => s != null && Word.IsMatch(s) ? s : throw new ArgumentException("bad name");

    /// <summary>An invalid id or name never reaches ssh and never throws into the UI.</summary>
    static Task<RemoteResult> Safe(Func<Task<RemoteResult>> f)
    {
        try { return f(); }
        catch (ArgumentException e) { return Task.FromResult(new RemoteResult(-1, "", "", RemoteFailure.Remote, "Studio refused to send it: " + e.Message)); }
    }

    async Task<RemoteResult> Call(string[] verbArgs, int timeoutSeconds, CancellationToken ct = default, string? stdin = null, string? script = null)
    {
        var bad = _p.Validate();
        if (bad != null) return new RemoteResult(-1, "", "", RemoteFailure.Connection, bad);
        // 1.6.3 session log: the script name and the verb words only (already validated); never stdin.
        var started = DateTime.UtcNow;
        var what = (script is null ? "runner" : Path.GetFileName(script)) + " " + string.Join(" ", verbArgs);
        var result = await CallCore(verbArgs, timeoutSeconds, ct, stdin, script);
        AetherMUDStudio.Core.StudioLog.Info($"fedora {what}: exit {result.ExitCode} {result.Failure} in {(DateTime.UtcNow - started).TotalSeconds:0.0} s");
        return result;
    }

    async Task<RemoteResult> CallCore(string[] verbArgs, int timeoutSeconds, CancellationToken ct, string? stdin, string? script)
    {
        // Every piece is validated above; single quotes keep the remote shell from interpreting any of it.
        var target = _p.LibDir + "\n" + _p.DriverPath + "\n" + _p.ConfigPath;
        var targetId = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(target))).ToLowerInvariant();
        var workspace = _p.ProjectDir.TrimEnd('/') + "/apps/studio/staging/targets/" + targetId;
        var env = "AM_ROOT='" + _p.ProjectDir + "' STUDIO_LIB='" + _p.LibDir +
                  "' STUDIO_DRIVER='" + _p.DriverPath + "' STUDIO_CONFIG='" + _p.ConfigPath +
                  "' STUDIO_WORKSPACE='" + workspace + "' ";
        var executable = script is null ? "python3 -I '" + RunnerPath + "' " :
            script.EndsWith("/paths.py", StringComparison.Ordinal) ? "python3 -I '" + script + "' " : "'" + script + "' ";
        var remote = env + executable + string.Join(" ", verbArgs.Select(a => "'" + a + "'"));
        var psi = new ProcessStartInfo(SshExe())
        {
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            UseShellExecute = false, CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        // 1.0.1: the same arguments as before, built in Core (checked offline); the real Host goes to ssh.
        foreach (var a in AetherMUDStudio.Core.SshInvocation.Args(_p.Host, _p.User, _p.Port, remote))
            psi.ArgumentList.Add(a);
        Process proc;
        try { proc = Process.Start(psi)!; }
        catch (Exception e)
        {
            var m = AetherMUDStudio.Core.EndpointPrivacy.ScrubConnectionText(e.Message, _p.Host);
            return new RemoteResult(-1, "", m, RemoteFailure.Connection,
                "Could not start the OpenSSH client (ssh). On Windows it is the optional feature \"OpenSSH Client\". " + m);
        }
        if (stdin is not null) { await proc.StandardInput.WriteAsync(stdin); await proc.StandardInput.FlushAsync(); }
        proc.StandardInput.Close();
        var so = proc.StandardOutput.ReadToEndAsync();
        var se = proc.StandardError.ReadToEndAsync();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        try { await proc.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException)
        {
            try { proc.Kill(true); } catch { }
            return new RemoteResult(-1, "", "", RemoteFailure.Connection, $"No answer from {AetherMUDStudio.Core.EndpointPrivacy.Name(_p.Host)} within {timeoutSeconds} s.");
        }
        var stdout = await so; var stderr = await se;
        return Classify(proc.ExitCode, stdout, stderr);
    }

    RemoteResult Classify(int code, string stdout, string stderr)
    {
        if (code != 255) return new RemoteResult(code, stdout, stderr, code == 0 || stdout.TrimStart().StartsWith("{") || stdout.TrimStart().StartsWith("[") ? RemoteFailure.None : RemoteFailure.Remote,
                                                  code == 0 ? "" : AetherMUDStudio.Core.SshInvocation.FirstLine(stderr, stdout));
        // ssh itself failed: its stderr describes the connection, so the endpoint and any address in it
        // are hidden before it is shown, copied or saved. Classification is unchanged from 1.0.0.
        var (kind, message) = AetherMUDStudio.Core.SshInvocation.Explain255(stderr, stdout, _p.Host, _p.User);
        var shownErr = AetherMUDStudio.Core.EndpointPrivacy.ScrubConnectionText(stderr, _p.Host);
        return new(code, stdout, shownErr, kind switch
        {
            AetherMUDStudio.Core.SshProblem.HostKeyChanged or AetherMUDStudio.Core.SshProblem.HostKeyUnknown => RemoteFailure.HostKey,
            AetherMUDStudio.Core.SshProblem.Auth => RemoteFailure.Auth,
            _ => RemoteFailure.Connection,
        }, message);
    }
}

/// <summary>Adapter: the queue engine sees only "reached the runner or not". SSH, host-key and login
/// problems are connection problems, never test results.</summary>
public sealed class QueueRunnerAdapter : AetherMUDStudio.Core.IQueueRunner
{
    readonly Func<RemoteRunner> _r;
    public QueueRunnerAdapter(Func<RemoteRunner> r) { _r = r; }
    static AetherMUDStudio.Core.RunnerReply Map(RemoteResult x) =>
        new(x.Failure is RemoteFailure.None or RemoteFailure.Remote, x.ExitCode, x.Stdout, x.Message);
    public async Task<AetherMUDStudio.Core.RunnerReply> StartExclusive(string suite) => Map(await _r().StartExclusive(suite));
    public async Task<AetherMUDStudio.Core.RunnerReply> Status(string runId) => Map(await _r().Status(runId));
    public async Task<AetherMUDStudio.Core.RunnerReply> Active() => Map(await _r().Active());
    public async Task<AetherMUDStudio.Core.RunnerReply> Latest(string suite) => Map(await _r().Latest(suite));
    public async Task<AetherMUDStudio.Core.RunnerReply> Deliver(string runId) => Map(await _r().Deliver(runId));
    public async Task<AetherMUDStudio.Core.RunnerReply> DeliverQueue(string payloadJson) => Map(await _r().DeliverQueue(payloadJson));
    public async Task<AetherMUDStudio.Core.RunnerReply> Requests() => Map(await _r().Requests());
    public async Task<AetherMUDStudio.Core.RunnerReply> Cancel(string runId) => Map(await _r().Cancel(runId));
}
