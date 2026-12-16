using System.Text;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AetherMUDStudio.Core;

namespace AetherMUDStudio.Desktop;

/// <summary>Studio 1.0.0: the Tasks page, the one testing workflow. It lists the tests Claude
/// prepared (the current batch on Fedora), each with a simple status, Run This and View Result; Run All
/// and Stop After Current at the top; the upload state (the Fedora folder, or a loud failure) and View Report at
/// the bottom. 1.8.3: every run is uploaded to test-reports/queues/ on its own; nothing is copied or exported by hand.
/// Logic lives in Core/ReadyToTest.cs (checked offline with a fake runner).</summary>
public sealed class ReadyView : UserControl
{
    readonly MainWindow _main;
    public ReadyToTest Model { get; private set; }
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(4) };
    bool _busy, _acting;
    bool _offline;                       // self-test only: a fake runner, no SSH
    DateTime _lastAutoConnect = DateTime.MinValue;
    string _listSig = "";

    // top
    public readonly Button RunAll = Big("Run All"), Stop = Big("Stop After Current"), StopNow = Big("Stop Now");
    readonly Button _refresh = Small("Refresh");
    readonly TextBlock _loadedAt = new() { Foreground = Palette.Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    // connection banner
    public readonly Border Banner = new() { Padding = new Thickness(12, 8), CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 6, 0, 0) };
    public readonly TextBlock BannerHead = new() { FontWeight = FontWeight.SemiBold, FontSize = 15, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _bannerText = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    public readonly Button Retry = Small("Retry"), Settings = Small("Connection Settings");
    // now running
    readonly Border _now = new() { Padding = new Thickness(12, 8), CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 6, 0, 0), Background = new SolidColorBrush(Color.Parse("#1D2B3A")) };
    public readonly TextBlock NowText = new() { FontSize = 15, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _nextText = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Palette.Muted };
    // list and result
    public readonly StackPanel List = new() { Spacing = 8 };
    readonly TextBlock _empty = new() { TextWrapping = TextWrapping.Wrap, Foreground = Palette.Muted };
    public readonly Border ResultPanel = new() { Padding = new Thickness(14), CornerRadius = new CornerRadius(4), BorderBrush = Palette.Divider, BorderThickness = new Thickness(1), IsVisible = false };
    public readonly TextBlock ResultVerdict = new() { FontSize = 18, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _resultTitle = new() { FontSize = 15, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _resultExplain = new() { TextWrapping = TextWrapping.Wrap };
    public readonly StackPanel ResultFailures = new() { Spacing = 6 };
    public readonly Expander Details = new() { Header = "Details", HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly TextBox _detailText = Mono();
    readonly Button _closeResult = Small("Close");
    string? _resultRun, _resultMode;
    // footer
    public readonly TextBlock ReportText = new() { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    public readonly Button ReportRetry = Small("Retry");
    public readonly Button ViewReport = Small("View Report");
    public readonly TextBlock Message = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Palette.Info };

    static string AppDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "AetherMUDStudio");

    public ReadyView(MainWindow main)
    {
        _main = main;
        // own state file: the 0.9 queue.json (queue manager) is left untouched and no longer used
        Model = new ReadyToTest(new QueueRunnerAdapter(() => _main.Remote), Path.Combine(AppDir, "ready.json"));
        Model.Queue.Client = "AetherMUD Studio " + MainWindow.StudioVersion;
        RunAll.Click += async (_, _) => await RunPlan(null);
        Stop.Click += (_, _) => { AetherMUDStudio.Core.StudioLog.Info("Tasks: Stop After Current"); Say(Model.StopAfterCurrent()); Render(); };
        StopNow.Click += async (_, _) => await StopNowPressed();
        _refresh.Click += async (_, _) => await RefreshNow(true);
        Retry.Click += async (_, _) => await Reconnect();
        Settings.Click += async (_, _) => await _main.ShowConnectionSettings();
        ReportRetry.Click += async (_, _) => { Model.RetryReports(); Say("Saving the report again. No test is rerun."); await TickNow(); };
        ViewReport.Click += async (_, _) => await OpenReport();
        _closeResult.Click += (_, _) => { ResultPanel.IsVisible = false; _resultRun = null; };
        Details.Expanded += async (_, _) => await LoadRawLog();
        _timer.Tick += async (_, _) => await TickNow();
        _timer.Start();
        Content = Layout();
        Render();
    }

    // ------------------------------------------------------------------ layout
    static Button Big(string t) => new() { Content = t, Padding = new Thickness(16, 7), FontSize = 15, Margin = new Thickness(0, 0, 8, 0) };
    static Button Small(string t) => new() { Content = t, Padding = new Thickness(10, 4), Margin = new Thickness(0, 0, 6, 0) };
    static TextBox Mono() => new()
    {
        IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 360,
        FontFamily = new FontFamily("Consolas, Cascadia Mono, DejaVu Sans Mono, monospace"), FontSize = 12,
    };
    static StackPanel Row(params Control[] c) { var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 0 }; foreach (var x in c) p.Children.Add(x); return p; }

    Control Layout()
    {
        var title = new TextBlock { Text = "Tasks", FontSize = 22, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center };
        var top = new WrapPanel { Orientation = Orientation.Horizontal };
        top.Children.Add(title); top.Children.Add(RunAll); top.Children.Add(Stop); top.Children.Add(StopNow);
        top.Children.Add(Row(_refresh, _loadedAt));
        foreach (var c in top.Children) c.Margin = new Thickness(c.Margin.Left, 2, c.Margin.Right, 2);

        var bannerBody = new StackPanel { Spacing = 4 };
        bannerBody.Children.Add(BannerHead); bannerBody.Children.Add(_bannerText); bannerBody.Children.Add(Row(Retry, Settings));
        Banner.Child = bannerBody;
        var nowBody = new StackPanel { Spacing = 2 }; nowBody.Children.Add(NowText); nowBody.Children.Add(_nextText);
        _now.Child = nowBody;

        var head = new StackPanel { Margin = new Thickness(16, 12, 16, 6) };
        head.Children.Add(top); head.Children.Add(Banner); head.Children.Add(_now);

        var resHead = new DockPanel();
        var resButtons = Row(_closeResult);
        DockPanel.SetDock(resButtons, Dock.Right); resHead.Children.Add(resButtons); resHead.Children.Add(_resultTitle);
        Details.Content = _detailText;
        var res = new StackPanel { Spacing = 6 };
        res.Children.Add(resHead); res.Children.Add(ResultVerdict); res.Children.Add(_resultExplain); res.Children.Add(ResultFailures); res.Children.Add(Details);
        ResultPanel.Child = res;

        var middle = new StackPanel { Spacing = 10, Margin = new Thickness(16, 4, 16, 12) };
        middle.Children.Add(_empty); middle.Children.Add(List); middle.Children.Add(ResultPanel);
        var scroll = new ScrollViewer { Content = middle, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };

        var reportRow = new DockPanel();
        var reportButtons = Row(ViewReport);
        DockPanel.SetDock(reportButtons, Dock.Right); reportRow.Children.Add(reportButtons);
        reportRow.Children.Add(Row(ReportText, new Border { Width = 8 }, ReportRetry));
        var foot = new StackPanel { Spacing = 4, Margin = new Thickness(16, 8, 16, 10) };
        foot.Children.Add(reportRow); foot.Children.Add(Message);
        var footBorder = new Border { Child = foot, BorderBrush = Palette.Divider, BorderThickness = new Thickness(0, 1, 0, 0) };

        var root = new DockPanel();
        DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);
        DockPanel.SetDock(footBorder, Dock.Bottom); root.Children.Add(footBorder);
        root.Children.Add(scroll);
        return root;
    }

    // ------------------------------------------------------------------ connection and refresh
    /// <summary>Called by the window after a successful connection.</summary>
    public async Task OnConnected() => await RefreshNow(false);

    /// <summary>Called when this page is shown again while connected: re-reads the batch. Never interrupts
    /// a run and never changes what a running test uses.</summary>
    public async Task OnShown() { if (Live && !_busy) await RefreshNow(false); }

    bool Live => _offline || _main.Connected;

    async Task RefreshNow(bool said)
    {
        if (!Live) { Render(); return; }
        var err = await Model.Refresh();
        if (err != null) Say(err);
        else if (said) Say($"Refreshed at {DateTime.Now:HH:mm}.");
        Render();
    }

    async Task Reconnect()
    {
        if (_offline) { await RefreshNow(true); return; }
        Say("Connecting to Fedora...");
        Render();
        if (await _main.Connect()) { Say("Connected."); await TickNow(); }
        else Render();
    }

    async Task TickNow()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            if (Live) await Model.Tick();
            else if (!_main.Connecting && DateTime.Now - _lastAutoConnect > TimeSpan.FromSeconds(30) && _main.HasProfile)
            {
                _lastAutoConnect = DateTime.Now;          // quiet automatic retry; never starts a test
                await _main.Connect();
            }
        }
        finally { _busy = false; Render(); }
    }

    // ------------------------------------------------------------------ actions
    async Task RunPlan(string? id)
    {
        if (_acting) return;                              // a double-click is one press
        _acting = true; RunAll.IsEnabled = false;
        AetherMUDStudio.Core.StudioLog.Info(id == null ? "Tasks: Run All" : $"Tasks: Run This {id}");
        try
        {
            var plan = id == null ? Model.PlanRunAll() : Model.PlanRunThis(id);
            var approved = false;
            if (plan.NeedsApproval.Count > 0)
            {
                approved = await Confirm("A test must pass first", plan.ApprovalText(), "Run Both");
                if (!approved) { Say("Nothing was started."); return; }
            }
            Say(Model.Start(plan, approved));
            await TickNow();
        }
        finally { _acting = false; Render(); }
    }

    /// <summary>1.8.0 Stop Now: asks first, then ends the running task through the runner's cancel verb. Ticks are
    /// held while it runs so the queue is updated once, by the runner's own answer. Nothing is started.</summary>
    async Task StopNowPressed()
    {
        var cur = Model.Queue.Current;
        if (cur == null || _acting) return;
        if (!await Confirm("Stop the running task now?",
                $"{cur.Title} is stopped at once on Fedora. It will have no result and shows as Stopped. " +
                "Nothing else in this Run All starts. Run Again later starts it from the beginning.", "Stop Now"))
        { Say("Nothing was stopped."); return; }
        _acting = true; Render();
        while (_busy) await Task.Delay(200);              // let a tick in progress finish first
        _busy = true;
        AetherMUDStudio.Core.StudioLog.Info($"Tasks: Stop Now {cur.RunId}");
        try { Say(await Model.StopNow()); }
        finally { _busy = false; _acting = false; Render(); }
    }

    /// <summary>Window self-test only: answers a confirmation with yes and records its text (never set otherwise).</summary>
    public bool SelfTestAutoConfirm { get; set; }
    public string LastConfirm { get; private set; } = "";
    async Task<bool> Confirm(string title, string text, string yes)
    {
        LastConfirm = title + " | " + text + " | " + yes;
        if (SelfTestAutoConfirm) return true;
        var owner = MainWindow.DialogOwner(this, _main) as Window;
        var ok = false;
        var w = new Window { Title = title, Width = 520, SizeToContent = SizeToContent.Height, Background = Palette.Window, WindowStartupLocation = WindowStartupLocation.CenterOwner, CanResize = false };
        var yesB = new Button { Content = yes, Padding = new Thickness(14, 6), Margin = new Thickness(0, 0, 8, 0) };
        var noB = new Button { Content = "Cancel", Padding = new Thickness(14, 6) };
        yesB.Click += (_, _) => { ok = true; w.Close(); };
        noB.Click += (_, _) => w.Close();
        var p = new StackPanel { Spacing = 12, Margin = new Thickness(18) };
        p.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
        p.Children.Add(Row(yesB, noB));
        w.Content = p;
        if (owner != null) await w.ShowDialog(owner); else w.Show();
        return ok;
    }

    void Say(string m) => Message.Text = m;

    // ------------------------------------------------------------------ display
    public void Render()
    {
        var connected = Live && !Model.Disconnected;
        // banner
        if (!_offline && _main.Connecting) ShowBanner("Connecting to Fedora...", "", Palette.Info, false);
        else if (!Live) ShowBanner("Could not connect to Fedora.", _main.ConnectionError ?? "Connection settings are missing.", Palette.Error, true);
        else if (Model.Disconnected) ShowBanner("Disconnected. Test status will update when reconnected.", Model.Queue.ConnectionProblem ?? "", Palette.Warn, true);
        else if (Model.LoadError != null && !Model.Loaded) ShowBanner("Could not read the tests from Fedora.", Model.LoadError, Palette.Error, true);
        else Banner.IsVisible = false;

        // running now
        var (cur, next) = Model.NowAndNext();
        if (cur != null && !cur.Cached && connected)
        {
            var started = StartedOf(cur);
            var el = started is { } s ? DateTime.UtcNow - s : TimeSpan.Zero;
            NowText.Text = $"Running: {cur.Title}.  {(int)el.TotalMinutes}:{el.Seconds:00} elapsed" + (cur.EstimateS is { } e ? $" (usually about {Math.Max(1, (e + 30) / 60)} min)." : ".");
            _nextText.Text = next != null ? $"Next: {next.Title}." : Model.StopRequested ? "Stopping after this test." : "Nothing after this one.";
            _now.IsVisible = true;
        }
        else if (Model.Queue.Data.Running && next != null && connected)
        {
            NowText.Text = $"Starting: {next.Title}."; _nextText.Text = ""; _now.IsVisible = true;
        }
        else _now.IsVisible = false;

        // list
        var items = Model.Loaded ? Model.Items : Array.Empty<ReadyItem>();
        var sig = string.Join("|", items.Select(i => $"{i.Id}{i.Status}{i.Explanation}{i.CanRun}{i.ResultRunId}")) + connected + _acting;
        if (sig != _listSig)
        {
            _listSig = sig;
            List.Children.Clear();
            foreach (var i in items) List.Children.Add(Card(i, connected));
        }
        _empty.Text = !Model.Loaded ? (Live ? "Loading the tests Claude prepared..." : "The tests Claude prepared appear here once Studio is connected to Fedora.")
                    : items.Count == 0 ? "Nothing to test right now. New tests from Claude appear here (Refresh)." : "";
        _empty.IsVisible = _empty.Text != "";
        _loadedAt.Text = Model.LoadedAt is { } t ? $"updated {t.ToLocalTime():HH:mm}" : "";

        var plan = Model.Loaded ? Model.PlanRunAll() : new RunPlan();
        RunAll.IsEnabled = connected && Model.Loaded && !_acting && !plan.Empty;
        ToolTip.SetTip(RunAll, !connected ? "Not connected to Fedora." : plan.Empty ? "Every test already has a result." : $"Runs {plan.Run.Count} test(s) one at a time, about {Math.Max(1, (plan.EstimateS + 30) / 60)} min. Passed tests are skipped.");
        Stop.IsEnabled = Model.Running && !Model.StopRequested;
        ToolTip.SetTip(Stop, Model.Running ? "The test running now finishes; nothing more starts." : "Nothing is running.");
        StopNow.IsEnabled = connected && Model.Queue.Current?.RunId != null && !_acting;
        ToolTip.SetTip(StopNow, Model.Queue.Current?.RunId != null ? "Ends the running task now (it gets no result) and starts nothing more. Asks first." : "Nothing is running.");
        _refresh.IsEnabled = Live;

        // footer
        var (st, text) = Model.Report();
        ReportText.Text = text;
        ReportText.Foreground = st switch { ReadyToTest.ReportState.Saved => Palette.Ok, ReadyToTest.ReportState.Failed => Palette.Error, ReadyToTest.ReportState.Saving => Palette.Info, _ => Palette.Muted };
        ReportRetry.IsVisible = st == ReadyToTest.ReportState.Failed;
        ReportRetry.IsEnabled = connected;
        ViewReport.IsEnabled = connected && Model.BatchRuns().Count > 0;
    }

    void ShowBanner(string head, string text, IBrush color, bool buttons)
    {
        BannerHead.Text = head; BannerHead.Foreground = color;
        _bannerText.Text = text; _bannerText.IsVisible = text != "";
        Retry.IsVisible = Settings.IsVisible = buttons;
        Banner.Background = new SolidColorBrush(Color.Parse("#2A2525"));
        Banner.IsVisible = true;
    }

    static DateTime? StartedOf(QueueItem it)
    {
        try
        {
            if (it.LastStatus != null && JsonNode.Parse(it.LastStatus) is { } j &&
                DateTime.TryParse(TestQueue.S(j, "started"), null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var s)) return s;
        }
        catch { }
        return it.StartAttemptAt;
    }

    public static IBrush StatusBrush(ReadyStatus s) => s switch
    {
        ReadyStatus.Passed => Palette.Ok, ReadyStatus.Failed => Palette.Error, ReadyStatus.CouldNotRun => Palette.Warn,
        ReadyStatus.Running => Palette.Info, ReadyStatus.Stopped => Palette.Warn, _ => Palette.Muted,
    };

    Control Card(ReadyItem i, bool connected)
    {
        var name = new TextBlock { Text = i.Name, FontSize = 16, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var status = new TextBlock { Text = i.StatusWord, FontSize = 15, FontWeight = FontWeight.Bold, Foreground = StatusBrush(i.Status), Margin = new Thickness(12, 0, 0, 0), Tag = "status" };
        var top = new DockPanel(); DockPanel.SetDock(status, Dock.Right); top.Children.Add(status); top.Children.Add(name);
        var body = new StackPanel { Spacing = 3 };
        body.Children.Add(top);
        if (i.Summary != "") body.Children.Add(new TextBlock { Text = i.Summary, TextWrapping = TextWrapping.Wrap });
        if (i.Explanation != "") body.Children.Add(new TextBlock { Text = i.Explanation, TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Palette.Muted });
        body.Children.Add(new TextBlock { Text = i.TimeLine, TextWrapping = TextWrapping.Wrap, FontSize = 12, Tag = "time",
            Foreground = i.Req.LongRun || i.Req.Manual ? Palette.Warn : Palette.Muted, FontWeight = i.Req.LongRun ? FontWeight.SemiBold : FontWeight.Normal });
        var run = new Button { Content = i.RunLabel, Padding = new Thickness(12, 4), Margin = new Thickness(0, 4, 8, 0), Tag = "run" };
        run.IsEnabled = connected && i.CanRun && !_acting;
        ToolTip.SetTip(run, !connected ? "Not connected to Fedora." : i.CanRun ? "Starts this test now (after the one running, if any)." : i.Explanation);
        run.IsVisible = !i.Queued && i.Status is not (ReadyStatus.Passed or ReadyStatus.Running or ReadyStatus.Unknown);
        var id = i.Id;
        run.Click += async (_, _) => await RunPlan(id);
        var view = new Button { Content = "View Result", Padding = new Thickness(12, 4), Margin = new Thickness(0, 4, 8, 0), Tag = "view" };
        view.IsVisible = i.ResultRunId != null && i.Status is ReadyStatus.Passed or ReadyStatus.Failed or ReadyStatus.CouldNotRun or ReadyStatus.Stopped;
        view.Click += async (_, _) => await ShowResult(i);
        body.Children.Add(Row(run, view));
        return new Border
        {
            Child = body, Padding = new Thickness(14, 10), CornerRadius = new CornerRadius(4), Tag = i.Id,
            Background = new SolidColorBrush(Color.Parse("#252526")), BorderBrush = Palette.Divider, BorderThickness = new Thickness(1),
        };
    }

    // ------------------------------------------------------------------ result
    public async Task ShowResult(ReadyItem i)
    {
        if (i.ResultRunId == null) return;
        _resultRun = i.ResultRunId;
        _resultTitle.Text = "Result: " + i.Name;
        ResultVerdict.Text = i.StatusWord; ResultVerdict.Foreground = StatusBrush(i.Status);
        _resultExplain.Text = "Loading the result...";
        ResultFailures.Children.Clear(); _detailText.Text = ""; Details.IsExpanded = false;
        ResultPanel.IsVisible = true;
        var r = await Model.Queue.StatusOf(i.ResultRunId);
        if (r == null) { _resultExplain.Text = i.Explanation + " (The full result needs the connection to Fedora.)"; return; }
        FillResult(i, r);
        ResultPanel.BringIntoView();
    }

    void FillResult(ReadyItem i, JsonNode j)
    {
        var lines = new List<string>(); var cmpLines = new List<string>(); var all = new StringBuilder();
        _resultMode = null;
        foreach (var m in j["modes"] as JsonArray ?? new JsonArray())
        {
            var mode = TestQueue.S(m, "mode");
            var cmp = mode is "unpatched" or "baseline";
            var counts = $"{TestQueue.S(m, "passed")} of {TestQueue.S(m, "expected")} checks passed";
            if (cmp) cmpLines.Add($"Comparison with the old code ({mode}): {counts}. This never decides the result.");
            else
            {
                _resultMode ??= mode;
                lines.Add(TestQueue.S(m, "status") is "setup_failure" or "timeout"
                    ? $"The test did not finish ({TestQueue.S(m, "status").Replace('_', ' ')}): {TestQueue.S(m, "note")}. This is not a pass or a fail."
                    : $"{counts}.");
            }
            all.AppendLine($"{(cmp ? "Comparison" : "Test")} mode {mode}: {TestQueue.S(m, "status")}, {counts}");
            foreach (var x in m!["results"] as JsonArray ?? new JsonArray())
            {
                var ok = TestQueue.S(x, "passed") == "true";
                all.AppendLine($"  {(ok ? "PASS" : cmp ? "comparison fail" : "FAIL")}  {TestQueue.S(x, "name")}");
                if (!ok && !cmp) ResultFailures.Children.Add(FailureBlock(mode, TestQueue.S(x, "name"), DetailOf(x)));
            }
        }
        _resultExplain.Text = lines.Count + cmpLines.Count > 0 ? string.Join("\n", lines.Concat(cmpLines)) : i.Explanation;
        all.AppendLine().AppendLine($"Run {TestQueue.S(j, "run_id")}, started {TestQueue.S(j, "started")}, {TestQueue.S(j, "elapsed_s")} s.");
        _detailText.Text = all.ToString() + "\nRaw log: loading when Details is opened.";
    }

    /// <summary>1.8.0: the check's detail as plain lines. The runner (2026-11-29) sends detail_text, the harness's
    /// Python repr laid out one item per line; an older runner sends only detail, split at " | ".</summary>
    static string DetailOf(JsonNode? x)
    {
        var t = TestQueue.S(x, "detail_text");
        if (t == "") t = TestQueue.S(x, "detail").Replace(" | ", "\n");
        return Redactor.Redact(t.Replace("\r", ""), new());
    }

    /// <summary>1.8.0 result window: one failure per block. The heading names the mode and the check; the body is a
    /// read-only monospace text box (select any part, Ctrl+C) and Copy copies exactly the block's text.</summary>
    public Border FailureBlock(string mode, string name, string detail)
    {
        var text = $"FAIL [{mode}] {name}\n\n{detail}".TrimEnd() + "\n";
        var head = new SelectableTextBlock { Text = $"FAIL [{mode}] {name}", Foreground = Palette.Error, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var body = new TextBox
        {
            Text = detail, IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 12, Tag = "failure-detail",
            FontFamily = new FontFamily("Consolas, Cascadia Mono, DejaVu Sans Mono, monospace"), Background = new SolidColorBrush(Color.Parse("#1E1E1E")),
        };
        var copy = new Button { Content = "Copy", Padding = new Thickness(10, 3), Tag = "copy-failure" };
        copy.Click += async (_, _) => { await CopyText(text); Say("Copied this failure exactly as shown."); };
        var top = new DockPanel(); DockPanel.SetDock(copy, Dock.Right); top.Children.Add(copy); top.Children.Add(head);
        var p = new StackPanel { Spacing = 4 }; p.Children.Add(top); p.Children.Add(body);
        return new Border { Child = p, Padding = new Thickness(10, 8), BorderBrush = Palette.Divider, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Tag = text };
    }

    public string LastCopied { get; private set; } = "";
    async Task CopyText(string s)
    {
        LastCopied = s;
        var cb = MainWindow.DialogOwner(this, _main)?.Clipboard;
        if (cb != null) await cb.SetTextAsync(s);
    }

    async Task LoadRawLog()
    {
        if (_resultRun == null || _offline || !_main.Connected) return;
        var mode = _resultMode ?? "candidate";
        var t = await _main.Remote.Log(_resultRun, mode);
        var head = (_detailText.Text ?? "").Split("\nRaw log:")[0];
        _detailText.Text = head + "\nRaw log (" + mode + "):\n" + (t.ExitCode == 0 ? Redactor.Redact(t.Stdout, new()) : "could not be loaded: " + t.Message);
    }

    // ------------------------------------------------------------------ reports
    async Task OpenReport()
    {
        var r = await _main.Remote.LatestReport();
        var j = r.Json();
        if (j == null || TestQueue.S(j, "state") != "saved") { Say("No saved report yet: " + (j != null ? TestQueue.S(j, "detail") : r.Message)); return; }
        await _main.ShowText("Report saved to Fedora", TestQueue.S(j, "path"), TestQueue.S(j, "text"));
    }

    // ------------------------------------------------------------------ self-test support (offline)
    /// <summary>--selftest-shell only: replace the runner with a fake (no SSH) and a disposable state file.</summary>
    public void UseOfflineRunner(IQueueRunner fake, string stateFile)
    {
        _offline = true;
        Model = new ReadyToTest(fake, stateFile);
        _listSig = "";
    }
    public Task SelfTestTick() => TickNow();
    public Task SelfTestRefresh() => RefreshNow(false);
}
