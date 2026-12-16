using System.Collections.ObjectModel;
using System.Diagnostics;
using AetherMUDStudio.Core;
using Terminal.Gui;
using Attribute = Terminal.Gui.Attribute;

namespace AetherMUDStudio.Tasks;

/// <summary>AetherMUD Studio Tasks for the Fedora terminal. Every action is the owner pressing a button or a key;
/// nothing starts by itself. 1.2.0: Next Prompt. 1.3.0: test before install. 1.3.2/1.3.3: Colors (F9).
/// 1.3.4: Next Prompt fixes.
/// 1.3.5 (owner go 2026-12-09): one simple page. One list of what is ready (the Ready to Test batch and the installer
/// list, one row per candidate) and five buttons: Run Test, Install, Stop, Next Prompt, Menu. Everything else is a
/// key or in the Menu (F2). Install acts only on the marked rows (Space), or on the selected row when none is marked;
/// never on every passed row, and a row already live cannot be marked. The separate install queue, Install All and
/// Test, then Install are gone. Safety rules kept: the test must have passed, a --check of every target first, a
/// summary, a typed y, a fresh --check right before each install, the first failure stops the rest; the installers
/// make the dated backup and record hashes themselves.
/// 1.3.9 (owner 2026-12-10): one button, Test and Install (key t), beside Run Test and Install (both kept). It runs the
/// selected row's test; only when that test passed does it check the installer, ask "everyone logged out?" with a
/// typed y for a batch that stops and starts the game (or does not say), and ask the typed y to install. A test that
/// did not pass stops it with the report path; nothing is installed.</summary>
public sealed class TasksApp(string root, ReadyToTest tests, LocalRunner runner, InstallCatalog cat, InstallAll all, RebootWindow clock, NextPrompt next, ThemeStore themes, BgPaths bg)
{
    public const string KeysText =
        "Keys\n\n" +
        "  Up/Down     select a row\n" +
        "  Space       mark or unmark the row for Install (live rows and rows without an installer cannot be marked)\n" +
        "  Enter       run the selected row's test\n" +
        "  i           Install (marked rows, or the selected row when none is marked)\n" +
        "  t           Test and Install: the selected row's test, then (only if it passed) its install after a typed y\n" +
        "  s           Stop (a running test or install, or the background run after its current job)\n" +
        "  b           Run in background: overnight (tests, then every passed install, game restart last), tests only,\n" +
        "              or Test and Install of the selected row; one typed y, then it runs without this window\n" +
        "  n           Next Prompt\n" +
        "  R           run all tests in the batch\n" +
        "  r           refresh tests and the installer list\n" +
        "  v           view the selected test's result\n" +
        "  c           check the selected installer (read only)\n" +
        "  F1 keys     F2 menu     F9 colors     F10 or Ctrl+Q quit\n";

    readonly WorkList _work = new();
    readonly ObservableCollection<string> _rows = [];
    readonly ListView _list = new() { X = 0, Y = 0, Width = Dim.Fill(), Height = Dim.Fill() };
    readonly TextView _info = new() { ReadOnly = true, WordWrap = true };
    readonly Label _status = new() { X = 0, Y = Pos.AnchorEnd(2), Width = Dim.Fill() };
    readonly Label _game = new() { X = 0, Y = Pos.AnchorEnd(3), Width = Dim.Fill() };
    string _out = "";
    bool _ticking;
    /// <summary>1.3.9: the request whose test Test and Install started; it installs only after that test passed.</summary>
    string? _chain;
    TasksTheme _theme = TasksTheme.Default;
    ColorScheme? _origBase, _origDialog, _origTop, _origMenu;

    public void Run()
    {
        cat.TestGate = n => TestGates.Blocker(n, tests.AllRequests, tests.Loaded);
        Application.Init();
        var top = Application.Top;
        var win = new Window($"AetherMUD Studio Tasks (Fedora)  {root}  -  F1 keys, F2 menu, F9 colors, F10 quits") { X = 0, Y = 0, Width = Dim.Fill(), Height = Dim.Fill() };
        var listFrame = new FrameView("Ready   (Space marks for Install, Enter runs the test)") { X = 0, Y = 0, Width = Dim.Fill(), Height = Dim.Percent(45) };
        _list.SetSource(_rows);
        _list.RowRender += e => StatusRow(e);
        _list.SelectedItemChanged += _ => ShowInfo();
        _list.OpenSelectedItem += _ => RunSelected();
        _list.KeyPress += e =>
        {
            if (e.KeyEvent.Key != Key.Space) return;
            e.Handled = true; ToggleMark();
        };
        listFrame.Add(_list);
        var infoFrame = new FrameView("Selected row and output") { X = 0, Y = Pos.Bottom(listFrame), Width = Dim.Fill(), Height = Dim.Fill(3) };
        _info.Width = Dim.Fill(); _info.Height = Dim.Fill();
        infoFrame.Add(_info);
        var y = Pos.AnchorEnd(1);
        var runBtn = new Button("Run Test") { X = 0, Y = y };
        var instBtn = new Button("Install") { X = Pos.Right(runBtn) + 2, Y = y };
        var bothBtn = new Button("Test and Install") { X = Pos.Right(instBtn) + 2, Y = y };
        var stopBtn = new Button("Stop") { X = Pos.Right(bothBtn) + 2, Y = y };
        var nextBtn = new Button("Next Prompt") { X = Pos.Right(stopBtn) + 2, Y = y };
        var menuBtn = new Button("Menu") { X = Pos.Right(nextBtn) + 2, Y = y };
        runBtn.Clicked += () => RunSelected();
        instBtn.Clicked += async () => await Install();
        bothBtn.Clicked += async () => await TestAndInstall();
        stopBtn.Clicked += async () => await Stop();
        nextBtn.Clicked += async () => await ShowNextPrompt();
        menuBtn.Clicked += () => ShowMenu();
        win.Add(listFrame, infoFrame, _game, _status, runBtn, instBtn, bothBtn, stopBtn, nextBtn, menuBtn);
        top.Add(win);
        top.KeyPress += e => { if (OnKey(e.KeyEvent)) e.Handled = true; };
        _origBase = Colors.Base; _origDialog = Colors.Dialog; _origTop = Colors.TopLevel; _origMenu = Colors.Menu;
        ApplyTheme(themes.Load());
        Application.MainLoop.Invoke(() => { _ = Refresh(); });
        Application.MainLoop.AddTimeout(TimeSpan.FromSeconds(5), ml => { _ = Tick(); return true; });
        Application.Run();
        Application.Shutdown();
    }

    /// <summary>The page's keys (see KeysText). Letter keys act only on the main page, never inside a dialog.</summary>
    bool OnKey(KeyEvent k)
    {
        if (k.Key == (Key.CtrlMask | Key.Q) || k.Key == Key.F10) { Quit(); return true; }
        if (k.Key == Key.F9) { ShowColors(); return true; }
        if (k.Key == Key.F2) { ShowMenu(); return true; }
        if (k.Key == Key.F1) { ShowText("Keys", KeysText); return true; }
        if (Application.Current != Application.Top || k.IsCtrl || k.IsAlt) return false;
        var ch = (char)(uint)(k.Key & Key.CharMask);
        if (k.IsShift && char.IsLower(ch)) ch = char.ToUpperInvariant(ch);
        switch (ch)
        {
            case 'i': _ = Install(); return true;
            case 't': _ = TestAndInstall(); return true;
            case 's': _ = Stop(); return true;
            case 'b': _ = RunInBackground(); return true;
            case 'n': _ = ShowNextPrompt(); return true;
            case 'R': RunAll(); return true;
            case 'r': _ = Refresh(); return true;
            case 'v': _ = ViewResult(); return true;
            case 'c': _ = CheckSelected(); return true;
        }
        return false;
    }

