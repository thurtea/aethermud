using Terminal.Gui;
using AetherMUDStudio.Core;

namespace AetherMUDStudio.Tasks;

/// <summary>Offline checks (--self-test). Fake processes only: no installer, runner verb or game command runs.
/// The installer files are throwaway scripts in a temporary tree that are never executed. T24 alone starts one
/// real /bin/sh through RealProc that reads its own /proc entry and exits 3. T32 alone runs the real
/// tools/studio/next_prompt.py (read only) on a throwaway tree.</summary>
public static class SelfTest
{
    sealed class FakeProc : IProc
    {
        public readonly List<string> Calls = new();
        public Func<string, IReadOnlyList<string>, (int, string)> Answer = (_, _) => (0, "");
        public Task<(int Code, string Out)> Run(string exe, IReadOnlyList<string> args, string cwd, int timeoutS, string? stdin = null,
                                                Action<string>? onLine = null, CancellationToken ct = default)
        {
            Calls.Add(Path.GetFileName(exe) + " " + string.Join(" ", args));
            var (c, o) = Answer(exe, args);
            foreach (var l in o.Split('\n')) onLine?.Invoke(l);
            return Task.FromResult((c, o));
        }
    }

    static int _pass, _fail;
    static void Ok(string name, bool v, string detail = "")
    {
        if (v) _pass++; else _fail++;
        Console.WriteLine($"{(v ? "PASS" : "FAIL")} {name}{(v || detail == "" ? "" : " :: " + detail)}");
    }

    public static int Run(string realRoot)
    {
        var tmp = Path.Combine(Path.GetTempPath(), "tasks-selftest-" + Guid.NewGuid().ToString("N")[..8]);
        try { Body(tmp).GetAwaiter().GetResult(); NextPromptTests(Path.Combine(tmp, "np"), realRoot).GetAwaiter().GetResult(); ColorTests(Path.Combine(tmp, "colors")); WorkListTests(Path.Combine(tmp, "work")); BackgroundTests(Path.Combine(tmp, "bg")).GetAwaiter().GetResult(); }
        finally { try { Directory.Delete(tmp, true); } catch { } }
        Console.WriteLine($"SUMMARY self-test {_pass} / {_pass + _fail}");
        return _fail == 0 ? 0 : 1;
    }

    static async Task Body(string root)
    {
        // a throwaway tree: never executed (FakeProc answers instead)
        Directory.CreateDirectory(Path.Combine(root, "scripts"));
        Directory.CreateDirectory(Path.Combine(root, "tools", "studio"));
        Directory.CreateDirectory(Path.Combine(root, "backups"));
        foreach (var n in new[] { "alpha-1", "beta-2", "gamma-3" }) File.WriteAllText(Path.Combine(root, "scripts", $"apply-{n}.sh"), "#!/bin/false\n");
        File.CreateSymbolicLink(Path.Combine(root, "scripts", "apply-linked-4.sh"), Path.Combine(root, "scripts", "apply-alpha-1.sh"));
        File.WriteAllText(Path.Combine(root, "tools", "studio", "installers.txt"),
            "# test list\nalpha-1\nbeta-2\ngamma-3\nmissing-9\nBad_Name\nlinked-4\n../etc\n");
        File.WriteAllText(Path.Combine(root, "backups", "beta-2-20261130-051832.tgz"), "");
        File.WriteAllText(Path.Combine(root, "backups", "beta-2x-20261130-051832.tgz"), "");
        File.WriteAllText(Path.Combine(root, "backups", "alpha-1-20261130-0518.tgz"), "");

        // T01-T04 check wording (real wording from scripts/)
        Ok("T01 'check OK: ready to install' is ready", InstallCatalog.Classify(0, "check OK: ready to install 4 files (4 replaced, 0 new).") == InstState.Ready);
        Ok("T02 already installed wordings", InstallCatalog.Classify(0, "check OK: already installed, nothing to do") == InstState.AlreadyInstalled &&
           InstallCatalog.Classify(0, "Everything is already installed. Nothing to do.") == InstState.AlreadyInstalled);
        Ok("T03 new-files library wording (castle)", InstallCatalog.Classify(0, "castle-20261126: 1 new file(s), state ready") == InstState.Ready &&
           InstallCatalog.Classify(0, "castle-20261126: 1 new file(s), state applied") == InstState.AlreadyInstalled &&
           InstallCatalog.Classify(0, "castle-20261126: 1 new file(s), state partial") == InstState.Refused);
        Ok("T04 a non-zero exit is a refusal even with ready text", InstallCatalog.Classify(2, "check OK: ready to install") == InstState.Refused &&
           InstallCatalog.Classify(0, "REFUSED: live drift") == InstState.Refused);

        // T05 the fixed list
        var fake = new FakeProc();
        var now = new DateTime(2026, 11, 30, 12, 0, 0);
        var cat = new InstallCatalog(root, fake, Path.Combine(root, "install.log"), () => now);
        cat.Load();
        Ok("T05 only valid, existing, non-symlink names from the list are offered",
           string.Join(",", cat.Items.Select(i => i.Name)) == "alpha-1,beta-2,gamma-3" && cat.Problems.Count == 4,
           string.Join(" | ", cat.Problems));

        TimeSpan? up = TimeSpan.FromHours(2);
        var clock = new RebootWindow(() => up);
        var a = cat.Find("alpha-1")!;

        // T06 install needs a ready check first, and runs nothing without it
        fake.Calls.Clear();
        var st = await cat.Install(a, clock);
        Ok("T06 install without a check runs nothing", st == InstState.NotChecked && fake.Calls.Count == 0, string.Join(";", fake.Calls));

        fake.Answer = (exe, args) => args.Count == 1 && args[0] == "--check" ? (0, "check OK: ready to install 1 file") : (0, "FILES INSTALLED");
        await cat.Check(a);
        Ok("T07 after a ready check the install is allowed", cat.InstallBlocker(a, clock) == null, cat.InstallBlocker(a, clock) ?? "");
        now = now.AddMinutes(InstallCatalog.CheckValidMinutes + 1);
        Ok("T08 a stale check blocks the install", cat.InstallBlocker(a, clock)?.Contains("older") == true);
        now = now.AddMinutes(-(InstallCatalog.CheckValidMinutes + 1));
        File.AppendAllText(a.Script, "# changed\n");
        Ok("T09 a changed script blocks the install", cat.InstallBlocker(a, clock)?.Contains("changed") == true);
        await cat.Check(a);
        up = TimeSpan.FromHours(23) + TimeSpan.FromMinutes(56);
        Ok("T10 the reboot window blocks the install", cat.InstallBlocker(a, clock)?.Contains("reboot") == true);
        up = TimeSpan.FromHours(2);
        fake.Calls.Clear();
        st = await cat.Install(a, clock);
        Ok("T11 a confirmed install runs the script once with no arguments, then needs a new check",
           st == InstState.Installed && fake.Calls.SequenceEqual(new[] { "apply-alpha-1.sh " }) && cat.InstallBlocker(a, clock) != null,
           string.Join(";", fake.Calls));

        // T12-T15 queue: each install waits for the owner
        var q = new InstallQueue(cat);
        q.Add("alpha-1"); q.Add("beta-2"); q.Add("gamma-3");
        Ok("T12 a name twice or outside the list is refused", q.Add("beta-2") == "Already queued." && q.Add("zeta-0") == "Not in the installer list.");
        fake.Calls.Clear();
        fake.Answer = (exe, args) => Path.GetFileName(exe) switch
        {
            "apply-alpha-1.sh" => (0, "Everything is already installed. Nothing to do."),
            "apply-beta-2.sh" when args.Count == 1 => (0, "check OK: ready to install 2 files"),
            "apply-gamma-3.sh" when args.Count == 1 => (2, "REFUSED: live drift"),
            _ => (0, "FILES INSTALLED AND BOOT CHECK PASSED"),
        };
        var msg = await q.Advance(clock);
        Ok("T13 queue passes over an installed entry and waits on the first ready one, installing nothing",
           q.Waiting == "beta-2" && fake.Calls.SequenceEqual(new[] { "apply-alpha-1.sh --check", "apply-beta-2.sh --check" }), msg + " " + string.Join(";", fake.Calls));
        msg = await q.Answer(true, clock);
        Ok("T14 Install installs exactly that one; a refused check then stops the queue without installing",
           fake.Calls.Count(c => c == "apply-beta-2.sh ") == 1 && !fake.Calls.Contains("apply-gamma-3.sh ") && !q.Running && msg.Contains("stopped"),
           msg + " " + string.Join(";", fake.Calls));
        var q2 = new InstallQueue(cat); q2.Add("beta-2"); fake.Calls.Clear();
        await q2.Advance(clock); await q2.Answer(false, clock);
        Ok("T15 Skip installs nothing", !fake.Calls.Contains("apply-beta-2.sh "), string.Join(";", fake.Calls));

        // T16 rollback only from this installer's own backups
        var b = cat.Find("beta-2")!;
        Ok("T16 rollback lists only this installer's backups", string.Join(",", cat.Backups(b)) == "backups/beta-2-20261130-051832.tgz" && cat.Backups(a).Count == 0,
           string.Join(",", cat.Backups(b)));
        fake.Calls.Clear();
        var (rok, _) = await cat.RollbackCheck(b, "backups/beta-2x-20261130-051832.tgz");
        var rdone = await cat.Rollback(b, "../outside.tgz", clock);
        Ok("T17 a foreign backup path is refused without running anything", !rok && !rdone && fake.Calls.Count == 0, string.Join(";", fake.Calls));

        // T21-T23 restart wording, full unedited output saved for every run
        Ok("T21 restart wording from the installers' own check text",
           InstallCatalog.Restart("The install stops and starts the game once (std/ files need a full restart).").StartsWith("YES") &&
           InstallCatalog.Restart("No stop or start is needed. After install: help face").StartsWith("no") &&
           InstallCatalog.Restart("castle-20261126: 1 new file(s), state ready").StartsWith("not stated"));
        var raw = "== checking\r\n  weird   spacing\t and tabs\nREFUSED: 1 connection(s) open on the game port\n";
        fake.Answer = (exe, args) => (2, raw);
        await cat.Check(b);
        var saved = b.LastLogFile != null && File.Exists(b.LastLogFile) ? File.ReadAllText(b.LastLogFile) : "";
        Ok("T22 the full output of a check is saved unedited, with a header naming script, sha256 and exit code",
           saved.EndsWith(raw) && saved.StartsWith("# ") && saved.Contains("apply-beta-2.sh --check") && saved.Contains(b.Sha) && saved.Contains("exit 2"),
           saved.Length.ToString());
        Ok("T23 the installer's own connection refusal is a refused check, and Install stays blocked",
           b.State == InstState.Refused && cat.InstallBlocker(b, clock) != null);

        // T25-T28 Install All (owner 2026-12-08): every check first, one confirmation, re-check before each, stop at the first problem
        var ia = new InstallAll(cat);
        fake.Calls.Clear();
        fake.Answer = (exe, args) => Path.GetFileName(exe) switch
        {
            "apply-gamma-3.sh" when args.Count == 1 => (2, "REFUSED: live drift"),
            _ when args.Count == 1 => (0, "check OK: ready to install 1 file"),
            _ => (0, "FILES INSTALLED AND BOOT CHECK PASSED"),
        };
        var why = await ia.CheckAll(clock);
        Ok("T25 Install All: one refused check means nothing installs and nothing is offered",
           why != null && why.Contains("gamma-3") && ia.Ready.Count == 0 && fake.Calls.All(c => c.EndsWith("--check")),
           (why ?? "") + " " + string.Join(";", fake.Calls));
        fake.Calls.Clear();
        fake.Answer = (exe, args) => Path.GetFileName(exe) switch
        {
            "apply-alpha-1.sh" when args.Count == 1 => (0, "Everything is already installed. Nothing to do."),
            _ when args.Count == 1 => (0, "check OK: ready to install 1 file"),
            _ => (0, "FILES INSTALLED AND BOOT CHECK PASSED"),
        };
        why = await ia.CheckAll(clock);
        Ok("T26 Install All: checking alone installs nothing; installed entries are passed over",
           why == null && string.Join(",", ia.Ready.Select(i => i.Name)) == "beta-2,gamma-3" && fake.Calls.All(c => c.EndsWith("--check")),
           (why ?? "") + " " + string.Join(";", fake.Calls));
        fake.Calls.Clear();
        var allMsg = await ia.InstallChecked(clock);
        Ok("T27 Install All: after the one confirmation, each is checked again and installed once, in order",
           fake.Calls.SequenceEqual(new[] { "apply-beta-2.sh --check", "apply-beta-2.sh ", "apply-gamma-3.sh --check", "apply-gamma-3.sh " }) && allMsg.Contains("finished"),
           allMsg + " " + string.Join(";", fake.Calls));
        await ia.CheckAll(clock);
        fake.Calls.Clear();
        fake.Answer = (exe, args) => Path.GetFileName(exe) switch
        {
            _ when args.Count == 1 => (0, "check OK: ready to install 1 file"),
            "apply-beta-2.sh" => (1, "FAILED: start or boot check failed"),
            _ => (0, "FILES INSTALLED AND BOOT CHECK PASSED"),
        };
        allMsg = await ia.InstallChecked(clock);
        Ok("T28 Install All: a failed install stops the rest",
           fake.Calls.Contains("apply-beta-2.sh ") && !fake.Calls.Contains("apply-gamma-3.sh ") && !fake.Calls.Contains("apply-gamma-3.sh --check") && allMsg.Contains("stopped") && !ia.Running,
           allMsg + " " + string.Join(";", fake.Calls));

        // T33-T36 test before install (1.3.0, owner 2026-12-08)
        List<TestRequest> Reqs(string json) => TestRequest.ParseAll(json, out _);
        var rq = Reqs("[{\"id\":\"alpha-1\",\"suite\":\"a\",\"state\":\"passed\"},{\"id\":\"beta-2\",\"suite\":\"b\",\"state\":\"failed\"}," +
                      "{\"id\":\"gamma-3\",\"suite\":\"g\",\"state\":\"superseded\"},{\"id\":\"gamma-new\",\"suite\":\"g\",\"state\":\"ready\",\"candidate\":\"worktrees/gamma-3\"}]");
        var gB = TestGates.Blocker("beta-2", rq, true) ?? "";
        var gG = TestGates.Blocker("gamma-3", rq, true) ?? "";
        Ok("T33 test gate: passed or no request allows; failed blocks; a superseded request yields to the current one for that candidate; nothing loaded blocks",
           TestGates.Blocker("alpha-1", rq, true) == null && gB.Contains("beta-2") && gB.Contains("FAILED") && gG.Contains("gamma-new") &&
           TestGates.Blocker("delta-9", rq, true) == null && TestGates.Blocker("alpha-1", rq, false) != null, gB + " | " + gG);

        fake.Calls.Clear();
        fake.Answer = (_, args) => args.Count == 1 ? (0, "check OK: ready to install 1 file") : (0, "FILES INSTALLED AND BOOT CHECK PASSED");
        var alpha = cat.Find("alpha-1")!;
        await cat.Check(alpha);
        cat.TestGate = n => TestGates.Blocker(n, Reqs("[{\"id\":\"alpha-1\",\"suite\":\"a\",\"state\":\"failed\"}]"), true);
        var b1 = cat.InstallBlocker(alpha, clock) ?? "";
        var st1 = await cat.Install(alpha, clock);
        var installCalls = fake.Calls.Count(c => c == "apply-alpha-1.sh ");
        cat.TestGate = n => TestGates.Blocker(n, Reqs("[{\"id\":\"alpha-1\",\"suite\":\"a\",\"state\":\"passed\"}]"), true);
        var b2 = cat.InstallBlocker(alpha, clock);
        Ok("T34 Install refuses an installer whose test failed (nothing runs) and allows it once the test passed",
           b1.Contains("has not passed") && st1 != InstState.Installed && installCalls == 0 && b2 == null, $"{b1} | {st1} | {b2}");

        fake.Calls.Clear();
        cat.TestGate = n => TestGates.Blocker(n, Reqs("[{\"id\":\"gamma-3\",\"suite\":\"g\",\"state\":\"ready\"}]"), true);
        var why33 = await ia.CheckAll(clock) ?? "";
        Ok("T35 Install All: one installer whose test has not passed stops it before any --check, nothing offered",
           why33.Contains("gamma-3") && why33.Contains("has not passed") && fake.Calls.Count == 0 && ia.Ready.Count == 0, why33);

        fake.Calls.Clear();
        cat.TestGate = n => TestGates.Blocker(n, Reqs("[]"), true);
        var why36 = await ia.CheckAll(clock, null, new[] { "beta-2" });
        Ok("T36 Test, then Install offers only the named installers (beta-2 alone is checked and ready)",
           why36 == null && fake.Calls.SequenceEqual(new[] { "apply-beta-2.sh --check" }) && ia.Ready.Select(i => i.Name).SequenceEqual(new[] { "beta-2" }),
           (why36 ?? "") + " " + string.Join(";", fake.Calls));
        ia.Ready.Clear(); cat.TestGate = null;

        // T18-T19 uptime
        Ok("T18 ps etime forms", RebootWindow.ParseEtime("01:04") == TimeSpan.FromSeconds(64) && RebootWindow.ParseEtime("03:56:10") == new TimeSpan(3, 56, 10) &&
           RebootWindow.ParseEtime("1-00:02:03") == new TimeSpan(1, 0, 2, 3) && RebootWindow.ParseEtime("x") == null);
        Ok("T19 mud.sh status parsing", RebootWindow.FromStatus("[mud] RUNNING - PID 1, port 1122\n[mud] Uptime: 23:59:01\n") == new TimeSpan(23, 59, 1) &&
           RebootWindow.FromStatus("[mud] NOT running\n") == null);

        // T20 runner verbs refuse bad ids without running anything
        fake.Calls.Clear();
        var r = new LocalRunner(root, fake);
        var x1 = await r.Status("suite-1; rm -rf /"); var x2 = await r.StartExclusive("Bad Suite"); var x3 = await r.Cancel("../x");
        Ok("T20 the runner adapter refuses bad run ids and suite names", fake.Calls.Count == 0 && x1.ExitCode == -1 && x2.ExitCode == -1 && x3.ExitCode == -1);

        // T24 a real child runs in its own session (a closed terminal cannot hang up an installer or the game)
        static string Sid(string stat) { var f = stat[(stat.LastIndexOf(')') + 2)..].Split(' '); return f[3]; }
        var mine = Sid(File.ReadAllText("/proc/self/stat"));
        var (code, outp) = await new RealProc().Run("/bin/sh", new[] { "-c", "cat /proc/$$/stat; exit 3" }, root, 20);
        var child = outp.Trim().Length > 0 && outp.Contains(')') ? Sid(outp.Trim()) : "";
        Ok("T24 children start in their own session and keep their exit code",
           File.Exists(RealProc.Setsid) && code == 3 && child != "" && child != mine, $"code {code} child sid '{child}' own sid {mine}");
    }

