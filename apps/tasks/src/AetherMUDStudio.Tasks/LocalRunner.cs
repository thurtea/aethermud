using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using AetherMUDStudio.Core;

namespace AetherMUDStudio.Tasks;

/// <summary>Runs one program on this machine with fixed arguments (never through a shell) and returns its
/// exit code and output. Lines are passed to onLine as they arrive.</summary>
public interface IProc
{
    Task<(int Code, string Out)> Run(string exe, IReadOnlyList<string> args, string cwd, int timeoutS,
                                     string? stdin = null, Action<string>? onLine = null, CancellationToken ct = default);
}

public sealed class RealProc : IProc
{
    public const string Setsid = "/usr/bin/setsid";

    public async Task<(int Code, string Out)> Run(string exe, IReadOnlyList<string> args, string cwd, int timeoutS,
                                                  string? stdin = null, Action<string>? onLine = null, CancellationToken ct = default)
    {
        // Every child starts in a session of its own (setsid --wait keeps the exit code and waits for it), so
        // closing or losing this terminal never sends SIGHUP to an installer or to the game an installer starts.
        // The driver installs its own SIGHUP handler (backend.c:111) that shuts the game down with exit code 0,
        // so nohup in mud.sh does not protect it (2026-11-30 07:32: the live game stopped that way).
        var detach = File.Exists(Setsid);
        var psi = new ProcessStartInfo(detach ? Setsid : exe)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = cwd,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        if (detach) { psi.ArgumentList.Add("--wait"); psi.ArgumentList.Add(exe); }
        foreach (var a in args) psi.ArgumentList.Add(a);
        Process p;
        try { p = Process.Start(psi)!; }
        catch (Exception e) { return (-1, "Could not start " + Path.GetFileName(exe) + ": " + e.Message); }
        var sb = new StringBuilder();
        var gate = new object();
        void Line(string? l) { if (l == null) return; lock (gate) sb.AppendLine(l); onLine?.Invoke(l); }
        p.OutputDataReceived += (_, e) => Line(e.Data);
        p.ErrorDataReceived += (_, e) => Line(e.Data);
        p.BeginOutputReadLine(); p.BeginErrorReadLine();
        if (stdin != null) await p.StandardInput.WriteAsync(stdin);
        p.StandardInput.Close();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(timeoutS));
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException)
        {
            // Only the runner verbs have short timeouts; an installer is never killed (it would leave the
            // game half installed), so installers are started with a very long timeout.
            try { p.Kill(true); } catch { }
            Line($"(no answer within {timeoutS} s; stopped waiting)");
            return (-1, sb.ToString());
        }
        p.WaitForExit();
        lock (gate) return (p.ExitCode, sb.ToString());
    }
}

/// <summary>The fixed runner verbs, run on this machine: python3 -I tools/testsuite/run_suite.py verb args.
/// The same verbs the Windows Studio sends over SSH; the runner decides everything (start-exclusive refuses
/// while any run is active).</summary>
public sealed class LocalRunner(string root, IProc proc) : IQueueRunner
{
    static readonly Regex RunIdRe = new(@"^suite-\d{8}-\d{6}-[0-9a-f]{6}$");
    static readonly Regex WordRe = new(@"^[a-z][a-z0-9_\-]{0,40}$");
    string RunnerPath => Path.Combine(root, "tools", "testsuite", "run_suite.py");

    async Task<RunnerReply> Call(string[] verb, int timeoutS, string? stdin = null)
    {
        if (!File.Exists(RunnerPath)) return new RunnerReply(false, -1, "", "runner not found: " + RunnerPath);
        var (code, outp) = await proc.Run("python3", new[] { "-I", RunnerPath }.Concat(verb).ToList(), root, timeoutS, stdin);
        StudioLog.Info($"local runner {string.Join(" ", verb)}: exit {code}");
        return new RunnerReply(code != -1 || outp.TrimStart().StartsWith("{") || outp.TrimStart().StartsWith("["), code, outp,
                               code == 0 ? "" : FirstLine(outp));
    }
    static string FirstLine(string s) => s.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l != "") ?? "no output";
    static RunnerReply Refused(string why) => new(true, -1, "", "Studio refused to run it: " + why);

    public Task<RunnerReply> StartExclusive(string suite) => WordRe.IsMatch(suite) ? Call(new[] { "start-exclusive", suite }, 60) : Task.FromResult(Refused("bad suite name"));
    public Task<RunnerReply> Status(string runId) => RunIdRe.IsMatch(runId) ? Call(new[] { "status", runId }, 30) : Task.FromResult(Refused("bad run id"));
    public Task<RunnerReply> Active() => Call(new[] { "active" }, 30);
    public Task<RunnerReply> Latest(string suite) => WordRe.IsMatch(suite) ? Call(new[] { "list", suite, "1" }, 30) : Task.FromResult(Refused("bad suite name"));
    public Task<RunnerReply> Deliver(string runId) => RunIdRe.IsMatch(runId) ? Call(new[] { "deliver", runId }, 180) : Task.FromResult(Refused("bad run id"));
    public Task<RunnerReply> DeliverQueue(string payloadJson) => payloadJson.Length > 400_000 ? Task.FromResult(Refused("queue payload too large")) : Call(new[] { "deliver-queue" }, 300, payloadJson);
    public Task<RunnerReply> Requests() => Call(new[] { "requests" }, 60);
    public Task<RunnerReply> Cancel(string runId) => RunIdRe.IsMatch(runId) ? Call(new[] { "cancel", runId }, 60) : Task.FromResult(Refused("bad run id"));
    /// <summary>View Result: the runner's plain summary of one run (read only).</summary>
    public Task<RunnerReply> Summary(string runId) => RunIdRe.IsMatch(runId) ? Call(new[] { "summary", runId }, 30) : Task.FromResult(Refused("bad run id"));
}