    void Quit()
    {
        if ((cat.Busy || all.Running) && MessageBox.Query("Installer running", "An installer is running. Quitting the window does not stop it, but you will not see its output. Quit anyway?", "No", "Quit") != 1) return;
        if (tests.Running && MessageBox.Query("Tests running", "A test is running on Fedora. It keeps running; the next queued test will not start until Tasks is open again. Quit?", "No", "Quit") != 1) return;
        Application.RequestStop();
    }

    void Say(string s) { _status.Text = s; }

    // ------------------------------------------------------------------ the one list
    async Task Refresh()
    {
        var err = await tests.Refresh();
        cat.Load();
        Rebuild();
        Say(err ?? $"Loaded {DateTime.Now:HH:mm:ss}: {tests.Items.Count} in the test batch, {cat.Items.Count} on the installer list." +
                   (cat.Problems.Count > 0 ? $" Installer list problems: {cat.Problems.Count} (Menu, Installer list)." : ""));
        UpdateGame();
    }

    void Rebuild()
    {
        _work.Build(tests.Items, cat.Items, WorkList.LiveFromLog(cat.LogFile));
        ShowRows();
    }

    void ShowRows()
    {
        var keep = _list.SelectedItem;
        _rows.Clear();
        foreach (var r in _work.Rows) _rows.Add(_work.RowText(r));
        if (_rows.Count == 0) _rows.Add("(nothing ready: the test batch and the installer list are empty)");
        _list.SetSource(_rows);
        if (keep >= 0 && keep < _rows.Count) _list.SelectedItem = keep;
        ShowInfo();
    }

    WorkRow? Sel() => _list.SelectedItem >= 0 && _list.SelectedItem < _work.Rows.Count ? _work.Rows[_list.SelectedItem] : null;

    void ShowInfo()
    {
        var (cur, nxt) = tests.NowAndNext();
        var head = (cur != null ? $"Now running: {cur.Title} ({cur.StateWord})" : "No test running.") +
                   (nxt != null ? $"  Next: {nxt.Title}" : "") + "\n";
        var r = Sel();
        var body = "";
        if (r?.Test is { } it)
            body += $"\nTEST  {it.Name}: {it.StatusWord}\n{it.Explanation}\n{it.Summary}\n{it.TimeLine}\nRequest {it.Id}, suite {it.Req.Suite}" +
                    (it.ResultRunId != null ? $", result run {it.ResultRunId} (v views it)" : "") + "\n";
        if (r?.Inst is { } ins)
            body += $"\nINSTALL  scripts/apply-{ins.Name}.sh  sha256 {ins.Sha[..Math.Min(16, ins.Sha.Length)]}\nState: {_work.InstallWord(r)}" +
                    (ins.CheckedAt is { } t ? $" (checked {t:HH:mm:ss})" : "") + $"\nRestarts the game: {ins.RestartText}" +
                    (ins.LastLogFile != null ? $"\nFull output saved: {ins.LastLogFile}" : "") + "\n";
        if (r != null && r.Inst == null) body += "\nNo installer on tools/studio/installers.txt for this row.\n";
        _info.Text = head + body + (_out != "" ? "\n---- output\n" + _out : "");
    }

    void ToggleMark()
    {
        if (Sel() is not { } r) return;
        Say(_work.ToggleMark(r));
        ShowRows();
    }

    void ClearOut() { _out = ""; ShowInfo(); }
    void Out(string line) => Application.MainLoop.Invoke(() =>
    {
        _out += line + "\n";
        ShowInfo();
        _info.MoveEnd();
    });

    // ------------------------------------------------------------------ tests
    void RunSelected()
    {
        if (Sel() is not { Test: { } it }) { Say("The selected row has no test in the Ready to Test batch."); return; }
        StartPlan(tests.PlanRunThis(it.Id));
    }

    void RunAll() => StartPlan(tests.PlanRunAll());

    bool StartPlan(RunPlan p)
    {
        if (BgBusy() is { } bgb) { Say(bgb); return false; }
        var approved = false;
        if (p.NeedsApproval.Count > 0)
        {
            if (MessageBox.Query("Prerequisite", p.ApprovalText(), "No", "Run both") != 1) { Say("Not started."); return false; }
            approved = true;
        }
        if (p.Empty && !approved) { Say("Nothing to run: every test in the batch already has a result on the current version."); return false; }
        if (!p.Empty)
        {
            var names = string.Join(", ", p.Run.Select(r => r.Name));
            if (MessageBox.Query("Run", $"Run {names}?\nAbout {Math.Max(1, (p.EstimateS + 30) / 60)} min, one at a time, in a private copy of the game.", "No", "Run") != 1)
            { Say("Not started."); return false; }
        }
        Say(tests.Start(p, approved));
        Rebuild();
        return true;
    }

    async Task ViewResult()
    {
        if (Sel() is not { Test.ResultRunId: { } id }) { Say("The selected row has no test result on the current version yet."); return; }
        var r = await runner.Summary(id);
        ShowText($"Result {id}", r.ConnectionOk ? r.Stdout : "Could not read it: " + r.Message);
    }

    /// <summary>Stop: asks what to stop, offering only what is running.</summary>
    async Task Stop()
    {
        if (all.Running)
        {
            if (MessageBox.Query("Stop", "Stop installing after the installer that is running now? (A running installer is never killed.)", "No", "Stop after current") == 1)
            { all.Stop(); Say("Installs stop after the one running now."); }
            return;
        }
        if (!tests.Running && BgLock.Held(bg.Lock))
        {
            if (MessageBox.Query("Stop", "Stop the background run after the job running now? (A running test finishes; an installer is never interrupted.)", "No", "Stop after current") == 1)
                Say(BgStatus.RequestStop(bg));
            return;
        }
        if (!tests.Running) { Say("Nothing is running."); return; }
        var a = MessageBox.Query("Stop", "Stop the tests?\n\nAfter current: the running test finishes, nothing more starts.\nNow: the running test stops at once and gives no pass or fail.", "No", "After current", "Now");
        if (a == 1) Say(tests.StopAfterCurrent());
        else if (a == 2) Say(await tests.StopNow());
        Rebuild();
    }

    // ------------------------------------------------------------------ installs
    /// <summary>Install the marked rows, or the selected row when none is marked. Test gate, --check of every target,
    /// a summary, a typed y, then each install with a fresh --check first; the first failure stops the rest.</summary>
    async Task Install()
    {
        if (cat.Busy || all.Running) { Say("An installer is running."); return; }
        if (BgBusy() is { } bgb) { Say(bgb); return; }
        await Refresh();
        var (names, why) = _work.InstallTargets(Sel());
        if (names.Count == 0) { Say(why); return; }
        UpdateGame();
        ClearOut(); Say($"Checking {string.Join(", ", names)} (read only)...");
        var blocked = await all.CheckAll(clock, Out, names);
        Rebuild();
        if (blocked != null) { Say(blocked); return; }
        var lines = string.Join("\n", all.Ready.Select((it, i) => $"{i + 1}. {it.Name}  (restarts the game: {it.RestartText})"));
        var text = $"Every check said ready. Install these {all.Ready.Count}, in this order?\n\n{lines}\n\n" +
                   "Each one is checked again right before it installs; the first one that is not ready or does not finish stops the rest. " +
                   "Each installer makes its dated backup first. Everyone must be logged out; the installers refuse otherwise.";
        if (!TypedConfirm("Install", text, "install")) { all.Ready.Clear(); Say("Nothing installed."); return; }
        Say($"Installing {all.Ready.Count}...");
        var msg = await all.InstallChecked(clock, Out);
        foreach (var n in names) _work.Marked.Remove(n);
        Rebuild();
        Say(msg);
    }

