using System.Diagnostics;
using AetherMUDStudio.Core;

namespace AetherMUDStudio.Tasks;

public static class Program
{
    const string Version = OpsApp.Version;

    public static async Task<int> Main(string[] args)
    {
        var root = FindRoot();
        if (root == null) { Console.Error.WriteLine("Run this from inside the AetherMUD project (or set AETHERMUD_ROOT)."); return 2; }
        var state = Path.Combine(Environment.GetEnvironmentVariable("XDG_STATE_HOME") is { Length: > 0 } x ? x
                                 : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "state"), "aethermud-tasks");
        Directory.CreateDirectory(state);
        StudioLog.Init(state, "tasks " + Version);

        if (args.Contains("--self-test")) return SelfTest.Run(root);

        var proc = new RealProc();
        var runner = new LocalRunner(root, proc);
        var cat = new InstallCatalog(root, proc, Path.Combine(state, "install.log"));
        var clock = new RebootWindow(CachedUptime(root));

        if (args.Contains("--list"))
        {
            // Read only: the batch with the runner's states, and the installer list. Nothing is checked or started.
            var t = new ReadyToTest(runner, Path.Combine(state, "queue-list.json"));
            Console.WriteLine(await t.Refresh() ?? "Ready to Test batch:");
            foreach (var i in t.Items) Console.WriteLine($"  {i.StatusWord,-14} {i.Name} ({i.Req.DurationText})");
            cat.Load();
            Console.WriteLine("Installers (tools/studio/installers.txt):");
            foreach (var i in cat.Items) Console.WriteLine($"  apply-{i.Name}.sh  sha256 {i.Sha[..16]}");
            foreach (var p in cat.Problems) Console.WriteLine("  problem: " + p);
            Console.WriteLine(clock.Describe(DateTime.Now));
            return 0;
        }
        var next = new NextPrompt(root, state, proc, toTmux: NextPrompt.TmuxCopy, toEditor: NextPrompt.OpenInEditor);   /* 1.4.2 */
        if (args.Contains("--next-prompt"))
        {
            // Read only: prints the draft of the owner's next prompt (tools/studio/next_prompt.py). Nothing is started.
            var (ok, text) = await next.Generate();
            Console.Write(text.EndsWith('\n') ? text : text + "\n");
            return ok ? 0 : 1;
        }
        if (args.Length == 2 && args[0] == "--show") return await new OpsApp(root, proc, next).PrintOnly(args[1]);   /* 2.0.0, read only */
        if (args.Contains("--palettes")) { Console.Write(TasksTheme.PaletteText()); return 0; }   // read only

        // 1.4.0 Run in background (owner 2026-12-10). Only --background-start starts anything, and only after a typed y
        // in a terminal the owner is using; --background-run runs only a list confirmed that way in the last two minutes.
        var bg = new BgPaths(root, state);
        if (args.Length > 0 && args[0].StartsWith("--background", StringComparison.Ordinal))
            return await Background(args, root, state, bg, proc, runner, cat, clock);
        if (args.Length > 0)
        {
            Console.WriteLine("Usage: tasks.sh [--next-prompt | --self-test]   (no option: the game console)");
            return args.Contains("--help") ? 0 : 2;
        }