    /// <summary>T29-T32: Next Prompt. T29-T31 with fake processes; T32 runs the real generator (read only) against a
    /// throwaway tree with a fixed clock. AETHERMUD_NEXT_PROMPT may name the script to test (a staged copy).</summary>
    static async Task NextPromptTests(string root, string realRoot)
    {
        var state = Path.Combine(root, "state");
        Directory.CreateDirectory(Path.Combine(root, "tools", "studio"));
        Directory.CreateDirectory(state);
        var fake = new FakeProc();
        var desk = new Dictionary<string, string> { ["WAYLAND_DISPLAY"] = "wayland-0" };   // a local desktop session
        var np = new NextPrompt(root, state, fake, Path.Combine(root, "no-such-wl-copy"), k => desk.TryGetValue(k, out var v) ? v : null);

        // T29 missing script: nothing runs
        var (ok0, msg0) = await np.Generate();
        Ok("T29 Next Prompt: a missing next_prompt.py runs nothing and says so", !ok0 && fake.Calls.Count == 0 && msg0.Contains("missing"), msg0);

        // T30 the one call, its arguments, and a failed or wrong answer is not a prompt
        File.WriteAllText(np.Script, "# never executed: FakeProc answers\n");
        fake.Answer = (_, _) => (0, "First, read CLAUDE.md and confirm.\nState:\n");
        var (ok1, t1) = await np.Generate();
        var call = fake.Calls.LastOrDefault() ?? "";
        fake.Answer = (_, _) => (1, "Traceback: boom");
        var (ok2, t2) = await np.Generate();
        fake.Answer = (_, _) => (0, "something else");
        var (ok3, _) = await np.Generate();
        Ok("T30 Next Prompt: runs only 'python3 -I <script> --root <root> --state <state>'; a failure or other text is not a prompt",
           ok1 && t1.StartsWith(NextPrompt.Header) && call == $"python3 -I {np.Script} --root {root} --state {state}" && !ok2 && t2.Contains("boom") && !ok3,
           call);

        // T31 Copy without a clipboard tool saves the exact text; Save writes the same file
        var text = "First, read CLAUDE.md\nline two\n";
        var said = np.Copy(text);
        var saved1 = File.Exists(np.SaveFile) ? File.ReadAllText(np.SaveFile) : "";
        File.Delete(np.SaveFile);
        var (sok, smsg) = np.Save(text + "edited\n");
        Ok("T31 Next Prompt: Copy without wl-copy saves the exact text and says where; Save writes next-prompt.txt and names the full path",
           said.Contains("saved instead") && said.Contains(np.SaveFile) && saved1 == text && sok && smsg == "Saved to " + np.SaveFile
           && File.ReadAllText(np.SaveFile) == text + "edited\n", said + " | " + smsg);

        // T60-T63 (1.3.6, owner 2026-12-09): mouse codes, the Save guard, Copy over SSH, the box ignores the mouse
        var junk = "5;41;43M;26;7M2;100;64M";
        var mixed = "First, read CLAUDE.md\x1b[<35;41;43Mline two\x1b[<0;10;5m\n[<64;3;9Mend 3;4 kept\x1b[M !!\n";
        Ok("T60 Next Prompt: terminal mouse codes are stripped (the 2026-12-09 junk, SGR with and without ESC, X10); other text stays",
           NextPrompt.StripMouse(junk) == "" && NextPrompt.StripMouse(mixed) == "First, read CLAUDE.md" + "line two\nend 3;4 kept\n",
           NextPrompt.StripMouse(mixed).Replace("\x1b", "ESC"));
        var good = File.ReadAllText(np.SaveFile);
        var (j1, m1) = np.Save(junk);
        var (j2, m2) = np.Save("");
        var (j3, _) = np.Save("Go on the decisions as written.\n");
        var (j4, _) = np.Save("First, read CLAUDE.md" + junk + "\nnext\n");
        Ok("T61 Next Prompt: Save never overwrites with text that has no 'First, read CLAUDE.md' line (mouse junk, empty, other text); a prompt is saved without its mouse codes",
           !j1 && !j2 && !j3 && m1.StartsWith("Not saved") && m1.Contains(np.SaveFile) && j4
           && File.ReadAllText(np.SaveFile) == "First, read CLAUDE.md\nnext\n" && good.Length > 0, m1);
        var ssh = new Dictionary<string, string> { ["SSH_CONNECTION"] = "10.0.0.2 5000 10.0.0.1 22", ["WAYLAND_DISPLAY"] = "wayland-0" };
        var npSsh = new NextPrompt(root, state, fake, "/usr/bin/true", k => ssh.TryGetValue(k, out var v) ? v : null);
        var c1 = npSsh.Copy("First, read CLAUDE.md\nvia ssh\n");
        var c2 = npSsh.Copy(junk);
        Ok("T62 Next Prompt: Copy over SSH says plainly 'No clipboard over SSH, saved instead to <full path>'; junk is not saved",
           c1 == "No clipboard over SSH, saved instead to " + np.SaveFile && File.ReadAllText(np.SaveFile) == "First, read CLAUDE.md\nvia ssh\n"
           && c2.StartsWith("No clipboard over SSH. Not saved"), c1 + " | " + c2);
        var kv = new KeyOnlyTextView { Text = "abc" };
        var me = new Terminal.Gui.MouseEvent { Flags = Terminal.Gui.MouseFlags.Button1Clicked, X = 1, Y = 0 };
        Ok("T63 Next Prompt: the box swallows mouse events (click, drag) and keeps its text",
           kv.MouseEvent(me) && kv.MouseEvent(new Terminal.Gui.MouseEvent { Flags = Terminal.Gui.MouseFlags.Button1Pressed | Terminal.Gui.MouseFlags.ReportMousePosition })
           && kv.Text.ToString() == "abc");

        // T93-T94 (1.4.2, owner 2026-12-10): Copy over SSH also goes through tmux and opens the file in VS Code
        string? sentTmux = null, opened = null;
        var npBoth = new NextPrompt(root, state, fake, "/usr/bin/true", k => ssh.TryGetValue(k, out var v) ? v : null,
                                    x => { sentTmux = x; return "sent to your terminal clipboard through tmux"; }, f => { opened = f; return "opened in your VS Code editor"; });
        var c3 = npBoth.Copy("First, read CLAUDE.md\nboth\n");
        Ok("T93 Next Prompt: Copy over SSH saves, hands the text to tmux and opens the saved file in VS Code, and says all three",
           c3.StartsWith("Copied (") && c3.Contains("through tmux") && c3.Contains("opened in your VS Code editor") && c3.Contains("Saved to " + np.SaveFile)
           && c3.Contains("Ctrl+A then Ctrl+C") && sentTmux == "First, read CLAUDE.md\nboth\n" && opened == np.SaveFile
           && File.ReadAllText(np.SaveFile) == "First, read CLAUDE.md\nboth\n", c3);
        var npNone = new NextPrompt(root, state, fake, "/usr/bin/true", k => ssh.TryGetValue(k, out var v) ? v : null, x => null, f => null);
        var c4 = npNone.Copy("First, read CLAUDE.md\nneither\n");
        var c5 = npBoth.Copy(junk);
        Ok("T94 Next Prompt: when tmux and VS Code both fail it says 'No clipboard over SSH, saved instead to <path>'; junk is never sent or saved",
           c4 == "No clipboard over SSH, saved instead to " + np.SaveFile && c5.StartsWith("No clipboard over SSH. Not saved")
           && sentTmux == "First, read CLAUDE.md\nboth\n", c4 + " | " + c5);

        // T32 the real generator on a throwaway tree (read only, fixed clock)
        var script = Environment.GetEnvironmentVariable("AETHERMUD_NEXT_PROMPT") is { Length: > 0 } e ? e
                     : Path.Combine(realRoot, "tools", "studio", "next_prompt.py");
        var t = Path.Combine(root, "tree");
        void W(string rel, string body) { var f = Path.Combine(t, rel); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, body); }
        W("mud.sh", "#!/bin/false\n");
        W("tools/studio/installers.txt", "# list\n# installed (2026-12-07): beta-20261207\nalpha-20261208\n");
        W("tools/testsuite/runlist.json", "{\"version\": 2, \"batch\": [\"gamma-20261208\"], \"requests\": [{\"id\": \"gamma-20261208\", \"suite\": \"gamma\", \"status\": \"current\", \"candidate\": \"worktrees/gamma-20261208\"}]}");
        W("worktrees/alpha-20261208/docs/files.txt", "domains/x.c\n");
        W("worktrees/alpha-20261208/lib/domains/x.c", "new\n");
        W("nightmare3_fluffos_v2/lib/domains/x.c", "old\n");
        W("worktrees/beta-20261207/docs/files.txt", "domains/y.c\n");
        W("worktrees/beta-20261207/lib/domains/y.c", "same\n");
        W("nightmare3_fluffos_v2/lib/domains/y.c", "same\n");
        W("docs/STATUS.md", "# Status\n- 2026-12-08 alpha-20261208 built: one file. Not installed.\n- 2026-11-01 omega-20261101 old line\n");
        W("docs/owner-decisions.md", "| 2026-12-08 | Alpha rules (alpha-20261208) | Built. Deferred: the blue door, more rooms | owner-stated |\n## Needs owner (2026-12-08: test)\n");
        W("test-reports/q/combined.txt", "# Combined\n\nOverall (current requests, newest run of each): 1 of 1 passed.\n  PASSED                       Beta things\n\nQueue attempts\n");
        W("test-reports/latest.json", "{\"queue_id\": \"q-1\", \"saved_utc\": \"2026-12-08T10:00:00+00:00\", \"overall\": \"1 of 1 passed\", \"path\": \"" + Path.Combine(t, "test-reports/q/combined.txt") + "\"}");
        W("state/install.log", "2026-12-08 09:00:00 install beta-20261207: exit 0 -> Installed; output x\n");
        var (code, outp) = File.Exists(script)
            ? await new RealProc().Run("python3", new[] { "-I", script, "--root", t, "--state", Path.Combine(t, "state"), "--now", "2026-12-08T12:00" }, t, 60)
            : (-1, "script not found: " + script);
        string[] want = {
            NextPrompt.Header, "Install beta-20261207: Installed (exit 0, 2026-12-08 09:00).", "Installed in the last 3 days (install.log, none rolled back): beta-20261207.",
            "PASSED: Beta things", "Waiting to install (tools/studio/installers.txt): alpha-20261208.",
            "alpha-20261208: not live, no Run List request.", "1. Finish alpha-20261208:", "Deferred by the owner (not work unless the owner asks): the blue door",
            "RULES\nNo commits, pushes, installs, suites, driver start or stop, driver rebuild, sudo, or deleting or moving anything.",
            "Open owner questions: 1", "Then STOP.",
        };
        var missing = want.Where(w => !outp.Contains(w)).ToList();
        Ok("T32 Next Prompt: the real generator drafts the prompt from a throwaway tree (installs, tests, waiting, next work, fixed rules)",
           code == 0 && missing.Count == 0 && !outp.Contains("omega-20261101") && !outp.Contains("beta-20261207: not live") && !outp.Contains("Investigate and propose"),
           $"exit {code}; missing {string.Join(" | ", missing)}; {outp[..Math.Min(400, outp.Length)]}");