    /// <summary>1.3.9 Test and Install on the selected row. A test already passed on the current version goes straight
    /// to the install questions; otherwise the test starts and Tick finishes the chain when it ends.</summary>
    async Task TestAndInstall()
    {
        if (cat.Busy || all.Running) { Say("An installer is running."); return; }
        if (BgBusy() is { } bgb) { Say(bgb); return; }
        if (_chain != null) { Say($"Test and Install is already waiting on the test {_chain}."); return; }
        var (ok, why) = TestThenInstall.CanStart(Sel());
        if (!ok) { Say(why); return; }
        var r = Sel()!;
        if (r.Test!.Status == ReadyStatus.Passed) { await InstallAfterTest(r.Key); return; }
        if (tests.Running) { Say("A test is running now; press Test and Install again when it has ended."); return; }
        if (!StartPlan(tests.PlanRunThis(r.Test.Id))) return;
        _chain = r.Test.Id;
        Say($"Test and Install: testing {r.Test.Name}. It installs only if the test passes, and only after your typed y.");
    }

    /// <summary>Called from Tick while a chain waits: nothing until the tests have ended, then install or stop.</summary>
    async Task ChainTick()
    {
        if (_chain is not { } id || tests.Running) return;
        await tests.Refresh(); cat.Load(); Rebuild();
        var row = _work.Rows.FirstOrDefault(r => r.Test?.Id == id);
        var (step, why) = TestThenInstall.Next(row?.Test, tests.Running);
        if (step == ChainStep.Wait) return;
        _chain = null;
        if (step == ChainStep.Stop)
        {
            var path = TestThenInstall.ReportPath(root, row?.Test, tests.Queue.Data, id);
            Out($"Test and Install stopped: {why}. Nothing was installed. Report: {path}");
            Say($"Test and Install stopped: {why}. Nothing installed. Report: {path}");
            return;
        }
        var key = row!.Key;
        Application.MainLoop.Invoke(() => { _ = InstallAfterTest(key); });
    }

    /// <summary>The install half: a read-only --check, the logged-out question for a restarting batch, the typed y,
    /// then the install (checked again right before it runs).</summary>
    async Task InstallAfterTest(string key)
    {
        if (cat.Busy || all.Running) { Say("An installer is running."); return; }
        if (BgBusy() is { } bgb) { Say(bgb); return; }
        await Refresh();
        var r = _work.Rows.FirstOrDefault(x => x.Key == key);
        if (r?.Inst is not { } ins) { Say($"{key} is no longer on the installer list. Nothing installed."); return; }
        if (WorkList.IsLive(r)) { Say($"{key} is already live. Nothing to install."); return; }
        if (r.Test?.Status != ReadyStatus.Passed) { Say($"{key}: its test has not passed on the current version. Nothing installed."); return; }
        ClearOut(); Say($"The test passed. Checking {key} (read only)...");
        var blocked = await all.CheckAll(clock, Out, new[] { key });
        Rebuild();
        if (blocked != null) { Say(blocked); return; }
        var it = all.Ready.FirstOrDefault(x => x.Name == key) ?? ins;
        if (TestThenInstall.AsksLoggedOut(it) &&
            !TypedConfirm("Everyone logged out?", $"{key} stops and starts the game ({it.RestartText}).\n\nIs everyone logged out of the game? " +
                          "The installer refuses while anyone is connected.", "confirm that everyone is logged out"))
        { all.Ready.Clear(); Say("Nothing installed: not confirmed that everyone is logged out."); return; }
        var text = $"The test passed and the check said ready. Install {key} now?\n\nRestarts the game: {it.RestartText}\n\n" +
                   "It is checked again right before it installs; the installer makes its dated backup first.";
        if (!TypedConfirm("Install", text, "install")) { all.Ready.Clear(); Say("Nothing installed."); return; }
        Say($"Installing {key}...");
        var msg = await all.InstallChecked(clock, Out);
        _work.Marked.Remove(key);
        Rebuild();
        Say(msg);
    }

    /// <summary>A summary with a text box: only a typed y (or Y) and Enter or OK confirms.</summary>
    bool TypedConfirm(string title, string text, string verb)
    {
        var ok = false;
        var d = new Dialog(title, 0, 0) { Width = Dim.Percent(80), Height = Dim.Percent(70) };
        var tv = new TextView { Text = text, ReadOnly = true, WordWrap = true, Width = Dim.Fill(), Height = Dim.Fill(3) };
        var lbl = new Label($"Type y to {verb}, anything else cancels:") { X = 0, Y = Pos.AnchorEnd(2) };
        var tf = new TextField("") { X = Pos.Right(lbl) + 1, Y = Pos.AnchorEnd(2), Width = 6 };
        var okBtn = new Button("OK", true);
        var cancel = new Button("Cancel");
        void Finish() { ok = WorkList.TypedYes(tf.Text?.ToString()); Application.RequestStop(); }
        okBtn.Clicked += Finish;
        cancel.Clicked += () => { ok = false; Application.RequestStop(); };
        d.Add(tv, lbl, tf); d.AddButton(okBtn); d.AddButton(cancel);
        Style(d);
        tf.SetFocus();
        Application.Run(d);
        return ok;
    }

    async Task CheckSelected()
    {
        if (Sel() is not { Inst: { } it }) { Say("The selected row has no installer."); return; }
        if (cat.Busy || all.Running) { Say("An installer is running."); return; }
        ClearOut(); Say($"Checking {it.Name} (read only)...");
        await cat.Check(it, Out);
        Rebuild();
        Say($"{it.Name}: {it.Word}. Restarts the game: {it.RestartText}. Output saved: {it.LastLogFile}");
    }

    async Task RollbackSelected()
    {
        if (Sel() is not { Inst: { } it }) { Say("The selected row has no installer."); return; }
        var bks = cat.Backups(it);
        if (bks.Count == 0) { Say($"No backup of {it.Name} in backups/. Use the rollback line the installer printed."); return; }
        if (BgBusy() is { } bgb) { Say(bgb); return; }
        var pick = MessageBox.Query("Rollback " + it.Name, "Which backup?\n" + string.Join("\n", bks.Take(3)), bks.Take(3).Select(Path.GetFileName).Append("Cancel").Select(s => (NStack.ustring)s!).ToArray());
        if (pick < 0 || pick >= Math.Min(3, bks.Count)) { Say("No rollback."); return; }
        var bk = bks[pick];
        ClearOut();
        var (ok, _) = await cat.RollbackCheck(it, bk, Out);
        if (!ok) { Say("The rollback check did not say OK; nothing was changed."); return; }
        if (!TypedConfirm("Rollback " + it.Name, $"Roll {it.Name} back from {bk}?\nThis restores code only; saves are untouched. Everyone must be logged out.", "roll back"))
        { Say("No rollback."); return; }
        Say($"Rolling back {it.Name}...");
        var done = await cat.Rollback(it, bk, clock, Out);
        Rebuild();
        Say(done ? $"{it.Name} rolled back." : $"{it.Name}: rollback did not finish; read the output.");
    }