        // Owner rule 2026-11-30: only the owner presses its buttons. It never starts with redirected input or output, and
        // no command-line option checks, installs or rolls back anything.
        if (Console.IsInputRedirected || Console.IsOutputRedirected)
        { Console.Error.WriteLine("Tasks runs only in a terminal you are using yourself (input or output is redirected)."); return 2; }
        /* 2.0.0 (owner 2026-12-11): the game console for the simple workflow. The 1.x Ready to Test and installer page
           (TasksApp) is kept in the source for its self-tests but no longer opened. */
        new OpsApp(root, proc, next).Run();
        StudioLog.CleanExit();
        return 0;
    }

    /// <summary>The background verbs: status and stop (any terminal), plan (read only), start (typed y), run (the detached runner).</summary>
    static async Task<int> Background(string[] args, string root, string state, BgPaths bg, RealProc proc, LocalRunner runner, InstallCatalog cat, RebootWindow clock)
    {
        switch (args[0])
        {
            case "--background-status": Console.WriteLine(BgStatus.Line(bg)); return 0;
            case "--background-stop": Console.WriteLine(BgStatus.RequestStop(bg)); return 0;
            case "--background-run":
                {
                    if (args.Length != 3) return 2;
                    var dir = Path.GetFullPath(args[1]);
                    var stamp = Path.GetFileName(dir);
                    if (Path.GetDirectoryName(dir) != Path.GetFullPath(bg.Reports) || !BgPaths.StampRe.IsMatch(stamp)) { Console.Error.WriteLine("not a background folder"); return 2; }
                    FileStream? lk = null;
                    for (var n = 0; n < 5 && lk == null; n++) { lk = BgLock.TryTake(bg.Lock); if (lk == null) Thread.Sleep(300); }
                    if (lk == null) { File.WriteAllText(Path.Combine(dir, "refused.txt"), "Refused: another background run is active. Nothing ran.\n"); return 3; }
                    using (lk)
                    {
                        var jobsFile = Path.Combine(dir, "jobs.json");
                        var text = File.Exists(jobsFile) ? File.ReadAllText(jobsFile) : "";
                        var (jobs, why) = BgWorker.Validate(text, args[2], stamp, DateTime.UtcNow);
                        if (jobs == null) { File.WriteAllText(Path.Combine(dir, "refused.txt"), "Refused: " + why + ". Nothing ran.\n"); return 3; }
                        var o = System.Text.Json.Nodes.JsonNode.Parse(text)!.AsObject();
                        o["state"] = "started"; o["started_utc"] = DateTime.UtcNow.ToString("o"); o["pid"] = Environment.ProcessId;
                        File.WriteAllText(jobsFile, o.ToJsonString(new() { WriteIndented = true }));
                        var tests = new ReadyToTest(runner, Path.Combine(dir, "queue.json"));
                        cat.Load();
                        Func<TimeSpan, Task> sleep = t => Task.Delay(t);
                        var w = new BgWorker(bg, dir, stamp, new BgTests(tests, runner, sleep), cat, clock, () => GameStatus(root, proc), sleep, () => DateTime.Now);
                        return await w.Run(jobs);
                    }
                }
            case "--background-plan":
            case "--background-start":
                {
                    var kind = args.Length > 1 ? args[1] : "overnight";
                    var name = args.Length > 2 ? args[2] : null;
                    var start = args[0] == "--background-start";
                    if (start && (Console.IsInputRedirected || Console.IsOutputRedirected))
                    { Console.Error.WriteLine("A background run is confirmed only in a terminal you are using yourself."); return 2; }
                    var tests = new ReadyToTest(runner, Path.Combine(state, "queue-list.json"));
                    if (await tests.Refresh() is { } err) { Console.WriteLine(err); return 1; }
                    cat.Load();
                    var (jobs, left, why) = BgPlanner.Build(kind, name, tests.AllRequests, cat.Items, WorkList.LiveFromLog(cat.LogFile),
                        tests.PlanRunAll().Run.Select(r => r.Id).ToList(), id => tests.PlanRunThis(id).Run.Select(r => r.Id).ToList());
                    if (why != null) { Console.WriteLine(why); return 1; }
                    Console.WriteLine(BgPlanner.ConfirmText(kind, jobs, left));
                    if (!start) return 0;
                    var active = await runner.Active();
                    if (BgStatus.StartBlocker(bg, !active.ConnectionOk || active.Stdout.Trim() is not ("[]" or ""), BgStatus.InstallerRunning()) is { } no)
                    { Console.WriteLine(no); return 1; }
                    var loggedOut = false;
                    if (jobs.Any(j => j.Kind == BgJob.Install && j.Restarts))
                    {
                        Console.Write("\nA job stops and starts the game. Is everyone logged out (or will be by then)? Type y: ");
                        if (!WorkList.TypedYes(Console.ReadLine())) { Console.WriteLine("Not started."); return 1; }
                        loggedOut = true;
                    }
                    Console.Write($"\nStart these {jobs.Count} job(s) in the background now? Type y: ");
                    if (!WorkList.TypedYes(Console.ReadLine())) { Console.WriteLine("Not started."); return 1; }
                    var (ok, msg) = BgLaunch.Start(bg, kind, jobs, loggedOut);
                    Console.WriteLine(msg);
                    return ok ? 0 : 1;
                }
        }
        Console.WriteLine("Unknown background option " + args[0]);
        return 2;
    }

    internal static async Task<GameState> GameStatus(string root, IProc proc)
    {
        var (_, o) = await proc.Run(Path.Combine(root, "mud.sh"), new[] { "status" }, root, 30);
        return GameState.Parse(o);
    }

    static string? FindRoot()
    {
        var env = Environment.GetEnvironmentVariable("AETHERMUD_ROOT");
        foreach (var start in new[] { env, Environment.CurrentDirectory, AppContext.BaseDirectory })
        {
            if (string.IsNullOrEmpty(start)) continue;
            for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "mud.sh")) && File.Exists(Path.Combine(d.FullName, "tools", "testsuite", "run_suite.py")))
                    return d.FullName;
        }
        return null;
    }

    /// <summary>./mud.sh status (read only), at most every 30 s.</summary>
    static Func<TimeSpan?> CachedUptime(string root)
    {
        DateTime at = DateTime.MinValue; TimeSpan? last = null;
        return () =>
        {
            if (DateTime.UtcNow - at < TimeSpan.FromSeconds(30)) return last is { } l ? l + (DateTime.UtcNow - at) : null;
            at = DateTime.UtcNow;
            try
            {
                var psi = new ProcessStartInfo(Path.Combine(root, "mud.sh")) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, WorkingDirectory = root };
                psi.ArgumentList.Add("status");
                using var p = Process.Start(psi)!;
                var o = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(10_000)) { try { p.Kill(true); } catch { } }
                last = RebootWindow.FromStatus(o);
            }
            catch { last = null; }
            return last;
        };
    }
}
