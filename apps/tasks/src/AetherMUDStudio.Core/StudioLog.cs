using System.Text;

namespace AetherMUDStudio.Core;

/// <summary>1.6.3: crash files and a small session log, so an unexpected close leaves evidence.
/// Folder: %APPDATA%\AetherMUDStudio\ (logs\studio-yyyyMMdd.log, crash\crash-yyyyMMdd-HHmmss.txt, running.flag).
/// The session log holds one line per action (tab, button, runner verb with exit code and duration). Callers pass
/// only verbs and states, never payloads, codes, tokens or passwords; every line is also redacted (endpoint, IPs).
/// running.flag exists while Studio runs; finding it at start means the last session did not close normally
/// (a .NET crash, or a kill from outside: power, Windows update, out of memory).</summary>
public static class StudioLog
{
    public sealed record PreviousEnd(DateTime FlagUtc, string? CrashFile, string[] LastLines);

    static readonly object Gate = new();
    static readonly Queue<string> Recent = new();
    const int RecentMax = 200;
    const int KeepDays = 14;
    static string? _dir;
    static string _version = "";
    static int _crashWritten;

    public static string? Dir => _dir;
    public static string LogDir => Path.Combine(_dir ?? ".", "logs");
    public static string CrashDir => Path.Combine(_dir ?? ".", "crash");
    static string Flag => Path.Combine(_dir ?? ".", "running.flag");
    /// <summary>Set by Init when the previous session ended without a clean exit; null otherwise.</summary>
    public static PreviousEnd? LastEnd { get; private set; }
    /// <summary>Context added to a crash file (current tab, Tasks state). Set by the window.</summary>
    public static Func<string>? Context { get; set; }

    public static void Init(string appDir, string version)
    {
        lock (Gate)
        {
            _dir = appDir; _version = version;
            Directory.CreateDirectory(LogDir); Directory.CreateDirectory(CrashDir);
            LastEnd = null;
            if (File.Exists(Flag))
            {
                var flagTime = File.GetLastWriteTimeUtc(Flag);
                var crash = Directory.GetFiles(CrashDir, "crash-*.txt").Where(f => File.GetLastWriteTimeUtc(f) >= flagTime)
                    .OrderByDescending(f => f).FirstOrDefault();
                LastEnd = new PreviousEnd(flagTime, crash, TailOfLogs(40));
            }
            Prune();
            File.WriteAllText(Flag, $"Studio {version} started {DateTime.UtcNow:O}\n");
        }
        Info($"start Studio {version} on {Environment.OSVersion}");
    }

    /// <summary>Normal exit: removes running.flag.</summary>
    public static void CleanExit()
    {
        Info("clean exit");
        lock (Gate) { try { if (_dir != null && File.Exists(Flag)) File.Delete(Flag); } catch { } }
    }

    public static void Info(string line)
    {
        var text = $"{DateTime.UtcNow:yyyy-MM-ddTHH:mm:ss.fffZ} {Clean(line)}";
        lock (Gate)
        {
            Recent.Enqueue(text);
            while (Recent.Count > RecentMax) Recent.Dequeue();
            if (_dir == null) return;
            try { File.AppendAllText(Path.Combine(LogDir, $"studio-{DateTime.UtcNow:yyyyMMdd}.log"), text + "\n"); } catch { }
        }
    }

    /// <summary>Writes one crash file and returns its path (null if logging is not set up). Safe to call from
    /// any thread and from the unhandled-exception handlers; never throws.</summary>
    public static string? WriteCrash(Exception e, string source)
    {
        try
        {
            if (_dir == null) return null;
            Interlocked.Increment(ref _crashWritten);
            var sb = new StringBuilder();
            sb.AppendLine($"AetherMUD Studio {_version} crash report");
            sb.AppendLine($"Time (UTC): {DateTime.UtcNow:O}");
            sb.AppendLine($"Source: {source}");
            sb.AppendLine($"Windows: {Environment.OSVersion}; .NET {Environment.Version}");
            string ctx;
            try { ctx = Context?.Invoke() ?? ""; } catch (Exception ce) { ctx = "context unavailable: " + ce.GetType().Name; }
            if (ctx.Length > 0) sb.AppendLine("Context: " + ctx);
            sb.AppendLine();
            sb.AppendLine("Exception:");
            sb.AppendLine(e.ToString());
            sb.AppendLine();
            sb.AppendLine($"Last {RecentMax} session log lines:");
            lock (Gate) foreach (var l in Recent) sb.AppendLine(l);
            var path = Path.Combine(CrashDir, $"crash-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.txt");
            File.WriteAllText(path, Clean(sb.ToString()));
            Info($"crash file written ({source}: {e.GetType().Name})");
            return path;
        }
        catch { return null; }
    }

    /// <summary>Text for "Copy for Assistant" and "Send to Fedora": the crash file, or the log tail when the
    /// process was killed without an exception. Redacted, at most 256 KB.</summary>
    public static string ReportText(PreviousEnd end)
    {
        var body = end.CrashFile != null && File.Exists(end.CrashFile)
            ? File.ReadAllText(end.CrashFile)
            : $"AetherMUD Studio closed unexpectedly (no .NET exception was recorded; the process ended from outside or the\n" +
              $"crash happened before logging started). Session started (UTC): {end.FlagUtc:O}\nLast session log lines:\n" +
              string.Join("\n", end.LastLines);
        body = Clean(body);
        return body.Length > 256_000 ? body[..256_000] + "\n[cut at 256 KB]" : body;
    }

    /// <summary>Removes running.flag's evidence after the notice was shown, so it is shown once.</summary>
    public static void AcknowledgeLastEnd() { LastEnd = null; }

    static string Clean(string s)
    {
        try { return Redactor.Redact(s, new Dictionary<string, int>()); } catch { return s; }
    }

    static string[] TailOfLogs(int n)
    {
        try
        {
            var f = Directory.GetFiles(LogDir, "studio-*.log").OrderByDescending(x => x).FirstOrDefault();
            if (f == null) return Array.Empty<string>();
            var lines = File.ReadAllLines(f);
            return lines.Skip(Math.Max(0, lines.Length - n)).ToArray();
        }
        catch { return Array.Empty<string>(); }
    }

    static void Prune()
    {
        var cutoff = DateTime.UtcNow.AddDays(-KeepDays);
        foreach (var d in new[] { LogDir, CrashDir })
            foreach (var f in Directory.GetFiles(d))
                try { if (File.GetLastWriteTimeUtc(f) < cutoff) File.Delete(f); } catch { }
    }
}