    // ------------------------------------------------------------------ menu
    void ShowMenu()
    {
        var items = new (string Label, Action Act)[]
        {
            ("Run all tests in the batch           R", RunAll),
            ("Run in background...                 b", () => _ = RunInBackground()),
            ("Background status and last summary", ShowBackground),
            ("View the selected test's result      v", () => _ = ViewResult()),
            ("Check the selected installer (read)  c", () => _ = CheckSelected()),
            ("Rollback the selected installer...", () => _ = RollbackSelected()),
            ("Refresh tests and installers         r", () => _ = Refresh()),
            ("Installer list problems", () => ShowText("Installer list (tools/studio/installers.txt)",
                cat.Problems.Count == 0 ? "No problems." : string.Join("\n", cat.Problems))),
            ("Install log", () => ShowText("Install log " + cat.LogFile, File.Exists(cat.LogFile) ? string.Join("\n", File.ReadAllLines(cat.LogFile).TakeLast(200)) : "No install log yet.")),
            ("Colors                               F9", ShowColors),
            ("Keys                                 F1", () => ShowText("Keys", KeysText)),
        };
        Action? chosen = null;
        var d = new Dialog("Menu (F2)", 0, 0) { Width = 50, Height = items.Length + 5 };
        var lv = new ListView(items.Select(i => i.Label).ToList()) { X = 1, Y = 0, Width = Dim.Fill(1), Height = items.Length };
        lv.OpenSelectedItem += e => { chosen = items[e.Item].Act; Application.RequestStop(); };
        var close = new Button("Close", true);
        close.Clicked += () => Application.RequestStop();
        d.Add(lv); d.AddButton(close);
        Style(d);
        lv.SetFocus();
        Application.Run(d);
        chosen?.Invoke();
    }

    /// <summary>Next Prompt: the draft in an editable box (keys only, 1.3.6). Save (the main action) writes
    /// ~/.local/state/aethermud-tasks/next-prompt.txt and shows the full path; Copy uses wl-copy, or over SSH says so
    /// and saves instead.</summary>
    async Task ShowNextPrompt()
    {
        Say("Building the next prompt (read only)...");
        var (ok, text) = await next.Generate();
        if (!ok) { Say("Next Prompt failed; nothing changed."); ShowText("Next Prompt failed", text); return; }
        Say("Next prompt ready. Edit it if you like, then Copy or Save.");
        var d = new Dialog("Next Prompt (draft; edit before sending)", 0, 0) { Width = Dim.Percent(90), Height = Dim.Percent(85) };
        // 1.3.6: the box ignores the mouse (clicks and drags once turned into typed text); keys edit as before.
        var tv = new KeyOnlyTextView { Text = text, ReadOnly = false, WordWrap = true, Width = Dim.Fill(), Height = Dim.Fill(1) };
        var save = new Button("Save", true);           // the main action (Enter on the buttons)
        var copy = new Button("Copy");
        var close = new Button("Close");
        save.Clicked += () =>
        {
            var (ok, msg) = next.Save(tv.Text.ToString() ?? "");
            Say(msg);
            MessageBox.Query(ok ? "Saved" : "Not saved", msg, "OK");
        };
        copy.Clicked += () => { var msg = next.Copy(tv.Text.ToString() ?? ""); Say(msg); MessageBox.Query("Copy", msg, "OK"); };
        close.Clicked += () => Application.RequestStop();
        d.Add(tv); d.AddButton(save); d.AddButton(copy); d.AddButton(close);
        Style(d);
        Application.Run(d);
    }

    // ------------------------------------------------------------------ Colors (1.3.3)
    // A preset gives four schemes: frames (Window, FrameView, Dialog and plain containers), text (labels and buttons on
    // the window background), lists (rows and the selected row) and text panes (TextView, which draws with Focus too).
    ColorScheme _csFrame = new(), _csText = new(), _csList = new(), _csPane = new();

    static Attribute A(Color fg, Color bg) => new(fg, bg);

    void ApplyTheme(TasksTheme t)
    {
        _theme = t;
        if (t.IsDefault && _origBase != null)
        {
            /* Default blue: Terminal.Gui's own schemes, exactly as before 1.3.3. */
            Colors.Base = _origBase; Colors.Dialog = _origDialog ?? _origBase;
            Colors.TopLevel = _origTop ?? _origBase; Colors.Menu = _origMenu ?? _origBase;
        }
        else
        {
            _csFrame = new ColorScheme { Normal = A(t.Frame, t.WindowBg), Focus = A(t.Frame, t.WindowBg), HotNormal = A(t.Frame, t.WindowBg),
                                         HotFocus = A(t.Frame, t.WindowBg), Disabled = A(t.Disabled, t.WindowBg) };
            _csText = new ColorScheme { Normal = A(t.Text, t.WindowBg), Focus = A(t.ButtonFg, t.ButtonBg), HotNormal = A(t.Hot, t.WindowBg),
                                        HotFocus = A(t.ButtonFg, t.ButtonBg), Disabled = A(t.Disabled, t.WindowBg) };
            _csList = new ColorScheme { Normal = A(t.PaneText, t.PaneBg), Focus = A(t.SelectedFg, t.SelectedBg), HotNormal = A(t.SelectedFg, t.SelectedBg),
                                        HotFocus = A(t.SelectedFg, t.SelectedBg), Disabled = A(t.Disabled, t.PaneBg) };
            _csPane = new ColorScheme { Normal = A(t.PaneText, t.PaneBg), Focus = A(t.PaneText, t.PaneBg), HotNormal = A(t.PaneText, t.PaneBg),
                                        HotFocus = A(t.SelectedFg, t.SelectedBg), Disabled = A(t.Disabled, t.PaneBg) };
            Colors.Base = _csFrame; Colors.TopLevel = _csFrame; Colors.Dialog = _csText; Colors.Menu = _csText;
        }
        foreach (var w in Application.Top.Subviews) Style(w);
        if (Application.Current != null && Application.Current != Application.Top) Style(Application.Current);
        Application.Top.SetNeedsDisplay();
        Application.Current?.SetNeedsDisplay();
    }

    /// <summary>Gives every view under root its scheme for the current preset, except the Colors page's preview labels
    /// (Data "keep"). Default blue puts back Terminal.Gui's Base (Dialog inside a dialog), as before 1.3.3.</summary>
    void Style(View root)
    {
        var dflt = _theme.IsDefault && _origBase != null ? (root is Dialog ? _origDialog ?? _origBase : _origBase) : null;
        void Walk(View v)
        {
            if (v.Data as string == "keep") return;
            v.ColorScheme = dflt ?? v switch { TextView => _csPane, ListView => _csList, Button or Label or TextField => _csText, _ => _csFrame };
            foreach (var c in v.Subviews) Walk(c);
        }
        Walk(root);
    }

    /// <summary>Status words keep their color in every preset; the selected row keeps the selected colors (Default
    /// blue: only while the list has focus, as before).</summary>
    void StatusRow(ListViewRowEventArgs e)
    {
        if (e.Row < 0 || e.Row >= _rows.Count) return;
        if (e.Row == _list.SelectedItem && (_list.HasFocus || !_theme.IsDefault)) return;
        if (e.Row < _work.Rows.Count && _work.StatusOf(_work.Rows[e.Row]) is { } st) e.RowAttribute = new Attribute(_theme.ColorOf(st), _theme.PaneBg);
    }