        // T95-T96 (1.4.2): the newest background run leads the prompt and its started run removes the "background" step
        var t9 = Path.Combine(root, "tree9");
        foreach (var f in Directory.GetFiles(t, "*", SearchOption.AllDirectories))
        { var d = Path.Combine(t9, Path.GetRelativePath(t, f)); Directory.CreateDirectory(Path.GetDirectoryName(d)!); File.Copy(f, d, true); }
        void W9(string rel, string body) { var f = Path.Combine(t9, rel); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, body); }
        W9("test-reports/background/20261208-110000/summary.txt", "AetherMUD background run 20261208-110000\nStarted:  2026-12-08 11:00\nFinished: not yet (still running)\nResult:   running\n");
        W9("docs/next-steps.md", "# Next steps\n\nOwner, in order:\n1. ./studio.sh background (y).\n2. Play the game.\n\nClaude, next:\n1. Fix zeta-20261208.\n");
        File.SetLastWriteTime(Path.Combine(t9, "docs/next-steps.md"), new DateTime(2026, 12, 8, 10, 0, 0));
        var (code9, out9) = File.Exists(script)
            ? await new RealProc().Run("python3", new[] { "-I", script, "--root", t9, "--state", Path.Combine(t9, "state"), "--now", "2026-12-08T12:00" }, t9, 60)
            : (-1, "script not found: " + script);
        var bgPath = Path.Combine(t9, "test-reports/background/20261208-110000/summary.txt");
        var w9 = out9.IndexOf("WORK, in order");
        Ok("T95 Next Prompt: the newest background run is a STATE line with its Result and summary path, and reading it is WORK item 1",
           code9 == 0 && out9.Contains("- Newest background run 20261208-110000: running. Summary (the facts; read it first): " + bgPath)
           && w9 > 0 && out9[w9..].Contains("\n1. Read " + bgPath + " (the run was still going"), out9);
        Ok("T96 Next Prompt: a background run started after next-steps.md was written drops its './studio.sh background' step from Still mine",
           code9 == 0 && !out9.Contains("1. ./studio.sh background") && out9.Contains("  1. Play the game."), out9);

        // T37 (1.3.0) installed means the install log says so; stale list entries; Studio tools; live with a failed test
        W("tools/studio/installers.txt", "# list\nzeta-20261208\n");
        W("worktrees/zeta-20261208/docs/files.txt", "domains/z.c\n");
        W("worktrees/zeta-20261208/lib/domains/z.c", "z\n");
        W("nightmare3_fluffos_v2/lib/domains/z.c", "z\n");
        W("worktrees/sdc-20261207/docs/files.txt", "domains/s.c\n");
        W("worktrees/sdc-20261207/lib/domains/s.c", "sdc\n");
        W("nightmare3_fluffos_v2/lib/domains/s.c", "replaced by a later batch\n");
        W("worktrees/tool-20261208/docs/files.txt", "tools/studio/t.py tools/studio/t.py\n");
        W("worktrees/tool-20261208/tools/studio/t.py", "print(1)\n");
        W("tools/studio/t.py", "print(1)\n");
        W("docs/STATUS.md", "- 2026-12-08 zeta-20261208 built\n- 2026-12-08 sdc-20261207 built\n- 2026-12-08 tool-20261208 built\n");
        W("state/install.log", "2026-12-08 09:00:00 install sdc-20261207: exit 0 -> Installed; output x\n" +
                               "2026-12-08 10:00:00 install zeta-20261208: exit 0 -> Installed; output x\n");
        W("requests.json", "[{\"id\": \"zeta-20261208\", \"suite\": \"zeta\", \"state\": \"failed\", \"current\": true, \"in_batch\": true, \"candidate\": \"worktrees/zeta-20261208\"}]");
        var (code2, out2) = File.Exists(script)
            ? await new RealProc().Run("python3", new[] { "-I", script, "--root", t, "--state", Path.Combine(t, "state"), "--now", "2026-12-08T12:00", "--requests", Path.Combine(t, "requests.json") }, t, 60)
            : (-1, "script not found: " + script);
        string[] want2 = {
            "WARNING: zeta-20261208 is live, but its latest test did not pass",
            "Trim tools/studio/installers.txt so no installed batch is listed.",
            "1. Read the saved report of zeta-20261208 (suite zeta, state failed, already live)",
        };
        // 1.3.6: an installed Studio tool is not news and is not listed
        string[] never2 = { "Waiting to install (tools/studio/installers.txt): zeta", "Already installed (install.log) but still listed", "sdc-20261207: not live", "Finish tool-20261208", "tool-20261208: not live",
                            "tool-20261208 (Studio tool" };
        var miss2 = want2.Where(w => !out2.Contains(w)).Concat(never2.Where(w => out2.Contains(w)).Select(w => "unwanted: " + w)).ToList();
        Ok("T37 Next Prompt: installed per install.log is done and never waiting nor listed as stale (1.3.8: the last WORK item trims installers.txt), an installed Studio tool is not listed, a live candidate with a failed test is a WARNING and item 1",
           code2 == 0 && miss2.Count == 0, $"exit {code2}; {string.Join(" | ", miss2)}; {out2[..Math.Min(500, out2.Length)]}");

        // T38 docs/next-steps.md: verbatim at the top of NEXT WORK, its age first in State, STALE when older than the
        // newest install.log entry (10:00), and the generated zeta item it already names dropped
        W("test-reports/latest.json", "{\"queue_id\": \"q-0\", \"saved_utc\": \"2026-12-01T00:00:00+00:00\", \"overall\": \"1 of 1 passed\", \"path\": \"" + Path.Combine(t, "test-reports/q/combined.txt") + "\"}");
        W("docs/next-steps.md", "Owner: run grenades in Tasks.\nClaude: fix zeta-20261208 next.\n");
        File.SetLastWriteTime(Path.Combine(t, "docs/next-steps.md"), new DateTime(2026, 12, 8, 9, 30, 0));
        var (code3, out3) = File.Exists(script)
            ? await new RealProc().Run("python3", new[] { "-I", script, "--root", t, "--state", Path.Combine(t, "state"), "--now", "2026-12-08T12:00", "--requests", Path.Combine(t, "requests.json") }, t, 60)
            : (-1, "script not found: " + script);
        var nw = out3.IndexOf("WORK, in order");
        var tail3 = nw >= 0 ? out3[nw..] : "";
        Ok("T38 Next Prompt: docs/next-steps.md without a \"Claude, next\" heading is the WORK list line by line, its age and STALE first in STATE, the duplicate generated item dropped",
           code3 == 0 && out3.Contains("- docs/next-steps.md written 2 h ago (2026-12-08 09:30); STALE: older than the newest install.log entry (2026-12-08 10:00).") &&
           tail3.StartsWith("WORK, in order, without waiting between steps\n1. Owner: run grenades in Tasks.\n2. Claude: fix zeta-20261208 next.\n") &&
           !tail3.Contains("Read the saved report of zeta-20261208"), out3[..Math.Min(700, out3.Length)]);

        // T48-T50 (1.3.4): STALE against a newer test result; only "Claude, next" goes to Claude; a superseded Studio tool
        W("docs/next-steps.md", "# Next steps\n\nOwner, in order:\n1. Run beta in Tasks.\n\nClaude, next:\n1. Fix zeta-20261208.\n");
        File.SetLastWriteTime(Path.Combine(t, "docs/next-steps.md"), new DateTime(2026, 12, 8, 11, 0, 0));
        var testAt = new DateTime(2026, 12, 8, 11, 30, 0, DateTimeKind.Local).ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'+00:00'");
        W("test-reports/latest.json", "{\"queue_id\": \"q-2\", \"saved_utc\": \"" + testAt + "\", \"overall\": \"0 of 1 passed\", \"path\": \"" + Path.Combine(t, "test-reports/q/combined.txt") + "\"}");
        W("worktrees/toolold-20261207/docs/files.txt", "tools/studio/t.py tools/studio/t.py\ntools/studio/u.sh tools/studio/u.sh\n");
        W("worktrees/toolold-20261207/tools/studio/t.py", "print(0)\n");
        W("worktrees/toolold-20261207/tools/studio/u.sh", "u\n");
        W("tools/studio/u.sh", "u\n");
        W("docs/STATUS.md", "- 2026-12-08 zeta-20261208 built\n- 2026-12-08 tool-20261208 built\n- 2026-12-07 toolold-20261207 built\n");
        var (code4, out4) = File.Exists(script)
            ? await new RealProc().Run("python3", new[] { "-I", script, "--root", t, "--state", Path.Combine(t, "state"), "--now", "2026-12-08T12:00", "--requests", Path.Combine(t, "requests.json") }, t, 60)
            : (-1, "script not found: " + script);
        var nw4 = out4.IndexOf("WORK, in order");
        var tail4 = nw4 >= 0 ? out4[nw4..] : "";
        Ok("T48 Next Prompt: docs/next-steps.md is STALE when a saved test result is newer than it (not only an install)",
           code4 == 0 && out4.Contains("- docs/next-steps.md written 60 min ago (2026-12-08 11:00); STALE: older than the newest test result (q-2, 2026-12-08 11:30).") &&
           !out4.Contains("STALE: older than the newest install.log entry"), out4[..Math.Min(500, out4.Length)]);
        Ok("T49 Next Prompt: \"Claude, next\" items become the numbered WORK (after reading the newer test result); the owner's steps appear only in STATE as \"Still mine\"",
           tail4.StartsWith("WORK, in order, without waiting between steps\n1. Read the saved reports of queue q-2 ") && tail4.Contains("\n2. Fix zeta-20261208.\n") &&
           !tail4.Contains("Run beta in Tasks") && out4.Contains("- Still mine, from docs/next-steps.md (steps the logs show done are left out):\n  1. Run beta in Tasks.\n"),
           tail4[..Math.Min(400, tail4.Length)]);
        Ok("T50 Next Prompt: an older Studio tool whose remaining files a newer Studio worktree stages is superseded, never 'not installed'; superseded and installed tools are not listed (1.3.6)",
           !out4.Contains("toolold-20261207 (Studio tool") && !out4.Contains("tool-20261208 (Studio tool"), out4[..Math.Min(900, out4.Length)]);

        // T57-T59 (1.3.5): queued work is not Deferred; docs/CURRENT.md is read; times are local
        W("docs/owner-decisions.md", "| 2026-12-08 | Alpha rules (alpha-20261208) | Built. Deferred: the blue door | owner-stated |\n" +
                                     "| 2026-12-08 | Queued work (owner go) | Not started. Deferred: driver check, library check | owner-stated |\n## Needs owner (2026-12-08: test)\n");
        W("docs/CURRENT.md", "# Current\n\n| Area | State | Evidence |\n|---|---|---|\n| Live game | Running since 09:00 | mud.sh |\n| Run List | 3 requests | runner |\n");
        var (code5, out5) = File.Exists(script)
            ? await new RealProc().Run("python3", new[] { "-I", script, "--root", t, "--state", Path.Combine(t, "state"), "--now", "2026-12-08T12:00", "--requests", Path.Combine(t, "requests.json") }, t, 60)
            : (-1, "script not found: " + script);
        var defLine = out5.Split('\n').FirstOrDefault(l => l.StartsWith("- Deferred by the owner")) ?? "";
        Ok("T57 Next Prompt: a 'Queued' owner-decisions row is listed as queued work, never as Deferred",
           code5 == 0 && out5.Contains("Queued by the owner (docs/next-steps.md says which is next): driver check; library check.") &&
           defLine.Contains("the blue door") && !defLine.Contains("driver check"), out5[..Math.Min(900, out5.Length)]);
        Ok("T58 Next Prompt: docs/CURRENT.md is named as the record to verify against, not copied into the prompt (1.3.6)",
           out5.Contains("Verify it against install.log, test-reports, docs/CURRENT.md, docs/next-steps.md and docs/finish-list.md; they win over this text.") && !out5.Contains("Running since 09:00"),
           out5[..Math.Min(900, out5.Length)]);
        Ok("T59 Next Prompt: times are local with the zone name; the test time from test-reports (UTC) is converted",
           out5.Contains("STATE (generated 2026-12-08 12:00 ") && out5.Contains("all times local") &&
           out5.Contains("- Last tests: queue q-2 (2026-12-08 11:30 ") && !out5.Contains("+00:00"), out5[..Math.Min(600, out5.Length)]);

        // T64-T66 (1.3.6, owner 2026-12-09: no outside assistant; the prompt is sent to Claude Code as it is)
        var lines5 = out5.TrimEnd('\n').Split('\n');
        Ok("T64 Next Prompt: the owner's format: CLAUDE.md line, STANDING ORDERS, STATE, numbered WORK ending with the CURRENT/next-steps update, RULES, a 10-line reply and STOP; no placeholder or 'STOP after item 1'",
           code5 == 0 && out5.StartsWith(NextPrompt.Header + " and confirm you are following its rules before doing anything else.\n\nSTANDING ORDERS (owner, still in force):") &&
           out5.Contains("\nWORK, in order, without waiting between steps\n1. ") && out5.Contains(". Update docs/CURRENT.md and docs/next-steps.md last: exactly what I run next, in order (Tasks runs inside tmux attach -t mud). Trim tools/studio/installers.txt so no installed batch is listed.\n\nRULES\n") &&
           out5.Contains("\n\nReply when done in 10 lines or fewer: ") && out5.Contains(" Then STOP.\n\n(Sources: ") &&
           out5.IndexOf("STATE (") < out5.IndexOf("WORK, in order") && out5.IndexOf("WORK, in order") < out5.IndexOf("\nRULES\n") &&
           !out5.Contains("STOP after item 1") && !out5.Contains("edit before sending") && !out5.Contains("nothing found automatically") && lines5[^1].StartsWith("(Sources:"),
           out5);
        W("tools/studio/installers.txt", "# list\ncombo-20261209\nheld-20261209\n");
        W("worktrees/held-20261209/docs/files.txt", "domains/h.c\n");
        W("worktrees/held-20261209/lib/domains/h.c", "h2\n");
        W("nightmare3_fluffos_v2/lib/domains/h.c", "h1\n");
        W("state/install.log", "2026-12-08 09:00:00 install old-20261208: exit 0 -> Installed; output x\n" +
                               "2026-12-08 09:30:00 rollback old-20261208: exit 0 -> Rolled back; output x\n" +
                               "2026-12-08 10:00:00 install combo-20261209: exit 0 -> Installed; output x\n");
        W("requests.json", "[{\"id\": \"held-20261209\", \"suite\": \"journey\", \"state\": \"ready\", \"current\": true, \"in_batch\": true, \"candidate\": \"worktrees/journey-20261209\"}]");
        W("docs/next-steps.md", "Owner, in order:\n1. Install combo in Tasks.\n\nClaude, next:\n1. Stage the handbook.\n2. Stage the www pages,\n   one batch.\n");
        File.SetLastWriteTime(Path.Combine(t, "docs/next-steps.md"), new DateTime(2026, 12, 8, 11, 45, 0));
        var (code6, out6) = File.Exists(script)
            ? await new RealProc().Run("python3", new[] { "-I", script, "--root", t, "--state", Path.Combine(t, "state"), "--now", "2026-12-08T12:00", "--requests", Path.Combine(t, "requests.json") }, t, 60)
            : (-1, "script not found: " + script);
        Ok("T65 Next Prompt: a combined batch install.log shows installed (no worktree of its own) is installed and never waiting; a rolled-back batch is not installed; a pending installer whose test has not passed shows as held",
           code6 == 0 && out6.Contains("- Installed in the last 3 days (install.log, none rolled back): combo-20261209.") &&
           !out6.Contains("Already installed (install.log) but still listed") && !out6.Contains("Waiting to install (tools/studio/installers.txt): combo") &&
           out6.Contains("- Waiting to install (tools/studio/installers.txt): held-20261209 (held: test held-20261209 ready).") &&
           !out6.Contains("old-20261208,") && !out6.Contains("old-20261208."), out6[..Math.Min(1200, out6.Length)]);
        var nw6 = out6.IndexOf("WORK, in order");
        var tail6 = nw6 >= 0 ? out6[nw6..] : "";
        Ok("T66 Next Prompt: \"Claude, next\" items are renumbered as WORK with wrapped lines joined; the owner's own steps are only under Still mine",
           tail6.StartsWith("WORK, in order, without waiting between steps\n1. Stage the handbook.\n2. Stage the www pages, one batch.\n3. Update docs/CURRENT.md") &&
           out6.Contains("- Still mine, from docs/next-steps.md (steps the logs show done are left out):\n  1. Install combo in Tasks.\n") && !tail6.Contains("Install combo"),
           tail6[..Math.Min(500, tail6.Length)]);

        // T67-T70 (1.3.8, owner 2026-12-10: the prompt must be sendable with no edits)
        W("apps/tasks/src/AetherMUDStudio.Tasks/Program.cs", "    const string Version = \"1.3.8\";\n");
        W("requests.json", "[{\"id\": \"held-20261209\", \"suite\": \"journey\", \"state\": \"ready\", \"current\": true, \"in_batch\": true, \"candidate\": \"worktrees/held-20261209\"}," +
                           "{\"id\": \"ran-20261209\", \"suite\": \"journey\", \"state\": \"passed\", \"current\": true, \"in_batch\": false, \"candidate\": \"worktrees/journey-20261209\"}]");
        W("docs/next-steps.md", "Owner, in order:\n1. Tasks, Tests: run ran-20261209 (25 min).\n2. Tasks: install combo-20261209, then old-20261208.\n" +
                                "3. Tasks: install combo-20261209.\n4. Tasks closed: ./studio.sh install (Tasks 1.3.7).\n5. Tasks closed: ./studio.sh install (Tasks 1.3.9).\n" +
                                "6. Tasks, Tests: run held-20261209.\n7. Play the game.\n\nClaude, next:\n1. Stage the handbook.\n");
        W("docs/CURRENT.md", "| Area | State | Evidence |\n|---|---|---|\n| Windows drop (2026-12-10) | Open: the PC left the LAN | owner |\n| Old drop | Closed 2026-12-01 | none |\n");
        Directory.CreateDirectory(Path.Combine(t, "home", "thurtea"));
        Directory.CreateDirectory(Path.Combine(t, "linger"));
        string[] Args7(params string[] more) => new[] { "-I", script, "--root", t, "--state", Path.Combine(t, "state"), "--now", "2026-12-08T12:00",
            "--requests", Path.Combine(t, "requests.json"), "--home", Path.Combine(t, "home", "thurtea"), "--linger-dir", Path.Combine(t, "linger") }.Concat(more).ToArray();
        var (code7, out7) = File.Exists(script) ? await new RealProc().Run("python3", Args7(), t, 60) : (-1, "script not found: " + script);
        var mine7 = out7.Contains(NEWMINE_C) ? out7[out7.IndexOf(NEWMINE_C)..].Split("\n- ")[0] : "";
        Ok("T67 Next Prompt: Still mine drops steps the logs show done (a passed test run, installs install.log shows, an older or equal Tasks install) and renumbers the rest",
           code7 == 0 && mine7.Contains("\n  1. Tasks: install combo-20261209, then old-20261208.\n  2. Tasks closed: ./studio.sh install (Tasks 1.3.9).\n  3. Tasks, Tests: run held-20261209.\n  4. Play the game.") &&
           !mine7.Contains("run ran-20261209") && !mine7.Contains("Tasks 1.3.7") && !mine7.Contains("  5."), mine7);
        Ok("T68 Next Prompt: an installed batch is never waiting nor named as stale; the last WORK item trims installers.txt",
           !out7.Contains("Waiting to install (tools/studio/installers.txt): combo") && !out7.Contains("Already installed (install.log) but still listed") &&
           out7.Contains("Trim tools/studio/installers.txt so no installed batch is listed.\n\nRULES"), out7[..Math.Min(900, out7.Length)]);
        var l7 = out7.Split('\n');
        Ok("T69 Next Prompt: the first lines are the CLAUDE.md line, the standing orders and the rule that the STATE is generated and the logs win",
           l7.Length > 4 && l7[0].StartsWith(NextPrompt.Header) && l7[2].StartsWith("STANDING ORDERS (owner, still in force): decide design, staging, file, test and ordering choices yourself;") &&
           l7[2].Contains("Never build content from guesses.") && l7[3].StartsWith("The STATE below is generated by Tasks Next Prompt from the logs.") && l7[5].StartsWith("STATE (generated "),
           string.Join("\n", l7.Take(6)));
        // T70: notes only while open. No mud.pid, no linger, no unit: the reboot note and the Open CURRENT.md row only.
        var a70 = out7.Contains("- Nothing starts the game after a reboot (linger is off and aethermud.service is not enabled;") &&
                  out7.Contains("- Windows drop (2026-12-10): Open: the PC left the LAN") && !out7.Contains("Old drop") && !out7.Contains("runs in login session");
        File.WriteAllText(Path.Combine(t, "linger", "thurtea"), "");
        W("home/thurtea/.config/systemd/user/default.target.wants/aethermud.service", "[Service]\n");
        W("docs/CURRENT.md", "| Area | State | Evidence |\n|---|---|---|\n| Windows drop (2026-12-10) | Closed 2026-12-11: adapter power saving off | owner |\n");
        var cg70 = File.ReadAllText("/proc/self/cgroup");
        W("nightmare3_fluffos_v2/bin/mud.pid", Environment.ProcessId + "\n");
        var inSession = System.Text.RegularExpressions.Regex.IsMatch(cg70, @"/session-\w+\.scope\s*$", System.Text.RegularExpressions.RegexOptions.Multiline);
        var (code8, out8) = File.Exists(script) ? await new RealProc().Run("python3", Args7(), t, 60) : (-1, "script not found: " + script);
        File.Delete(Path.Combine(t, "nightmare3_fluffos_v2/bin/mud.pid"));
        var b70 = code8 == 0 && !out8.Contains("Nothing starts the game after a reboot") && !out8.Contains("Windows drop") &&
                  out8.Contains("runs in login session") == inSession;
        Ok("T70 Next Prompt: notes appear only while open (no start after a reboot, a CURRENT.md row whose state starts Open, the driver in a login session)",
           code7 == 0 && a70 && b70, $"a {a70} b {b70} inSession {inSession}; {out8[..Math.Min(700, out8.Length)]}");
    }
    const string NEWMINE_C = "- Still mine, from docs/next-steps.md (steps the logs show done are left out):";

    /// <summary>T39-T42: the Colors page's presets and theme file (1.3.2). No terminal needed: presets are plain data.</summary>
    static void ColorTests(string dir)
    {
        Directory.CreateDirectory(dir);
        var want = new[] { "Default blue", "Dark gray", "Black with green", "Black with amber", "High contrast", "Light" };
        var names = TasksTheme.Presets.Select(p => p.Name).ToArray();
        Ok("T39 Colors: the six presets in order, Default blue first and the only default, names found case-insensitively",
           names.SequenceEqual(want) && TasksTheme.Default.Name == "Default blue" && TasksTheme.Presets.Count(p => p.IsDefault) == 1 &&
           TasksTheme.Find(" black WITH amber ")?.Name == "Black with amber" && TasksTheme.Find("purple") == null, string.Join(", ", names));

        var path = Path.Combine(dir, "state", "theme");
        var store = new ThemeStore(path);
        var round = TasksTheme.Presets.All(p => store.Save(p) == null && new ThemeStore(path).Load().Name == p.Name);
        Ok("T40 Colors: every preset saves to the theme file and loads back after a restart (a new store)", round,
           File.Exists(path) ? File.ReadAllText(path) : "no file");

        var missing = new ThemeStore(Path.Combine(dir, "none", "theme")).Load().Name;
        File.WriteAllText(Path.Combine(dir, "junk"), "purple polka dots\n");
        var junk = new ThemeStore(Path.Combine(dir, "junk")).Load().Name;
        File.WriteAllBytes(Path.Combine(dir, "binary"), new byte[] { 0, 255, 1, 254, 10 });
        var binary = new ThemeStore(Path.Combine(dir, "binary")).Load().Name;
        File.WriteAllText(Path.Combine(dir, "huge"), "Light\n" + new string('x', 10000));
        var huge = new ThemeStore(Path.Combine(dir, "huge")).Load().Name;
        Directory.CreateDirectory(Path.Combine(dir, "isadir"));
        var isDir = new ThemeStore(Path.Combine(dir, "isadir")).Load().Name;
        File.WriteAllText(Path.Combine(dir, "afile"), "x");
        var saveErr = new ThemeStore(Path.Combine(dir, "afile", "theme")).Save(TasksTheme.Presets[5]);
        Ok("T41 Colors: a missing, unknown, binary, oversized or directory theme file loads as Default blue; a save that cannot write reports it without throwing",
           new[] { missing, junk, binary, huge, isDir }.All(n => n == "Default blue") && saveErr != null,
           $"{missing}|{junk}|{binary}|{huge}|{isDir}|{saveErr}");

        var rows = new[] { ("Passed         x", StatusKind.Passed), ("Failed         x", StatusKind.Failed), ("Running        x", StatusKind.Running),
                           ("INSTALLED now     y  (test not passed)", StatusKind.Warning), ("check REFUSED     y", StatusKind.Failed),
                           ("READY to install  y", StatusKind.Passed), ("RUNNING           y", StatusKind.Running) };
        var bad = TasksTheme.Presets.Where(p => !p.StatusDistinct).Select(p => p.Name).ToList();
        var wrong = rows.Where(r => TasksTheme.StatusOf(r.Item1) != r.Item2).Select(r => r.Item1).ToList();
        Ok("T42 Colors: in every preset Passed, Failed, Running and warning colors differ from each other and from the background; list rows map to the right status",
           bad.Count == 0 && wrong.Count == 0 && TasksTheme.StatusOf("Not run        x") == null,
           $"not distinct: {string.Join(", ", bad)}; wrong rows: {string.Join(" | ", wrong)}");

        // T43-T47 (1.3.3): the presets look different and every pair is readable
        var P = TasksTheme.Presets;
        var looks = P.Select(p => (p.WindowBg, p.PaneBg, p.Text, p.Frame)).ToList();
        var bgPairs = P.GroupBy(p => (p.WindowBg, p.PaneBg)).Where(g => g.Count() > 1).Select(g => string.Join("/", g.Select(p => p.Name))).ToList();
        Ok("T43 Colors: no two presets share the same window background, pane background, text and frame colors " +
           "(window+pane background alone is shared only by the three black presets: " + string.Join("; ", bgPairs) + ")",
           looks.Distinct().Count() == P.Count && bgPairs.All(g => g.Split('/').All(n => n is "Black with green" or "Black with amber" or "High contrast")),
           string.Join(" | ", looks));

        var light = TasksTheme.Find("Light")!;
        var lightBgs = light.Pairs().Where(r => r.Role != "selected row").Select(r => r.Bg).ToList();
        var dark = TasksTheme.Find("Dark gray")!;
        var darkColors = dark.Pairs().SelectMany(r => new[] { r.Fg, r.Bg }).ToList();
        Ok("T44 Colors: Light has no Blue and no Gray background outside the selected row; Dark gray has no Blue anywhere; " +
           "Dark gray, green, amber and high contrast keep the owner's window, pane, text and frame colors",
           !lightBgs.Contains(Color.Blue) && !lightBgs.Contains(Color.Gray) && light.WindowBg == Color.White && light.PaneBg == Color.White &&
           !darkColors.Contains(Color.Blue) && dark.WindowBg == Color.DarkGray && dark.PaneBg == Color.Black && dark.PaneText == Color.Gray && dark.Frame == Color.Gray &&
           TasksTheme.Find("Black with green") is { Text: Color.BrightGreen, Frame: Color.Green, SelectedFg: Color.Black, SelectedBg: Color.Green } &&
           TasksTheme.Find("Black with amber") is { Text: Color.BrightYellow, Frame: Color.Brown, SelectedFg: Color.Black, SelectedBg: Color.Brown } &&
           TasksTheme.Find("High contrast") is { Text: Color.White, Frame: Color.BrightCyan, SelectedFg: Color.Black, SelectedBg: Color.BrightYellow } &&
           light is { Text: Color.Black, Frame: Color.DarkGray, SelectedFg: Color.White, SelectedBg: Color.Blue },
           string.Join(",", lightBgs));

        var same = P.SelectMany(p => p.Pairs().Concat(p.PreviewParts().Select(x => (Role: "preview " + x.Text.Trim(), x.Fg, x.Bg)))
                                     .Where(r => r.Fg == r.Bg).Select(r => $"{p.Name}: {r.Role}")).ToList();
        Ok("T45 Colors: in every preset no foreground equals its own background (every role and every preview part)",
           same.Count == 0, string.Join(" | ", same));

        var dkSet = new[] { Color.BrightGreen, Color.BrightRed, Color.BrightCyan, Color.BrightYellow };
        var lgSet = new[] { Color.Green, Color.Red, Color.Blue, Color.Brown };
        var st = P.Where(p => !p.StatusDistinct || !new[] { p.Passed, p.Failed, p.Running, p.Warning }.SequenceEqual(p.Name == "Light" ? lgSet : dkSet))
                  .Select(p => p.Name).ToList();
        Ok("T46 Colors: Passed, Failed, Running and warning are BrightGreen, BrightRed, BrightCyan, BrightYellow (Light: Green, Red, Blue, Brown), " +
           "differ from each other and from the pane background", st.Count == 0, string.Join(", ", st));

        var sel = P.Where(p => p.SelectedBg == p.PaneBg || (p.SelectedFg, p.SelectedBg) == (p.PaneText, p.PaneBg) || p.ButtonBg == p.WindowBg)
                   .Select(p => p.Name).ToList();
        Ok("T47 Colors: the selected row differs from the unselected rows and the focused button from the window in every preset",
           sel.Count == 0, string.Join(", ", sel));
    }

    /// <summary>T51-T56 (1.3.5): the one-list main page's model. Pure data: no terminal, no process.</summary>
    static void WorkListTests(string dir)
    {
        Directory.CreateDirectory(dir);
        static TestRequest Req(string id, string cand) => new(id, "s-" + id, "Title " + id, "", true, "passed", "", false,
            new List<string>(), new List<string>(), "", cand, "", null, null, null, "", null, "", "", "", new System.Text.Json.Nodes.JsonObject());
        static ReadyItem Item(string id, string cand, ReadyStatus st) => new() { Req = Req(id, cand), Status = st };
        Installer Ins(string n) => new() { Name = n, Script = Path.Combine(dir, "apply-" + n + ".sh") };
        var batch = new List<ReadyItem> {
            Item("alpha-20261210", "worktrees/alpha-20261210", ReadyStatus.Passed),
            Item("b-request", "worktrees/beta-20261210 (two files)", ReadyStatus.NotRun),
            Item("gamma-20261210", "worktrees/gamma-20261210", ReadyStatus.Passed),
        };
        var ins = new List<Installer> { Ins("alpha-20261210"), Ins("beta-20261210"), Ins("live-20261201"), Ins("delta-20261210") };
        var log = Path.Combine(dir, "install.log");
        File.WriteAllText(log,
            "2026-12-01 10:00:00 install live-20261201: exit 0 -> Installed; output x\n" +
            "2026-12-02 10:00:00 install delta-20261210: exit 0 -> Installed; output x\n" +
            "2026-12-03 10:00:00 rollback delta-20261210: exit 0; output x\n" +
            "2026-12-04 10:00:00 install alpha-20261210: exit 1 -> Failed; output x\n");
        var liveLog = WorkList.LiveFromLog(log);
        var w = new WorkList();
        w.Build(batch, ins, liveLog);
        var keys = string.Join(",", w.Rows.Select(r => r.Key));
        Ok("T51 one list: installer rows in list order with their test (by id or candidate folder), then tests without an installer",
           keys == "alpha-20261210,beta-20261210,live-20261201,delta-20261210,gamma-20261210" &&
           w.Rows[0].Test?.Id == "alpha-20261210" && w.Rows[1].Test?.Id == "b-request" && w.Rows[2].Test == null && w.Rows[4].Inst == null, keys);

        Ok("T52 live per the install log: the last successful event is an install; a later rollback or a failed install is not live",
           liveLog.SetEquals(new[] { "live-20261201" }) && WorkList.IsLive(w.Rows[2]) && !WorkList.IsLive(w.Rows[3]) && !WorkList.IsLive(w.Rows[0]),
           string.Join(",", liveLog));

        var m1 = w.ToggleMark(w.Rows[2]); var m2 = w.ToggleMark(w.Rows[4]); var m3 = w.ToggleMark(w.Rows[0]);
        ins[1].State = InstState.AlreadyInstalled; var m4 = w.ToggleMark(w.Rows[1]);
        Ok("T53 a live row and a row without an installer cannot be marked; a check that says already installed makes a row live",
           m1.Contains("already live") && m2.Contains("no installer") && m3.StartsWith("Marked") && m4.Contains("already live") &&
           w.Marked.SetEquals(new[] { "alpha-20261210" }) && w.RowText(w.Rows[2]).StartsWith("   ") && w.RowText(w.Rows[0]).StartsWith("[x]"),
           $"{m1} | {m2} | {m3} | {m4}");

        var (t1, _) = w.InstallTargets(w.Rows[3]);
        w.ToggleMark(w.Rows[3]);
        var (t2, _) = w.InstallTargets(null);
        w.Marked.Clear();
        var (t3, _) = w.InstallTargets(w.Rows[3]);
        var (t4, why4) = w.InstallTargets(null);
        var (t5, why5) = w.InstallTargets(w.Rows[2]);
        var (t6, why6) = w.InstallTargets(w.Rows[4]);
        Ok("T54 Install acts on the marked rows (in list order) or, with none marked, only the selected row; never every passed row",
           t1.SequenceEqual(new[] { "alpha-20261210" }) && t2.SequenceEqual(new[] { "alpha-20261210", "delta-20261210" }) &&
           t3.SequenceEqual(new[] { "delta-20261210" }) && t4.Count == 0 && why4.StartsWith("Select a row") &&
           t5.Count == 0 && why5.Contains("already live") && t6.Count == 0 && why6.Contains("no installer"),
           $"{string.Join(",", t1)} | {string.Join(",", t2)} | {string.Join(",", t3)} | {why4} | {why5} | {why6}");

        w.ToggleMark(w.Rows[0]);
        ins[0].State = InstState.Installed;
        w.Build(batch, ins, liveLog);
        Ok("T55 a marked row that became live loses its mark when the list is rebuilt", w.Marked.Count == 0 && WorkList.IsLive(w.Rows[0]),
           string.Join(",", w.Marked));

        Ok("T56 only a typed y (or Y) confirms an install; yes, empty, n and other text cancel",
           WorkList.TypedYes("y") && WorkList.TypedYes(" Y ") && !WorkList.TypedYes("yes") && !WorkList.TypedYes("") &&
           !WorkList.TypedYes(null) && !WorkList.TypedYes("n") && !WorkList.TypedYes("install"));

        // T71-T75 (1.3.9, owner 2026-12-10): Test and Install. Pure decisions; no terminal, no process.
        static ReadyItem St(ReadyStatus s, bool queued = false) => new() { Req = Req("chain-20261210", "worktrees/chain-20261210"), Status = s, Queued = queued };
        Installer In2(string n) => new() { Name = n, Script = Path.Combine(dir, "apply-" + n + ".sh") };
        var none = TestThenInstall.CanStart(null);
        var noIns = TestThenInstall.CanStart(new WorkRow { Key = "t-only", Test = St(ReadyStatus.NotRun) });
        var liveRow = new WorkRow { Key = "live-20261201", Inst = In2("live-20261201"), Test = St(ReadyStatus.Passed), LiveByLog = true };
        var noTest = TestThenInstall.CanStart(new WorkRow { Key = "beta-20261210", Inst = In2("beta-20261210") });
        var good = TestThenInstall.CanStart(new WorkRow { Key = "chain-20261210", Inst = In2("chain-20261210"), Test = St(ReadyStatus.NotRun) });
        Ok("T71 Test and Install starts only on a row with an installer that is not live and a test in the batch",
           !none.Ok && !noIns.Ok && noIns.Why.Contains("no installer") && !TestThenInstall.CanStart(liveRow).Ok &&
           TestThenInstall.CanStart(liveRow).Why.Contains("already live") && !noTest.Ok && noTest.Why.Contains("no test") && good.Ok,
           $"{none.Why} | {noIns.Why} | {noTest.Why}");
        Ok("T72 it installs only after a pass; a running or queued test waits",
           TestThenInstall.Next(St(ReadyStatus.Passed), false).Step == ChainStep.Install &&
           TestThenInstall.Next(St(ReadyStatus.Running), true).Step == ChainStep.Wait &&
           TestThenInstall.Next(St(ReadyStatus.NotRun, queued: true), false).Step == ChainStep.Wait &&
           TestThenInstall.Next(St(ReadyStatus.NotRun), true).Step == ChainStep.Wait);
        var stops = new[] { ReadyStatus.Failed, ReadyStatus.CouldNotRun, ReadyStatus.Stopped, ReadyStatus.Unknown }
            .Select(s => TestThenInstall.Next(St(s), false)).ToList();
        Ok("T73 a failed, could-not-run, stopped or unknown test, a test that never ran, or a test gone from the batch stops it: nothing installs",
           stops.All(x => x.Step == ChainStep.Stop && x.Why.Contains("not passed")) &&
           TestThenInstall.Next(St(ReadyStatus.NotRun), false).Step == ChainStep.Stop &&
           TestThenInstall.Next(null, false).Step == ChainStep.Stop, string.Join(" | ", stops.Select(x => x.Why)));
        var yes = In2("hooks-20261209"); yes.RestartText = InstallCatalog.Restart("The install stops and starts the game once.");
        var no = In2("helprp-20261210"); no.RestartText = InstallCatalog.Restart("No stop or start is needed.");
        var unk = In2("x-20261210"); unk.RestartText = InstallCatalog.Restart("check OK");
        Ok("T74 the typed 'everyone logged out?' question is asked for a batch that stops and starts the game or does not say, never for one that says no",
           TestThenInstall.AsksLoggedOut(yes) && !TestThenInstall.AsksLoggedOut(no) && TestThenInstall.AsksLoggedOut(unk) &&
           TestThenInstall.AsksLoggedOut(In2("unchecked-20261210")), $"{yes.RestartText} | {no.RestartText} | {unk.RestartText}");
        var qd = new QueueData();
        qd.History.Add(new QueueItem { RequestId = "chain-20261210", RunId = "suite-old", EnqueuedAt = new DateTime(2026, 12, 9), ReportPath = "/r/old" });
        qd.Items.Add(new QueueItem { RequestId = "chain-20261210", RunId = "suite-new", EnqueuedAt = new DateTime(2026, 12, 10) });
        var p1 = TestThenInstall.ReportPath("/am", null, qd, "chain-20261210");
        qd.Items[0].ReportPath = "/am/test-reports/queues/q-1/rev-01/combined.txt";
        var p2 = TestThenInstall.ReportPath("/am", null, qd, "chain-20261210");
        var p3 = TestThenInstall.ReportPath("/am", null, new QueueData(), "other");
        Ok("T75 a stop names the report: the newest queue report of that request, else its run folder under test-reports/runs",
           p1 == Path.Combine("/am", "test-reports", "runs", "suite-new") && p2 == "/am/test-reports/queues/q-1/rev-01/combined.txt" &&
           p3.StartsWith("no run recorded"), $"{p1} | {p2} | {p3}");
    }

    // ------------------------------------------------------------------ 1.4.0 Run in background (T76-T88)
    sealed class FakeBgTests : IBgTests
    {
        public List<TestRequest> List = new();
        public Func<BgJob, List<TestRequest>> After = _ => new();
        public List<string> Ran = new();
        public bool Active { get; set; }
        public Task<string?> Refresh() => Task.FromResult<string?>(null);
        public IReadOnlyList<TestRequest> All => List;
        public Task<bool> AnyRunActive() => Task.FromResult(Active);
        public Task<string?> RunAndWait(BgJob job, Func<bool> stop, Action<string> log)
        {
            Ran.Add(string.Join(",", job.TestIds)); List = After(job); return Task.FromResult<string?>(null);
        }
    }

    static List<TestRequest> Reqs(params (string Id, string State)[] r) =>
        TestRequest.ParseAll(new System.Text.Json.Nodes.JsonArray(r.Select(x => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject
        {
            ["id"] = x.Id, ["suite"] = x.Id.Split('-')[0], ["state"] = x.State, ["current"] = true, ["in_batch"] = true, ["candidate"] = "worktrees/" + x.Id,
        }).ToArray()).ToJsonString(), out _);

    static async Task BackgroundTests(string root)
    {
        Directory.CreateDirectory(Path.Combine(root, "scripts"));
        Directory.CreateDirectory(Path.Combine(root, "tools", "studio"));
        var state = Path.Combine(root, "state");
        Directory.CreateDirectory(state);
        File.WriteAllText(Path.Combine(root, "scripts", "apply-alpha-1.sh"), "#!/bin/false\n# restart-count: 0\n");
        File.WriteAllText(Path.Combine(root, "scripts", "apply-beta-2.sh"), "#!/bin/false\n# no header\n");
        File.WriteAllText(Path.Combine(root, "scripts", "apply-gamma-3.sh"), "#!/bin/false\n# restart-count: 1\n");
        File.WriteAllText(Path.Combine(root, "scripts", "apply-delta-4.sh"), "#!/bin/false\n# REQUIRES alpha-1 installed first (its file).\n# restart-count: 0\n");
        File.WriteAllText(Path.Combine(root, "scripts", "apply-old-5.sh"), "#!/bin/false\n# restart-count: 0\n");
        File.WriteAllText(Path.Combine(root, "tools", "studio", "installers.txt"), "gamma-3\nalpha-1\nbeta-2\ndelta-4\nold-5\n");
        var log = Path.Combine(state, "install.log");
        File.WriteAllText(log, "2026-12-10 10:00:00 install old-5: exit 0 -> Installed; output x\n");
        var paths = new BgPaths(root, state);

        Ok("T76 restart-count comes from the installer's header; a missing header counts as a restart",
           BgPlanner.RestartCount(Path.Combine(root, "scripts", "apply-alpha-1.sh")) == 0 &&
           BgPlanner.RestartCount(Path.Combine(root, "scripts", "apply-gamma-3.sh")) == 1 &&
           BgPlanner.RestartCount(Path.Combine(root, "scripts", "apply-beta-2.sh")) == null);

        var proc0 = new FakeProc();
        var cat0 = new InstallCatalog(root, proc0, log); cat0.Load();
        var live = WorkList.LiveFromLog(log);
        var reqs = Reqs(("alpha-1", "ready"), ("gamma-3", "passed"), ("beta-2", "failed"), ("delta-4", "passed"));
        var (jobs, left, why) = BgPlanner.Build("overnight", null, reqs, cat0.Items, live, new[] { "alpha-1" }, _ => Array.Empty<string>());
        var order = string.Join(" ", jobs.Select(j => j.Kind == BgJob.Tests ? "T:" + string.Join(",", j.TestIds) : j.Name));
        Ok("T77 overnight: Run All first, then installs in list order with live ones skipped, a batch whose test failed and is not run left out, every restart batch last",
           why == null && order == "T:alpha-1 alpha-1 delta-4 gamma-3" && left.Count == 1 && left[0].StartsWith("beta-2") &&
           jobs.Single(j => j.Name == "gamma-3").Restarts && !jobs.Single(j => j.Name == "alpha-1").Restarts, order + " | " + string.Join(";", left));

        var ti1 = BgPlanner.Build("test-install", "delta-4", reqs, cat0.Items, live, Array.Empty<string>(), _ => Array.Empty<string>());
        var ti2 = BgPlanner.Build("test-install", "alpha-1", reqs, cat0.Items, live, Array.Empty<string>(), id => new[] { id });
        var ti3 = BgPlanner.Build("test-install", "old-5", reqs, cat0.Items, live, Array.Empty<string>(), id => new[] { id });
        var ts = BgPlanner.Build("tests", null, reqs, cat0.Items, live, Array.Empty<string>(), _ => Array.Empty<string>());
        Ok("T78 test-install: a passed test goes straight to the install; otherwise its test first; a live batch is refused; tests with nothing to run is refused",
           ti1.Why == null && ti1.Jobs.Count == 1 && ti1.Jobs[0].Kind == BgJob.Install &&
           ti2.Why == null && ti2.Jobs.Count == 2 && ti2.Jobs[0].Plan == "this" && ti2.Jobs[0].Name == "alpha-1" &&
           ti3.Why != null && ti3.Why.Contains("already live") && ts.Why != null, $"{ti1.Why} | {ti2.Why} | {ti3.Why} | {ts.Why}");

        var utc = new DateTime(2026, 12, 10, 22, 0, 0, DateTimeKind.Utc);
        string J(bool loggedOut, string st = "confirmed") { var o = BgLaunch.JobsFile("20261210-180000", "tok", "overnight", jobs, loggedOut, utc); o["state"] = st; return o.ToJsonString(); }
        var v1 = BgWorker.Validate(J(true), "tok", "20261210-180000", utc.AddSeconds(30));
        var v2 = BgWorker.Validate(J(true), "bad", "20261210-180000", utc.AddSeconds(30));
        var v3 = BgWorker.Validate(J(true), "tok", "20261210-180000", utc.AddMinutes(3));
        var v4 = BgWorker.Validate(J(true, "started"), "tok", "20261210-180000", utc.AddSeconds(30));
        var v5 = BgWorker.Validate(J(false), "tok", "20261210-180000", utc.AddSeconds(30));
        var v6 = BgWorker.Validate(J(true), "tok", "20261210-180001", utc.AddSeconds(30));
        Ok("T79 the runner starts only the list confirmed in the last two minutes, once, with its token, and a restart job only with 'everyone logged out' confirmed",
           v1.Jobs?.Count == jobs.Count && v2.Jobs == null && v3.Jobs == null && v4.Jobs == null && v5.Jobs == null && v6.Jobs == null,
           $"{v1.Why} | {v2.Why} | {v3.Why} | {v4.Why} | {v5.Why} | {v6.Why}");

        var lk = BgLock.TryTake(paths.Lock);
        var second = BgLock.TryTake(paths.Lock);
        var heldWhile = BgLock.Held(paths.Lock);
        var blockWhile = BgStatus.StartBlocker(paths, false, false);
        lk?.Dispose();
        Ok("T80 one runner at a time: the lock refuses a second runner and a second start while held, and frees on exit",
           lk != null && second == null && heldWhile && blockWhile != null && !BgLock.Held(paths.Lock) &&
           BgStatus.StartBlocker(paths, false, false) == null && BgStatus.StartBlocker(paths, true, false) != null && BgStatus.StartBlocker(paths, false, true) != null);

        // the worker with fakes: FakeProc answers --check "ready" and the install exit 0; nothing real runs
        async Task<(int Code, string Dir, FakeProc Proc, FakeBgTests T, string Sum)> Work(string stamp, IReadOnlyList<BgJob> js, Func<int, GameState> gameAt,
            Action<FakeBgTests>? setup = null, Func<string, IReadOnlyList<string>, (int, string)>? answer = null, Action<string>? onInstall = null)
        {
            var dir = Path.Combine(paths.Reports, stamp); Directory.CreateDirectory(dir);
            var pr = new FakeProc();
            pr.Answer = answer ?? ((exe, a) =>
            {
                if (a.Count == 1 && a[0] == "--check") return (0, "check OK: ready to install 1 file");
                onInstall?.Invoke(Path.GetFileName(exe));
                return (0, "installed");
            });
            var c = new InstallCatalog(root, pr, log); c.Load();
            var t = new FakeBgTests { List = reqs.ToList(), After = _ => Reqs(("alpha-1", "passed"), ("gamma-3", "passed"), ("beta-2", "failed"), ("delta-4", "passed")) };
            setup?.Invoke(t);
            var calls = 0;
            var w = new BgWorker(paths, dir, stamp, t, c, new RebootWindow(() => TimeSpan.FromHours(1)),
                                 () => Task.FromResult(gameAt(calls++)), _ => Task.CompletedTask, () => new DateTime(2026, 12, 10, 23, 0, 0));
            var code = await w.Run(js);
            return (code, dir, pr, t, File.ReadAllText(Path.Combine(dir, "summary.txt")));
        }
        var up = new GameState(true, 0, "[mud] RUNNING");
        var down = new GameState(false, 0, "[mud] NOT RUNNING");

        var r1 = await Work("20261210-230001", jobs, _ => up);
        var seq = string.Join(" | ", r1.Proc.Calls);
        Ok("T81 overnight with everything passing: tests, then each install after its own --check, the restart batch last; summary FINISHED with installed, skipped, failed and the next step",
           r1.Code == 0 && seq == "apply-alpha-1.sh --check | apply-alpha-1.sh  | apply-delta-4.sh --check | apply-delta-4.sh  | apply-gamma-3.sh --check | apply-gamma-3.sh " &&
           r1.Sum.Contains("FINISHED: every job passed") && r1.Sum.Contains("Installed: alpha-1, delta-4, gamma-3") && r1.Sum.Contains("Skipped:   nothing") &&
           r1.Sum.Contains("Failed:    nothing") && r1.Sum.Contains("Next step for you:") &&
           File.Exists(Path.Combine(r1.Dir, "job-01-tests.txt")) && File.Exists(Path.Combine(r1.Dir, "job-04-gamma-3.txt")) &&
           BgStatus.ReadCurrent(paths)?["done"]?.GetValue<bool>() == true, seq + "\n" + r1.Sum);

        var r2 = await Work("20261210-230002", jobs, _ => up, t => t.After = _ => Reqs(("alpha-1", "failed"), ("gamma-3", "passed"), ("delta-4", "passed")));
        var seq2 = string.Join(" | ", r2.Proc.Calls);
        Ok("T82 a failed test skips only its batch and the batches that need it (delta-4 REQUIRES alpha-1); the restart batch still installs last",
           r2.Code != 0 && seq2 == "apply-gamma-3.sh --check | apply-gamma-3.sh " && r2.Sum.Contains("FINISHED with problems: 1 installed, 2 skipped, 1 failed") &&
           r2.Sum.Contains("alpha-1: its test alpha-1 did not pass") && r2.Sum.Contains("delta-4: it needs alpha-1, which was not installed") &&
           r2.Sum.Contains("test alpha-1") && r2.Sum.Contains("./studio.sh background again"), seq2 + "\n" + r2.Sum);

        var r3 = await Work("20261210-230003", jobs, n => n == 0 ? down : up);
        Ok("T83 the restart batch is skipped when the game was not up before it; the earlier installs stand",
           r3.Code != 0 && !r3.Proc.Calls.Any(c => c.StartsWith("apply-gamma-3.sh")) && r3.Sum.Contains("game was not running") &&
           r3.Sum.Contains("Installed: alpha-1, delta-4"), string.Join(" | ", r3.Proc.Calls) + "\n" + r3.Sum);

        var r4 = await Work("20261210-230004", jobs, n => n == 0 ? up : down);
        Ok("T84 the game not up after a restart install stops the run; the summary gives the recovery steps from docs/game-session.md",
           r4.Code != 0 && r4.Sum.Contains("STOPPED: gamma-3 installed but the game is not running") && r4.Sum.Contains("THE GAME IS DOWN") &&
           r4.Sum.Contains("./mud.sh start") && r4.Sum.Contains("--rollback") && r4.Sum.Contains("aethermud.service") && r4.Sum.Contains("Game:      DOWN"), r4.Sum);

        var r5 = await Work("20261210-230005", jobs, _ => up, onInstall: s => { if (s == "apply-alpha-1.sh") File.WriteAllText(paths.StopFile, "20261210-230005\n"); });
        Ok("T85 Stop never interrupts an installer: the install running when Stop came finishes, nothing after it starts",
           r5.Code != 0 && r5.Proc.Calls.Count == 2 && r5.Sum.Contains("STOPPED by you before job 3 of 4") && r5.Sum.Contains("Installed: alpha-1"), r5.Sum);
        File.WriteAllText(paths.StopFile, "someother\n");

        var r6 = await Work("20261210-230006", jobs, _ => new GameState(true, 2, "[mud] RUNNING"));
        Ok("T86 the restart batch waits for everyone to log out (up to 60 minutes), then is skipped and says so",
           r6.Code != 0 && !r6.Proc.Calls.Any(c => c.StartsWith("apply-gamma-3.sh")) && r6.Sum.Contains("gamma-3: 2 connection(s) stayed open"), r6.Sum);

        var r7 = await Work("20261210-230007", jobs, _ => up, answer: (exe, a) => Path.GetFileName(exe) == "apply-alpha-1.sh" && a.Count == 1 ? (2, "REFUSED: live drift") : a.Count == 1 ? (0, "check OK: ready to install 1 file") : (0, ""));
        var seq7 = string.Join(" | ", r7.Proc.Calls);
        Ok("T87 a refused --check fails only that batch; its dependents are skipped, and no restart follows a failed install",
           r7.Code != 0 && seq7 == "apply-alpha-1.sh --check" && r7.Sum.Contains("alpha-1: its --check did not say ready") &&
           r7.Sum.Contains("delta-4: it needs alpha-1") && r7.Sum.Contains("gamma-3: an install before it failed (alpha-1)"), seq7 + "\n" + r7.Sum);

        var r9 = await Work("20261210-230009", jobs, _ => up, answer: (exe, a) => a.Count == 1 ? (0, "check OK: ready to install 1 file") :
                            Path.GetFileName(exe) == "apply-gamma-3.sh" ? (1, "FAILED") : (0, ""));
        Ok("T89 a failed restart install stops the run and names the next step; the game was up, so no recovery steps",
           r9.Code != 0 && r9.Sum.Contains("STOPPED: gamma-3 did not install") && r9.Sum.Contains("The game is up.") && !r9.Sum.Contains("THE GAME IS DOWN") &&
           r9.Sum.Contains("Installed: alpha-1, delta-4"), r9.Sum);

        var r10 = await Work("20261210-230010", jobs, n => n < 1 ? up : down, answer: (exe, a) => a.Count == 1 ? (0, "check OK: ready to install 1 file") :
                             Path.GetFileName(exe) == "apply-gamma-3.sh" ? (1, "FAILED") : (0, ""));
        Ok("T90 a failed restart install with the game down: the summary carries the recovery steps",
           r10.Code != 0 && r10.Sum.Contains("gamma-3 did not install and the game is not running") && r10.Sum.Contains("THE GAME IS DOWN") &&
           r10.Sum.Contains("journalctl --user -u aethermud.service"), r10.Sum);

        var r11 = await Work("20261210-230011", jobs, _ => up, answer: (exe, a) => a.Count == 1 ? (0, "check OK: ready to install 1 file") :
                             Path.GetFileName(exe) == "apply-alpha-1.sh" ? (1, "FAILED") : (0, ""));
        Ok("T91 a failed ordinary install does not stop the run: dependents skipped, the restart batch skipped, the summary says what to do",
           r11.Code != 0 && r11.Sum.StartsWith("AetherMUD background run") && r11.Sum.Contains("FINISHED with problems: 0 installed, 2 skipped, 1 failed") &&
           r11.Sum.Contains("alpha-1: the install did not finish"), r11.Sum);

        var lo = BgPlanner.Build("overnight", null, Reqs(("alpha-1", "failed"), ("gamma-3", "passed"), ("delta-4", "passed")), cat0.Items, live,
                                 Array.Empty<string>(), _ => Array.Empty<string>());
        Ok("T92 the plan leaves out a batch whose test failed and is not run, and every batch that REQUIRES it; dependencies come from the installer header",
           BgPlanner.Requires(Path.Combine(root, "scripts", "apply-delta-4.sh")).SequenceEqual(new[] { "alpha-1" }) &&
           string.Join(" ", lo.Jobs.Select(j => j.Name)) == "gamma-3 beta-2" && lo.LeftOut.Any(l => l.StartsWith("delta-4: left out, it needs alpha-1")),
           string.Join(" ", lo.Jobs.Select(j => j.Name)) + " | " + string.Join(";", lo.LeftOut));

        var args = BgLaunch.UnitArgs("/am", "20261210-230000", "/usr/bin/dotnet", "/am/x.dll", "/am/test-reports/background/20261210-230000", "tok", "/home/x/.local/state");
        var other = new BgPaths(Path.Combine(root, "elsewhere"), state);
        Ok("T88 the runner starts as a transient systemd user unit with this state folder, survives logout and leaves the game running; no sudo; status names the last summary and ignores a status file of another tree",
           args[0] == "--user" && args.Contains("--collect") && args.Contains("--setenv=XDG_STATE_HOME=/home/x/.local/state") &&
           BgStatus.Line(other) == "Background: no run yet." && args.IndexOf("--") > args.IndexOf("--setenv=XDG_STATE_HOME=/home/x/.local/state") && args.Contains("--property=KillMode=process") && !args.Any(a => a.Contains("sudo")) &&
           args.SkipWhile(a => a != "--").Skip(1).First() == "/usr/bin/dotnet" && BgStatus.Line(paths).StartsWith("Background: last run 20261210-230011"),
           string.Join(" ", args) + " | " + BgStatus.Line(paths));
    }
}