    void ShowColors()
    {
        var presets = TasksTheme.Presets;
        var d = new Dialog("Colors (F9)", 0, 0) { Width = 110, Height = presets.Count + 8 };
        var names = new ListView(presets.Select(p => p.Name).ToList()) { X = 1, Y = 1, Width = 18, Height = presets.Count };
        d.Add(new Label("Preset") { X = 1, Y = 0 }, new Label("Preview (each line in its own preset: text, frame, row, selected row, status words)") { X = 21, Y = 0 });
        for (var i = 0; i < presets.Count; i++)
        {
            var t = presets[i];
            var x = 21;
            foreach (var (text, fg, bg) in t.PreviewParts())
            {
                d.Add(new Label(text) { X = x, Y = 1 + i, Data = "keep",
                                        ColorScheme = new ColorScheme { Normal = A(fg, bg), Focus = A(fg, bg), HotNormal = A(fg, bg), HotFocus = A(fg, bg) } });
                x += text.Length;
            }
        }
        names.SelectedItem = Math.Max(0, presets.ToList().FindIndex(p => p.Name == _theme.Name));
        names.SelectedItemChanged += e =>
        {
            if (e.Item < 0 || e.Item >= presets.Count) return;
            ApplyTheme(presets[e.Item]);
            var err = themes.Save(presets[e.Item]);
            Say(err == null ? $"Colors: {presets[e.Item].Name} (saved to {themes.Path})." : $"Colors: {presets[e.Item].Name} applied, but not saved: {err}");
        };
        d.Add(names, new Label("Up and down apply a preset at once and save it.") { X = 1, Y = presets.Count + 2 });
        var close = new Button("Close", true);
        close.Clicked += () => Application.RequestStop();
        d.AddButton(close);
        Style(d);
        Application.Run(d);
    }

    void ShowText(string title, string text)
    {
        var d = new Dialog(title, 0, 0) { Width = Dim.Percent(90), Height = Dim.Percent(85) };
        var tv = new TextView { Text = text, ReadOnly = true, Width = Dim.Fill(), Height = Dim.Fill(1) };
        var ok = new Button("Close", true);
        ok.Clicked += () => Application.RequestStop();
        d.Add(tv); d.AddButton(ok);
        Style(d);
        Application.Run(d);
    }

    async Task Tick()
    {
        if (_ticking) return;
        _ticking = true;
        try
        {
            if (tests.Running) { await tests.Tick(); Rebuild(); }
            if (_chain != null) await ChainTick();
            UpdateGame();
        }
        catch (Exception e) { Say("Status update failed: " + e.Message); }
        finally { _ticking = false; }
    }

    void UpdateGame() => _game.Text = clock.Describe(DateTime.Now) + (clock.Blocker() is { } b ? "  INSTALLS PAUSED: " + b : "") + "   " + BgStatus.Line(bg);

    /// <summary>1.4.0: while a background run is active, this window starts no test, install or rollback.</summary>
    string? BgBusy() => BgLock.Held(bg.Lock) ? "A background run is active; Tasks starts nothing until it ends (s stops it after its current job)." : null;

    void ShowBackground()
    {
        var c = BgStatus.ReadCurrent(bg);
        var path = c?["summary"]?.ToString();
        ShowText("Background", BgStatus.Line(bg) + "\n\n" + (path != null && File.Exists(path) ? File.ReadAllText(path) : "No summary yet."));
    }

    /// <summary>1.4.0 Run in background: pick the kind, read the list, a typed y to "everyone logged out?" when a job
    /// restarts the game, a typed y to start. Then the detached runner does it all; this window can close.</summary>
    async Task RunInBackground()
    {
        if (cat.Busy || all.Running) { Say("An installer is running."); return; }
        var pick = MessageBox.Query("Run in background", "What should run in the background?\n\nOvernight: Run All, then every passed batch in installer-list order, a game restart batch last.\n" +
                                    "Tests only: Run All.\nTest and Install: the selected row only.", "Cancel", "Overnight", "Tests only", "Test and Install");
        if (pick is < 1 or > 3) { Say("Not started."); return; }
        var kind = BgPlanner.Kinds[pick - 1];
        string? name = null;
        if (kind == "test-install") { if (Sel()?.Inst is not { } ins) { Say("The selected row has no installer."); return; } name = ins.Name; }
        await Refresh();
        var (jobs, left, why) = BgPlanner.Build(kind, name, tests.AllRequests, cat.Items, WorkList.LiveFromLog(cat.LogFile),
            tests.PlanRunAll().Run.Select(r => r.Id).ToList(), id => tests.PlanRunThis(id).Run.Select(r => r.Id).ToList());
        if (why != null) { Say(why); return; }
        var active = await runner.Active();
        if (BgStatus.StartBlocker(bg, tests.Running || !active.ConnectionOk || active.Stdout.Trim() is not ("[]" or ""), BgStatus.InstallerRunning()) is { } no) { Say(no); return; }
        var loggedOut = false;
        if (jobs.Any(j => j.Kind == BgJob.Install && j.Restarts))
        {
            var r = jobs.First(j => j.Kind == BgJob.Install && j.Restarts);
            if (!TypedConfirm("Everyone logged out?", $"{r.Name} stops and starts the game. It runs last, only if everything before it passed and the game is up; " +
                              "it waits up to 60 minutes for everyone to log out.\n\nIs everyone logged out, or will be by then?", "confirm"))
            { Say("Not started: not confirmed that everyone is logged out."); return; }
            loggedOut = true;
        }
        if (!TypedConfirm("Run in background", BgPlanner.ConfirmText(kind, jobs, left), "start")) { Say("Not started."); return; }
        var (ok, msg) = BgLaunch.Start(bg, kind, jobs, loggedOut);
        Say(msg); UpdateGame();
    }
}

public enum ChainStep { Wait, Install, Stop }

/// <summary>1.3.9 Test and Install: the decisions, as pure data (self-tests T71-T75).</summary>
public static class TestThenInstall
{
    /// <summary>Whether the selected row can start Test and Install: it needs an installer that is not live and a test
    /// in the batch.</summary>
    public static (bool Ok, string Why) CanStart(WorkRow? r)
    {
        if (r == null) return (false, "Select a row first.");
        if (r.Inst == null) return (false, $"{r.Key} has no installer on tools/studio/installers.txt; use Run Test.");
        if (WorkList.IsLive(r)) return (false, $"{r.Key} is already live. Nothing to test or install.");
        if (r.Test == null) return (false, $"{r.Key} has no test in the batch; Test and Install needs one.");
        return (true, "");
    }

    /// <summary>After the tests ended: install only on Passed; a test still queued or running waits; anything else stops.</summary>
    public static (ChainStep Step, string Why) Next(ReadyItem? test, bool testsRunning) => test?.Status switch
    {
        null => (ChainStep.Stop, "its test left the batch"),
        ReadyStatus.Passed => (ChainStep.Install, ""),
        ReadyStatus.Running => (ChainStep.Wait, ""),
        ReadyStatus.NotRun when testsRunning || test.Queued => (ChainStep.Wait, ""),
        ReadyStatus.NotRun => (ChainStep.Stop, $"the test {test.Name} did not run"),
        var s => (ChainStep.Stop, $"the test {test.Name} ended {ReadyItem.Word(s!.Value)}, not passed"),
    };

    /// <summary>The logged-out question is asked unless the installer's check said plainly that it does not stop or
    /// start the game.</summary>
    public static bool AsksLoggedOut(Installer i) => !i.RestartText.StartsWith("no:", StringComparison.Ordinal);

    /// <summary>Where the owner reads why the test did not pass: the saved queue report of that request, else the run's
    /// saved report folder, else the run's own folder name.</summary>
    public static string ReportPath(string root, ReadyItem? test, QueueData q, string requestId)
    {
        var qi = q.Items.Concat(q.History).Where(i => i.RequestId == requestId).OrderByDescending(i => i.EnqueuedAt).FirstOrDefault();
        if (qi?.ReportPath is { Length: > 0 } p) return p;
        var run = qi?.RunId ?? test?.ResultRunId;
        return run != null ? Path.Combine(root, "test-reports", "runs", run) : "no run recorded (Menu, Install log; v on the row)";
    }
}

/// <summary>1.3.5: one row per candidate on the main page: its test in the Ready to Test batch, its installer on
/// tools/studio/installers.txt, or both.</summary>
public sealed class WorkRow
{
    public required string Key { get; init; }       // the installer name, or the request id of a test-only row
    public ReadyItem? Test { get; set; }
    public Installer? Inst { get; set; }
    public bool LiveByLog { get; set; }
}

/// <summary>1.3.5: the main page's list, marks and install targets. Pure data, no terminal (self-tests T51-T56).</summary>
public sealed class WorkList
{
    public List<WorkRow> Rows { get; } = new();
    public HashSet<string> Marked { get; } = new();

    /// <summary>Installer rows in list order (each with its batch test when there is one), then batch tests that have
    /// no installer. Marks of rows that left the list or became live are dropped.</summary>
    public void Build(IReadOnlyList<ReadyItem> batch, IReadOnlyList<Installer> installers, ISet<string> liveByLog)
    {
        Rows.Clear();
        var used = new HashSet<string>();
        foreach (var ins in installers)
        {
            var t = batch.FirstOrDefault(b => b.Id == ins.Name) ??
                    batch.FirstOrDefault(b => b.Req.Candidate.Split(' ')[0].TrimEnd('/') == "worktrees/" + ins.Name);
            if (t != null) used.Add(t.Id);
            Rows.Add(new WorkRow { Key = ins.Name, Inst = ins, Test = t, LiveByLog = liveByLog.Contains(ins.Name) });
        }
        foreach (var b in batch.Where(b => !used.Contains(b.Id))) Rows.Add(new WorkRow { Key = b.Id, Test = b });
        Marked.RemoveWhere(k => Rows.FirstOrDefault(r => r.Key == k) is not { } r || !Markable(r));
    }

    /// <summary>Live: the installer's last check said already installed, it installed this session, or the install log's
    /// last word on it is a successful install (a later successful rollback undoes that).</summary>
    public static bool IsLive(WorkRow r) =>
        r.Inst != null && (r.Inst.State is InstState.AlreadyInstalled or InstState.Installed ||
                           (r.LiveByLog && r.Inst.State is not (InstState.RolledBack or InstState.Ready)));

    public static bool Markable(WorkRow r) => r.Inst != null && !IsLive(r);

    public string ToggleMark(WorkRow r)
    {
        if (Marked.Remove(r.Key)) return $"Unmarked {r.Key}.";
        if (r.Inst == null) return $"{r.Key} has no installer on tools/studio/installers.txt; nothing to mark.";
        if (IsLive(r)) return $"{r.Key} is already live; it cannot be marked.";
        Marked.Add(r.Key);
        return $"Marked {r.Key} for Install ({Marked.Count} marked).";
    }

    /// <summary>What Install acts on: the marked rows (in list order), or the selected row when none is marked. Never
    /// every passed row. Returns the names, or none and the reason.</summary>
    public (List<string> Names, string Why) InstallTargets(WorkRow? selected)
    {
        if (Marked.Count > 0)
        {
            var names = Rows.Where(r => Marked.Contains(r.Key) && Markable(r)).Select(r => r.Key).ToList();
            return names.Count > 0 ? (names, "") : (names, "The marked rows are no longer installable (live or gone). Nothing to install.");
        }
        if (selected == null) return (new(), "Select a row, or mark rows with Space, then Install.");
        if (selected.Inst == null) return (new(), $"{selected.Key} has no installer on tools/studio/installers.txt.");
        if (IsLive(selected)) return (new(), $"{selected.Key} is already live. Nothing to install.");
        return (new() { selected.Key }, "");
    }

    public static bool TypedYes(string? s) => s?.Trim() is "y" or "Y";

    public string InstallWord(WorkRow r) =>
        r.Inst == null ? "-" : IsLive(r) ? "live" : r.Inst.State == InstState.NotChecked ? "waiting" : r.Inst.Word;

    public string RowText(WorkRow r)
    {
        var box = Markable(r) ? (Marked.Contains(r.Key) ? "[x]" : "[ ]") : "   ";
        var test = r.Test?.StatusWord ?? (r.Inst != null ? "no test in batch" : "");
        var gate = r.Inst != null && r.Test != null && r.Test.Status != ReadyStatus.Passed && !IsLive(r) ? "  (test not passed)" : "";
        return $"{box} {Cut(r.Key, 32),-32} {Cut(test, 16),-16} {InstallWord(r)}{gate}";
    }

    public StatusKind? StatusOf(WorkRow r)
    {
        if (r.Test?.Status is ReadyStatus.Failed or ReadyStatus.CouldNotRun) return StatusKind.Failed;
        if (r.Test?.Status == ReadyStatus.Running || r.Inst?.State == InstState.Installing) return StatusKind.Running;
        if (r.Inst?.State is InstState.Refused or InstState.Failed) return StatusKind.Failed;
        if (r.Test?.Status is ReadyStatus.Stopped or ReadyStatus.Unknown) return StatusKind.Warning;
        if (r.Test?.Status == ReadyStatus.Passed || IsLive(r)) return StatusKind.Passed;
        return null;
    }

    static string Cut(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "~";

    /// <summary>Names whose last successful install-log event is an install (not a rollback). Unreadable log: none.</summary>
    public static HashSet<string> LiveFromLog(string logFile)
    {
        var live = new HashSet<string>();
        try
        {
            if (!File.Exists(logFile)) return live;
            foreach (var l in File.ReadLines(logFile))
            {
                var m = System.Text.RegularExpressions.Regex.Match(l, @"^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d (install|rollback) ([a-z0-9-]+): exit (-?\d+)");
                if (!m.Success || m.Groups[3].Value != "0") continue;
                if (m.Groups[1].Value == "install") live.Add(m.Groups[2].Value); else live.Remove(m.Groups[2].Value);
            }
        }
        catch { }
        return live;
    }
}

/// <summary>Next Prompt (studionext-20261208): runs tools/studio/next_prompt.py, which only reads the project, and copies
/// or saves the result. It never sends the prompt anywhere and never starts a test, an installer or the game.</summary>
public sealed class NextPrompt(string root, string stateDir, IProc proc, string clipboardExe = "/usr/bin/wl-copy",
                                Func<string, string?>? env = null, Func<string, string?>? toTmux = null,
                                Func<string, string?>? toEditor = null)
{
    readonly Func<string, string?> _env = env ?? Environment.GetEnvironmentVariable;

    /// <summary>1.4.2 (owner 2026-12-10: Copy must reach the clipboard over SSH). Inside tmux, "tmux load-buffer -w -"
    /// hands the text to tmux, which sends it to the outer terminal's clipboard (OSC 52; works with tmux's default
    /// set-clipboard external). Returns what was done, or null. Program.cs passes this; self-tests pass stubs.</summary>
    public static string? TmuxCopy(string text)
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TMUX"))) return null;
        try
        {
            var psi = new ProcessStartInfo("tmux", "load-buffer -w -")
            { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            using var p = Process.Start(psi)!;
            p.StandardInput.Write(text); p.StandardInput.Close();
            if (!p.WaitForExit(5000)) { try { p.Kill(true); } catch { } return null; }
            return p.ExitCode == 0 ? "sent to your terminal clipboard through tmux" : null;
        }
        catch { return null; }
    }

    /// <summary>1.4.2: opens the saved file in the VS Code window this SSH session belongs to (Remote-SSH remote-cli,
    /// code or code-insiders), so Ctrl+A, Ctrl+C always works. Tries the session's VSCODE_IPC_HOOK_CLI, then the three
    /// newest vscode-ipc sockets (a tmux session can hold a stale one). Returns what was done, or null.</summary>
    public static string? OpenInEditor(string file)
    {
        try
        {
            var home = Environment.GetEnvironmentVariable("HOME") ?? "";
            var clis = new List<string>();
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':'))
                if (dir.EndsWith("remote-cli")) foreach (var n in new[] { "code-insiders", "code" })
                    if (File.Exists(Path.Combine(dir, n))) clis.Add(Path.Combine(dir, n));
            foreach (var srv in new[] { ".vscode-server-insiders", ".vscode-server" })
            {
                var b = Path.Combine(home, srv, "cli", "servers");
                if (!Directory.Exists(b)) continue;
                foreach (var d in new DirectoryInfo(b).GetDirectories().OrderByDescending(x => x.LastWriteTimeUtc))
                    foreach (var n in new[] { "code-insiders", "code" })
                    {
                        var c = Path.Combine(d.FullName, "server", "bin", "remote-cli", n);
                        if (File.Exists(c) && !clis.Contains(c)) clis.Add(c);
                    }
            }
            if (clis.Count == 0) return null;
            var socks = new List<string>();
            var own = Environment.GetEnvironmentVariable("VSCODE_IPC_HOOK_CLI");
            if (!string.IsNullOrEmpty(own) && File.Exists(own)) socks.Add(own);
            var run = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
            if (!string.IsNullOrEmpty(run) && Directory.Exists(run))
                socks.AddRange(new DirectoryInfo(run).GetFiles("vscode-ipc-*.sock").OrderByDescending(f => f.LastWriteTimeUtc)
                               .Select(f => f.FullName).Where(f => !socks.Contains(f)).Take(3));
            foreach (var sock in socks)
            {
                var psi = new ProcessStartInfo(clis[0]) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
                psi.ArgumentList.Add("-r"); psi.ArgumentList.Add(file);
                psi.Environment["VSCODE_IPC_HOOK_CLI"] = sock;
                using var p = Process.Start(psi)!;
                if (!p.WaitForExit(5000)) { try { p.Kill(true); } catch { } continue; }
                if (p.ExitCode == 0) return "opened in your VS Code editor";
            }
            return null;
        }
        catch { return null; }
    }

    /// <summary>1.3.6 (owner 2026-12-09): terminal mouse reports that leaked into the box as text (a saved file once held
    /// only "5;41;43M;26;7M2;100;64M"): SGR (ESC [ &lt; b;x;y M or m, also with its ESC or &lt; lost), urxvt (ESC [ b;x;y M)
    /// and X10 (ESC [ M plus three bytes). Other text is left exactly as it is.</summary>
    static readonly System.Text.RegularExpressions.Regex MouseCodes = new(
        @"\x1b\[M[\s\S]{3}|(?:\x1b\[<?|\[<|<)?\d{0,4};\d{1,4};\d{1,4}[Mm]");
    public static string StripMouse(string text) => MouseCodes.Replace(text ?? "", "");

    /// <summary>True when Tasks runs over SSH or without a Wayland session: wl-copy has no clipboard to reach.</summary>
    public bool NoClipboard => !string.IsNullOrEmpty(_env("SSH_CONNECTION")) || !string.IsNullOrEmpty(_env("SSH_TTY"))
                               || string.IsNullOrEmpty(_env("WAYLAND_DISPLAY"));

    public const string Header = "First, read CLAUDE.md";
    public string Script => Path.Combine(root, "tools", "studio", "next_prompt.py");
    public string SaveFile => Path.Combine(stateDir, "next-prompt.txt");

    public async Task<(bool Ok, string Text)> Generate()
    {
        if (!File.Exists(Script)) return (false, "tools/studio/next_prompt.py is missing; nothing was run.");
        var (code, outp) = await proc.Run("python3", new[] { "-I", Script, "--root", root, "--state", stateDir }, root, 60);
        if (code != 0 || !outp.TrimStart().StartsWith(Header)) return (false, $"next_prompt.py exit {code}:\n{outp}");
        return (true, outp.TrimStart());
    }

    /// <summary>1.3.6: mouse codes are stripped first; text without the "First, read CLAUDE.md" line is never written,
    /// so a box emptied or filled with stray input cannot overwrite the last good prompt. The message names the full path.</summary>
    public (bool Ok, string Message) Save(string text)
    {
        var clean = StripMouse(text);
        if (!clean.Contains(Header))
            return (false, $"Not saved: the text has no \"{Header}\" line, so {SaveFile} was left as it was.");
        Directory.CreateDirectory(stateDir);
        File.WriteAllText(SaveFile, clean);
        return (true, "Saved to " + SaveFile);
    }

    /// <summary>wl-copy reads the text on stdin and keeps serving the clipboard from a child of its own, so its output
    /// is never read and only its own exit is awaited (5 s). Without wl-copy, or when it fails, the text is saved.</summary>
    public string Copy(string text)
    {
        text = StripMouse(text);
        string Saved(string why) { var (ok, m) = Save(text); return ok ? why + ", saved instead to " + SaveFile : why + ". " + m; }
        if (NoClipboard)
        {
            /* 1.4.2: over SSH, save first, then tmux (clipboard) and VS Code (the file); the old message when neither works */
            if (toTmux == null && toEditor == null) return Saved("No clipboard over SSH");
            var (sv, sm) = Save(text);
            if (!sv) return "No clipboard over SSH. " + sm;
            var done = new List<string>();
            if (toTmux?.Invoke(text) is { } t) done.Add(t);
            if (toEditor?.Invoke(SaveFile) is { } e) done.Add(e);
            if (done.Count == 0) return "No clipboard over SSH, saved instead to " + SaveFile;
            return $"Copied ({text.Length} characters): " + string.Join(", and ", done) + ". Saved to " + SaveFile + "." +
                   (done.Any(d => d.StartsWith("opened")) ? " If the clipboard is empty, press Ctrl+A then Ctrl+C in that VS Code tab." : "");
        }
        if (!File.Exists(clipboardExe)) return Saved("No clipboard tool (" + clipboardExe + ")");
        try
        {
            var psi = new ProcessStartInfo(clipboardExe)
            {
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = root,
            };
            using var p = Process.Start(psi)!;
            p.StandardInput.Write(text);
            p.StandardInput.Close();
            if (!p.WaitForExit(5000)) { try { p.Kill(true); } catch { } return Saved("The clipboard did not answer"); }
            return p.ExitCode == 0 ? "Copied to the clipboard (" + text.Length + " characters)." : Saved($"wl-copy exit {p.ExitCode}");
        }
        catch (Exception e) { return Saved("Clipboard failed (" + e.Message + ")"); }
    }
}

public enum StatusKind { Passed, Failed, Running, Warning }

/// <summary>1.3.3 (owner 2026-12-08): a Tasks color preset, 16 terminal colors only. Window background and frames,
/// text on the window (labels, buttons), panes (lists and text), the selected row, the focused button, the hotkey letter,
/// disabled text, and the four status words drawn on the pane background.</summary>
public sealed record TasksTheme(string Name, Color WindowBg, Color PaneBg, Color Text, Color PaneText, Color Frame,
                                Color SelectedFg, Color SelectedBg, Color ButtonFg, Color ButtonBg, Color Hot, Color Disabled,
                                Color Passed, Color Failed, Color Running, Color Warning, bool IsDefault = false)
{
    public static readonly IReadOnlyList<TasksTheme> Presets = new[]
    {
        /* Terminal.Gui's own Base scheme, unchanged (Tasks puts back the schemes it found at start). Its read-only text
           panes draw with Base Focus, Black on Gray. */
        new TasksTheme("Default blue", Color.Blue, Color.Blue, Color.White, Color.White, Color.White, Color.Black, Color.Gray,
                       Color.Black, Color.Gray, Color.BrightCyan, Color.DarkGray,
                       Color.BrightGreen, Color.BrightRed, Color.BrightCyan, Color.BrightYellow, IsDefault: true),
        new TasksTheme("Dark gray", Color.DarkGray, Color.Black, Color.White, Color.Gray, Color.Gray, Color.Black, Color.Gray,
                       Color.Black, Color.Gray, Color.BrightYellow, Color.Gray,
                       Color.BrightGreen, Color.BrightRed, Color.BrightCyan, Color.BrightYellow),
        new TasksTheme("Black with green", Color.Black, Color.Black, Color.BrightGreen, Color.BrightGreen, Color.Green, Color.Black, Color.Green,
                       Color.Black, Color.Green, Color.BrightYellow, Color.DarkGray,
                       Color.BrightGreen, Color.BrightRed, Color.BrightCyan, Color.BrightYellow),
        new TasksTheme("Black with amber", Color.Black, Color.Black, Color.BrightYellow, Color.BrightYellow, Color.Brown, Color.Black, Color.Brown,
                       Color.Black, Color.Brown, Color.White, Color.DarkGray,
                       Color.BrightGreen, Color.BrightRed, Color.BrightCyan, Color.BrightYellow),
        new TasksTheme("High contrast", Color.Black, Color.Black, Color.White, Color.White, Color.BrightCyan, Color.Black, Color.BrightYellow,
                       Color.Black, Color.BrightYellow, Color.BrightYellow, Color.Gray,
                       Color.BrightGreen, Color.BrightRed, Color.BrightCyan, Color.BrightYellow),
        new TasksTheme("Light", Color.White, Color.White, Color.Black, Color.Black, Color.DarkGray, Color.White, Color.Blue,
                       Color.White, Color.DarkGray, Color.Blue, Color.DarkGray,
                       Color.Green, Color.Red, Color.Blue, Color.Brown),
    };

    public static TasksTheme Default => Presets[0];

    public static TasksTheme? Find(string? name) =>
        name == null ? null : Presets.FirstOrDefault(p => string.Equals(p.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    public Color ColorOf(StatusKind k) => k switch
    { StatusKind.Passed => Passed, StatusKind.Failed => Failed, StatusKind.Running => Running, _ => Warning };

    /// <summary>Every foreground and background pair this preset draws.</summary>
    public IReadOnlyList<(string Role, Color Fg, Color Bg)> Pairs() => new[]
    {
        ("window text (labels, buttons)", Text, WindowBg), ("frames", Frame, WindowBg), ("hotkey letter", Hot, WindowBg),
        ("disabled", Disabled, WindowBg), ("pane text (lists, text panes)", PaneText, PaneBg), ("disabled in a pane", Disabled, PaneBg),
        ("selected row", SelectedFg, SelectedBg), ("focused button", ButtonFg, ButtonBg),
        ("Passed", Passed, PaneBg), ("Failed", Failed, PaneBg), ("Running", Running, PaneBg), ("warning", Warning, PaneBg),
    };

    /// <summary>The Colors page preview line: name, frame, row, selected row and the four status words, each in its pair.</summary>
    public IReadOnlyList<(string Text, Color Fg, Color Bg)> PreviewParts() => new[]
    {
        ($" {Name,-17}", Text, WindowBg), (" frame ", Frame, WindowBg), (" row ", PaneText, PaneBg), (" selected ", SelectedFg, SelectedBg),
        (" Passed ", Passed, PaneBg), (" Failed ", Failed, PaneBg), (" Running ", Running, PaneBg), (" (test not passed) ", Warning, PaneBg),
    };

    /// <summary>The four status colors differ from each other and from the pane background they are drawn on.</summary>
    public bool StatusDistinct
    {
        get
        {
            var c = new[] { Passed, Failed, Running, Warning };
            return c.Distinct().Count() == 4 && !c.Contains(PaneBg);
        }
    }

    /// <summary>Which status a list row shows, from its own words (Tests and Installs rows), or null.</summary>
    public static StatusKind? StatusOf(string row)
    {
        if (row.Contains("(test not passed)") || row.StartsWith("Stopped") || row.StartsWith("Status unknown")) return StatusKind.Warning;
        if (row.StartsWith("Failed") || row.StartsWith("FAILED") || row.StartsWith("check REFUSED") || row.StartsWith("Could not run")) return StatusKind.Failed;
        if (row.StartsWith("Running") || row.StartsWith("RUNNING")) return StatusKind.Running;
        if (row.StartsWith("Passed") || row.StartsWith("INSTALLED") || row.StartsWith("already installed") || row.StartsWith("READY")) return StatusKind.Passed;
        return null;
    }

    /// <summary>Every preset's exact pairs, for docs/theme-palettes.txt (tasks.sh --palettes).</summary>
    public static string PaletteText()
    {
        var sb = new System.Text.StringBuilder("Tasks color presets (16 terminal colors), foreground on background.\n");
        foreach (var t in Presets)
        {
            sb.Append($"\n{t.Name}{(t.IsDefault ? "  (Terminal.Gui's own Base scheme, unchanged; read-only text panes Black on Gray)" : "")}\n");
            sb.Append($"  window background {t.WindowBg}, pane background {t.PaneBg}\n");
            foreach (var (role, fg, bg) in t.Pairs()) sb.Append($"  {role,-31} {fg} on {bg}\n");
        }
        return sb.ToString();
    }
}

/// <summary>The chosen preset, one line in ~/.local/state/aethermud-tasks/theme. Missing, unreadable, oversized or
/// unknown content means Default blue; nothing here throws.</summary>
public sealed class ThemeStore(string path)
{
    public string Path => path;

    public TasksTheme Load()
    {
        try
        {
            var f = new FileInfo(path);
            if (!f.Exists || f.Length > 4096) return TasksTheme.Default;
            var first = File.ReadAllText(path).Split('\n')[0];
            return TasksTheme.Find(first) ?? TasksTheme.Default;
        }
        catch { return TasksTheme.Default; }
    }

    /// <summary>Writes the preset name (temporary file, then rename). Returns null, or why it could not save.</summary>
    public string? Save(TasksTheme t)
    {
        try
        {
            var dir = System.IO.Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, t.Name + "\n");
            File.Move(tmp, path, true);
            return null;
        }
        catch (Exception e) { return e.Message; }
    }
}

/// <summary>1.3.6: a TextView that swallows every mouse event, so a click or drag can neither move the cursor, select,
/// paste nor arrive as stray characters. Keyboard editing is unchanged.</summary>
public sealed class KeyOnlyTextView : TextView
{
    public override bool MouseEvent(MouseEvent me) => true;
    public override bool OnMouseEnter(MouseEvent me) => true;
}
