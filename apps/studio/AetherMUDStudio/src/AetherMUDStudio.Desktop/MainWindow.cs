using System.Diagnostics;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AetherMUDStudio.Core;

namespace AetherMUDStudio.Desktop;

/// <summary>The main window. 1.0.0: three tabs (Tasks, Area Editor, Advanced), see MainWindow.Shell.cs.
/// The single-suite page built here (suites, run/cancel, results, raw output, history) lives under Advanced.</summary>
public sealed partial class MainWindow : Window
{
    readonly ConnectionProfile _profile = ConnectionProfile.Load();
    readonly TextBox _host = new(), _user = new(), _port = new(), _dir = new(), _lib = new(), _driver = new(), _config = new();
    readonly Button _check = Btn("Check Connection"), _run = Btn("Run Selected Test"), _cancel = Btn("Cancel"),
                    _refresh = Btn("Refresh History"), _loadRaw = Btn("Load Raw Output");
    readonly TextBlock _conn = new() { TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _state = new() { FontSize = 20, FontWeight = FontWeight.Bold };
    readonly TextBlock _stateDetail = new() { TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _elapsed = new() { FontSize = 16 };
    /// <summary>Package version shown in the title bar (from the project's Version).</summary>
    /// <summary>1.8.2: the window that owns a dialog, file picker or clipboard for a page's control. A page that is not
    /// on screen has no TopLevel of its own, so the main window is used.</summary>
    public static TopLevel? DialogOwner(Control c, MainWindow? main) => TopLevel.GetTopLevel(c) ?? main;

    public static string StudioVersion => typeof(MainWindow).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "";
    readonly TextBlock _runInfo = new() { TextWrapping = TextWrapping.Wrap, Foreground = Palette.Muted };
    readonly ListBox _suites = new() { MinHeight = 60 };
    readonly ListBox _history = new();
    readonly ListBox _results = new();
    readonly TextBox _detail = Mono(true);
    readonly TextBox _raw = Mono(true);
    readonly ComboBox _rawMode = new() { MinWidth = 120 };
    readonly Expander _rawExpander = new() { Header = "Raw output (stdout and stderr of the test run)", HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly Expander _connExpander = new() { Header = "Connection settings", HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly ColumnDefinition _testsLeft = new(new GridLength(AetherMUDStudio.Core.LayoutSettings.DefTestsLeft));
    string? _testsProblem;      // last error shown on the Tests page, for the status band

    public RemoteRunner Remote => new(_profile);
    /// <summary>1.6.0: the rank the Fedora channel returned. Null until a one-time code is redeemed. The token stays in memory.</summary>
    public StaffSession? Staff { get; set; }
    /// <summary>The window self-test replaces this. Production calls staff.sh.</summary>
    public Func<string, string, Task<RemoteResult>>? StaffTransport { get; set; }
    public Task<RemoteResult> CallStaff(string verb, string json) =>
        StaffTransport != null ? StaffTransport(verb, json) : Remote.Staff(verb, json);
    public void NoteStaff() { StaffPage?.Refresh(); FilesPage?.Refresh(); HelpPage?.Refresh(); EditorPage?.Refresh(); Authoring?.RefreshAccess(); RefreshMenu(); RefreshStaffTab(); }
    /// <summary>1.8.6: staff login is the Staff tab. No second window.</summary>
    public Task ShowStaff()
    {
        ShowSection(Section.Staff);
        StaffPage?.FocusCode();
        return Task.CompletedTask;
    }
    public bool Connected => _connected;
    Control? _testsPage;
    /// <summary>0.8.0: the sandbox area editor, under Advanced.</summary>
    public SandboxEditorView? Sandbox { get; private set; }
    /// <summary>1.1.0: the Area Editor page (grid authoring, Export to Fedora into /domains/review, Test This Area).</summary>
    public AreaAuthoringView? Authoring { get; private set; }
    public static string DraftFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments, Environment.SpecialFolderOption.Create), "AetherMUDStudio", "areas");
    JsonNode? _report;          // report shown on the right
    string? _activeRun;         // run started from this window and still running
    DispatcherTimer? _poll;
    DateTime _pollStarted;
    bool _connected;

    public MainWindow()
    {
        Title = "AetherMUD Studio " + StudioVersion;
        Background = Palette.Window;
        Width = 1250; Height = 820; MinWidth = 900; MinHeight = 600;     // replaced by the restored placement below
        FontSize = 14;
        _host.Text = _profile.Host; _user.Text = _profile.User; _port.Text = _profile.Port.ToString(); _dir.Text = _profile.ProjectDir;
        _lib.Text = _profile.LibDir; _driver.Text = _profile.DriverPath; _config.Text = _profile.ConfigPath;
        _host.Watermark = "Fedora machine host name or IP";
        AetherMUDStudio.Core.Redactor.Endpoint = _profile.Host;     // 1.0.1: derived text never carries the endpoint

        _check.Click += async (_, _) => await CheckConnection();
        _run.Click += async (_, _) => await RunSelected();
        _cancel.Click += async (_, _) => await CancelRun();
        _refresh.Click += async (_, _) => await LoadHistory();
        _loadRaw.Click += async (_, _) => await LoadRaw();
        _history.SelectionChanged += async (_, _) => await HistorySelected();
        _results.SelectionChanged += (_, _) => ResultSelected();
        _rawExpander.Expanded += async (_, _) => { if (string.IsNullOrEmpty(_raw.Text)) await LoadRaw(); };
        // 0.5.0: suite and history entries wrap instead of being cut off; the full text is also a tooltip.
        _suites.ItemTemplate = _history.ItemTemplate = new FuncDataTemplate<object>((o, _) =>
        {
            var t = new TextBlock { Text = o?.ToString() ?? "", TextWrapping = TextWrapping.Wrap };
            ToolTip.SetTip(t, o?.ToString());
            return t;
        });

        _testsPage = Layout();
        Sandbox = new SandboxEditorView(this);
        Authoring = new AreaAuthoringView(this, () => new SshReviewRemote(() => Remote), () => new QueueRunnerAdapter(() => Remote), DraftFolder);
        Authoring.AllowCreation = () => Staff?.AllowsCreation == true;
        BuildShell();
        SetState("Not connected", "Studio connects by itself on Tasks. Connection settings are below.", Palette.Muted);
        UpdateButtons();
    }

    // ------------------------------------------------------------------ layout
    Control Layout()
    {
        var conn = new StackPanel { Spacing = 6 };
        conn.Children.Add(Labeled("Host", MaskedHost(_host, out var hideHost)));
        _connExpander.Collapsed += (_, _) => hideHost();          // 1.0.1: hidden again when the settings close
        conn.Children.Add(Labeled("SSH user", _user));
        conn.Children.Add(Labeled("SSH port", _port));
        conn.Children.Add(Labeled("Project directory (on Fedora)", _dir));
        conn.Children.Add(Labeled("Library directory (on Fedora)", _lib));
        conn.Children.Add(Labeled("Driver file (on Fedora)", _driver));
        conn.Children.Add(Labeled("Driver config file (on Fedora)", _config));
        conn.Children.Add(_check);
        conn.Children.Add(_conn);
        conn.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Foreground = Palette.Muted, FontSize = 12,
            Text = "Uses your existing SSH key and known_hosts through the Windows OpenSSH client. " +
                   "No passwords are stored; unknown or changed host keys are refused."
        });
        _connExpander.Content = conn;
        var connBox = new StackPanel { Spacing = 4 };
        connBox.Children.Add(Header("Connection to the Fedora development machine"));
        connBox.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Palette.Muted, FontSize = 12,
            Text = "The same settings as Connection Settings on Tasks." });
        connBox.Children.Add(_connExpander);

        var suites = new StackPanel { Spacing = 6 };
        suites.Children.Add(Header("Test suites"));
        suites.Children.Add(_suites);
        var runRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        runRow.Children.Add(_run); runRow.Children.Add(_cancel);
        suites.Children.Add(runRow);

        var histHeader = new DockPanel();
        DockPanel.SetDock(_refresh, Dock.Right);
        histHeader.Children.Add(_refresh);
        histHeader.Children.Add(Header("Report history (newest first)"));

        var left = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*"), Margin = new Thickness(12) };
        AddRow(left, connBox, 0); AddRow(left, Spacer(suites), 1); AddRow(left, Spacer(histHeader), 2);
        AddRow(left, _history, 3);

        // right: state, results (with detail), raw output
        var stateBox = new StackPanel { Spacing = 4 };
        var stateRow = new DockPanel();
        DockPanel.SetDock(_elapsed, Dock.Right);
        stateRow.Children.Add(_elapsed); stateRow.Children.Add(_state);
        stateBox.Children.Add(stateRow);
        stateBox.Children.Add(_stateDetail);
        stateBox.Children.Add(_runInfo);

        var resultsPane = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto,120") };
        AddRow(resultsPane, Header("Assertions (select one to see its detail)"), 0);
        AddRow(resultsPane, _results, 1);
        AddRow(resultsPane, new TextBlock { Text = "Detail", FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 2) }, 2);
        AddRow(resultsPane, _detail, 3);

        var rawTop = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        rawTop.Children.Add(new TextBlock { Text = "Mode:", VerticalAlignment = VerticalAlignment.Center });
        rawTop.Children.Add(_rawMode); rawTop.Children.Add(_loadRaw);
        var rawPane = new DockPanel { Height = 260 };
        DockPanel.SetDock(rawTop, Dock.Top);
        rawPane.Children.Add(rawTop); rawPane.Children.Add(_raw);
        _rawExpander.Content = rawPane;

        var right = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Margin = new Thickness(12) };
        AddRow(right, stateBox, 0);
        AddRow(right, Spacer(resultsPane), 1);
        AddRow(right, _rawExpander, 2);

        var root = new Grid();
        root.ColumnDefinitions.Add(_testsLeft); root.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(6))); root.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        root.Children.Add(new ScrollViewer { Content = left });
        var split = new GridSplitter { Background = Palette.Divider, ResizeDirection = GridResizeDirection.Columns };
        Grid.SetColumn(split, 1); root.Children.Add(split);
        Grid.SetColumn(right, 2); root.Children.Add(right);
        return root;
    }

    static Button Btn(string t) => new() { Content = t, Padding = new Thickness(14, 6) };
    static TextBox Mono(bool ro) => new()
    {
        IsReadOnly = ro, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
        FontFamily = new FontFamily("Consolas, Cascadia Mono, DejaVu Sans Mono, monospace"), FontSize = 13
    };
    static TextBlock Header(string t) => new() { Text = t, TextWrapping = TextWrapping.Wrap, FontSize = 16, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 4, 0, 2) };
    static Control Spacer(Control c) { c.Margin = new Thickness(0, 14, 0, 0); return c; }
    static void AddRow(Grid g, Control c, int r) { Grid.SetRow(c, r); g.Children.Add(c); }
    /// <summary>1.0.1: the Host field is masked by default; "Show address" reveals it locally until the
    /// returned action hides it again (when the settings close). The saved value is never changed.
    /// 1.8.4 (owner rule, shared by Connection Settings, the Advanced settings and the Client tab): only an
    /// address is masked (EndpointPrivacy.ShouldMask: an IP literal, or digits and dots while one is typed);
    /// a host name such as aethermud.com is shown as typed and the button is hidden. Re-evaluated as the text
    /// changes. Pressing Show address toggles; nothing is saved by showing.</summary>
    internal static Control MaskedHost(TextBox box, out Action hide)
    {
        var show = new Button { Content = "Show address", Tag = "reveal", Padding = new Thickness(10, 3), Margin = new Thickness(8, 0, 0, 0) };
        void Apply()
        {
            var mask = AetherMUDStudio.Core.EndpointPrivacy.ShouldMask(box.Text);
            box.PasswordChar = mask ? '\u25CF' : default;
            if (!mask) { box.RevealPassword = false; show.Content = "Show address"; }
            show.IsVisible = mask;
        }
        show.Click += (_, _) => { box.RevealPassword = !box.RevealPassword; show.Content = box.RevealPassword ? "Hide address" : "Show address"; };
        box.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) Apply(); };
        Apply();
        hide = () => { box.RevealPassword = false; show.Content = "Show address"; };
        var d = new DockPanel();
        DockPanel.SetDock(show, Dock.Right);
        d.Children.Add(show); d.Children.Add(box);
        return d;
    }

    static Control Labeled(string label, Control c)
    {
        var p = new StackPanel { Spacing = 2 };
        p.Children.Add(new TextBlock { Text = label, FontSize = 12 });
        p.Children.Add(c);
        return p;
    }

    // ------------------------------------------------------------------ state
    void SetState(string state, string detail, IBrush color)
    {
        _state.Text = state; _state.Foreground = color; _stateDetail.Text = detail;
        _testsProblem = color == Palette.Error || state.StartsWith("Connection lost") || state.StartsWith("Connection settings incomplete")
            ? $"{state}: {detail}" : null;
    }

    void UpdateButtons()
    {
        _run.IsEnabled = _connected && _activeRun == null && _suites.SelectedItem != null;
        _cancel.IsEnabled = _activeRun != null;
        _refresh.IsEnabled = _connected;
        _loadRaw.IsEnabled = _report != null;
        _check.IsEnabled = _activeRun == null;
    }

    bool ReadProfile()
    {
        var targetChanged = _profile.Host != (_host.Text ?? "").Trim() ||
            _profile.User != (_user.Text ?? "").Trim() || _profile.ProjectDir != (_dir.Text ?? "").Trim() ||
            _profile.LibDir != (_lib.Text ?? "").Trim() || _profile.DriverPath != (_driver.Text ?? "").Trim() ||
            _profile.ConfigPath != (_config.Text ?? "").Trim() ||
            _profile.Port.ToString() != (_port.Text ?? "").Trim();
        if (targetChanged)
        {
            _connected = false;
            Staff = null;
            NoteStaff();
        }
        _profile.Host = (_host.Text ?? "").Trim();
        _profile.User = (_user.Text ?? "").Trim();
        _profile.ProjectDir = (_dir.Text ?? "").Trim();
        _profile.LibDir = (_lib.Text ?? "").Trim();
        _profile.DriverPath = (_driver.Text ?? "").Trim();
        _profile.ConfigPath = (_config.Text ?? "").Trim();
        _profile.Port = int.TryParse((_port.Text ?? "").Trim(), out var p) ? p : 0;
        AetherMUDStudio.Core.Redactor.Endpoint = _profile.Host;
        var bad = _profile.Validate();
        if (bad != null) { SetState("Connection settings incomplete", bad, Palette.Warn); ConnectionError = "Connection settings are incomplete: " + bad; _connExpander.IsExpanded = true; return false; }
        _profile.Save();
        return true;
    }

    // ------------------------------------------------------------------ actions
    async Task CheckConnection()
    {
        if (!ReadProfile()) return;
        _connected = false; UpdateButtons();
        SetState("Connecting...", $"SSH as {_profile.User} to {AetherMUDStudio.Core.EndpointPrivacy.Name(_profile.Host)}", Palette.Info);
        _conn.Text = "";
        var validation = await Remote.ValidatePaths();
        if (!validation.Ok || validation.Json()?["ok"]?.GetValue<bool>() != true)
        {
            var detail = validation.Json()?["error"]?.ToString();
            var why = !string.IsNullOrEmpty(detail) ? detail : !string.IsNullOrEmpty(validation.Message) ? validation.Message : validation.Stderr.Trim();
            SetState("Connection failed", "Remote path validation failed: " + why, Palette.Error);
            ConnectionError = "Remote path validation failed: " + why;
            _conn.Text = "Not connected."; _conn.Foreground = Palette.Error;
            return;
        }
        var r = await Remote.Suites();
        if (!r.Ok || r.Json() is not JsonArray arr)
        {
            var why = r.Failure == RemoteFailure.Remote || r.Failure == RemoteFailure.None
                ? "Connected, but the test runner did not answer. Is the project directory right? " + (r.Message.Length > 0 ? r.Message : r.Stderr.Trim())
                : r.Message;
            SetState(r.Failure == RemoteFailure.HostKey ? "Host key problem" : "Connection failed", why, Palette.Error);
            ConnectionError = (r.Failure == RemoteFailure.HostKey ? "Host key problem: " : "") + why;
            _conn.Text = "Not connected."; _conn.Foreground = Palette.Error;
            return;
        }
        _connected = true; ConnectionError = null;
        if (Authoring != null) _ = Authoring.OnShown();          // 1.8.1: list every domain and area once connected
        _conn.Text = $"{AetherMUDStudio.Core.EndpointPrivacy.Connected(_profile.Host)} as {_profile.User} (host key verified by your known_hosts). Runner found in {_profile.ProjectDir}.";
        _conn.Foreground = Palette.Ok;
        _suites.ItemsSource = arr.Select(s => new SuiteItem(Str(s, "id"), Str(s, "title"), Str(s, "candidate"))).ToList();
        _suites.SelectedIndex = 0;
        SetState("Connected", "Select a suite and press Run Selected Test, or use the Run List.", Palette.Ok);
        UpdateButtons();
        await LoadHistory();
        if (Ready != null) await Ready.OnConnected();
    }

    async Task RunSelected()
    {
        if (_suites.SelectedItem is not SuiteItem s) return;
        SetState("Starting...", "Asking the Fedora runner to start " + s.Id, Palette.Info);
        _run.IsEnabled = false;
        var r = await Remote.Start(s.Id);
        var j = r.Json();
        var id = j == null ? "" : Str(j, "run_id");
        if (!r.Ok || id == "")
        {
            SetState("Could not start", j != null && Str(j, "error") != "" ? Str(j, "error") : r.Message, Palette.Error);
            UpdateButtons(); return;
        }
        _activeRun = id;
        _raw.Text = "";
        UpdateButtons();
        StartPolling(id);
    }

    /// <summary>Called by the sandbox editor (Advanced): start a suite and show its report on the Tests tab.</summary>
    public async Task StartSuiteFromEditor(string suite)
    {
        ShowAdvancedTests();
        if (_activeRun != null) { SetState("A run is already in progress", "Wait for it to finish (or cancel it), then press Check again.", Palette.Warn); return; }
        if (_suites.ItemsSource is IEnumerable<SuiteItem> items && items.FirstOrDefault(i => i.Id == suite) is { } item)
            _suites.SelectedItem = item;
        else { SetState("Suite not available", $"The Fedora runner does not list '{suite}'. Update tools/testsuite/run_suite.py there.", Palette.Error); return; }
        await RunSelected();
    }

    void StartPolling(string id)
    {
        _poll?.Stop();
        _pollStarted = DateTime.Now;
        _poll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _poll.Tick += async (_, _) => await PollOnce(id);
        _poll.Start();
        _ = PollOnce(id);
    }

    bool _polling;
    async Task PollOnce(string id)
    {
        if (_polling) return;
        _polling = true;
        try
        {
            var r = await Remote.Status(id);
            var j = r.Json();
            if (!r.Ok || j == null)
            {
                SetState("Connection lost (run continues on Fedora)",
                    r.Message + " The run keeps going on Fedora and is bounded by its time limit; it will appear in the history.", Palette.Warn);
                return;
            }
            ShowReport(j);
            if (Str(j, "status") != "running")
            {
                _poll?.Stop(); _activeRun = null; UpdateButtons();
                await LoadHistory();
            }
        }
        finally { _polling = false; }
    }

    async Task CancelRun()
    {
        var id = _activeRun;      // the poll timer may clear _activeRun while we wait
        if (id == null) return;
        SetState("Cancelling...", "Stopping only this run's own processes on Fedora.", Palette.Warn);
        _cancel.IsEnabled = false;
        var r = await Remote.Cancel(id);
        if (!r.Ok) SetState("Cancel failed", r.Message, Palette.Error);
        await PollOnce(id);
    }

    internal async Task LoadHistory()
    {
        if (!_connected) return;
        var suite = (_suites.SelectedItem as SuiteItem)?.Id ?? "testarea";
        var r = await Remote.List(suite);
        if (r.Json() is not JsonArray arr) return;
        _suppressHistory = true;
        _history.ItemsSource = arr.Select(x => new HistoryItem(x!)).ToList();
        _suppressHistory = false;
    }

    bool _suppressHistory;
    async Task HistorySelected()
    {
        if (_suppressHistory || _history.SelectedItem is not HistoryItem h) return;
        var r = await Remote.Status(h.RunId);
        if (r.Json() is { } j && Str(j, "run_id") != "")
        {
            _raw.Text = "";
            ShowReport(j);
            if (Str(j, "status") == "running" && _activeRun == null) { _activeRun = h.RunId; UpdateButtons(); StartPolling(h.RunId); }
        }
    }

    void ShowReport(JsonNode j)
    {
        _report = j;
        var status = Str(j, "status");
        var (label, color) = status switch
        {
            "running" => ("RUNNING", (IBrush)Palette.Info),
            "success" => ("COMPLETED: all assertions passed", Palette.Ok),
            "assertion_failure" => ("FAILED: assertions failed", Palette.Error),
            "setup_failure" => ("FAILED: setup or incomplete run", Palette.Error),
            "timeout" => ("FAILED: timed out", Palette.Error),
            "cancelled" => ("CANCELLED", Palette.Warn),
            _ => (status.ToUpperInvariant(), Palette.Muted),
        };
        var modes = j["modes"] as JsonArray ?? new JsonArray();
        var lines = new List<string>();
        foreach (var m in modes)
            lines.Add($"{Str(m, "mode")}: {Str(m, "status")}, {Int(m, "passed")}/{Int(m, "expected")} passed, {Int(m, "failed")} failed" +
                      (Str(m, "note") != "" ? " - " + Str(m, "note") : ""));
        var detail = Str(j, "status_detail");
        // 0.5.0: the runner's live state (phase, last output, last event) shown without opening Raw output.
        var live = j["live"];
        if (live != null && status == "running")
            lines.Add($"Mode {Str(live, "mode")}, phase {Str(live, "phase")} (from the harness output); last output {Str(live, "quiet_s")} s ago" +
                      (Str(live, "worker_alive") == "true" ? "; runner reports active" : "; runner worker not running") +
                      $"\nLast event: {Str(live, "last_event")}");
        SetState(label, string.Join("\n", lines) + (detail != "" ? "\n" + detail : ""), color);
        _elapsed.Text = "Elapsed " + TimeSpan.FromSeconds(Int(j, "elapsed_s")).ToString(@"m\:ss");
        _runInfo.Text = $"Run {Str(j, "run_id")}  |  suite {Str(j, "suite")} (version {Str(j, "suite_version")})  |  started {Str(j, "started")}" +
                        $"\nOn Fedora: {Str(j, "run_dir")}  (Claude can read report.json and summary.txt there)";

        var items = new List<Control>();
        foreach (var m in modes)
        {
            items.Add(new TextBlock { Text = $"Mode: {Str(m, "mode")}", FontWeight = FontWeight.Bold, Margin = new Thickness(0, 6, 0, 0) });
            foreach (var res in m!["results"] as JsonArray ?? new JsonArray())
            {
                var ok = res!["passed"]?.GetValue<bool>() ?? false;
                items.Add(new TextBlock
                {
                    Text = (ok ? "PASS  " : "FAIL  ") + Str(res, "name"),
                    Foreground = ok ? Palette.Ok : Palette.Error, FontWeight = ok ? FontWeight.Normal : FontWeight.Bold,
                    TextWrapping = TextWrapping.Wrap, Tag = Str(res, "detail")
                });
            }
            if (Str(m, "note") != "")
                items.Add(new TextBlock { Text = "NOTE  " + Str(m, "note"), Foreground = Palette.Warn, TextWrapping = TextWrapping.Wrap, Tag = Str(m, "note") });
        }
        if (status == "running" && !items.Any(c => c is TextBlock tb && tb.Text != null && (tb.Text.StartsWith("PASS") || tb.Text.StartsWith("FAIL"))))
            items.Add(new TextBlock { Text = "Setup in progress. No assertions reported yet.", Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap, Tag = "" });
        var keep = _results.SelectedIndex;
        var hadCount = (_results.ItemsSource as List<Control>)?.Count ?? -1;
        _results.ItemsSource = items;
        var firstFail = items.FindIndex(c => c is TextBlock t && t.Text != null && (t.Text.StartsWith("FAIL") || t.Text.StartsWith("NOTE")));
        if (keep >= 0 && keep < items.Count && hadCount == items.Count) _results.SelectedIndex = keep;
        else if (firstFail >= 0 && Str(j, "status") != "running") { _results.SelectedIndex = firstFail; _results.ScrollIntoView(firstFail); }
        var modeNames = modes.Select(m => Str(m, "mode")).ToList();
        if (!(_rawMode.ItemsSource is List<string> old && old.SequenceEqual(modeNames)))
        {
            _rawMode.ItemsSource = modeNames;
            if (modeNames.Count > 0) _rawMode.SelectedIndex = modeNames.Count - 1;   // newest mode
        }
        UpdateButtons();
    }

    void ResultSelected()
    {
        _detail.Text = _results.SelectedItem is TextBlock t ? (t.Text + "\n\n" + (t.Tag as string ?? "")).Replace(" | ", "\n") : "";
    }

    async Task LoadRaw()
    {
        if (_report == null || _rawMode.SelectedItem is not string mode) return;
        _raw.Text = "Loading...";
        var r = await Remote.Log(Str(_report, "run_id"), mode);
        _raw.Text = r.ExitCode == 0 ? (r.Stdout.Length == 0 ? "(no output yet)" : r.Stdout) : "Could not load: " + r.Message + r.Stdout;
    }

    internal static string ReportsRoot()
    {
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (string.IsNullOrEmpty(docs) || !Path.IsPathRooted(docs))
            docs = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(docs, "AetherMUDStudio", "reports");
    }

    internal async Task SaveReport()
    {
        if (_report == null) return;
        var id = Str(_report, "run_id");
        var dir = Path.Combine(ReportsRoot(), id);
        Directory.CreateDirectory(dir);
        SetState(_state.Text ?? "", "Saving report to " + dir + " ...", _state.Foreground ?? Palette.Muted);
        var st = await Remote.Status(id);
        var json = st.Ok ? st.Stdout : _report.ToJsonString();
        await File.WriteAllTextAsync(Path.Combine(dir, "report.json"), AetherMUDStudio.Core.Redactor.Redact(json, new()));
        var sum = await Remote.Summary(id);
        if (sum.ExitCode == 0) await File.WriteAllTextAsync(Path.Combine(dir, "summary.txt"), AetherMUDStudio.Core.Redactor.Redact(sum.Stdout, new()));
        foreach (var m in _report["modes"] as JsonArray ?? new JsonArray())
        {
            var mode = Str(m, "mode");
            var log = await Remote.Log(id, mode);
            if (log.ExitCode == 0) await File.WriteAllTextAsync(Path.Combine(dir, mode + ".out"), AetherMUDStudio.Core.Redactor.Redact(log.Stdout, new()));
        }
        if (st.Json() is { } j) ShowReport(j);
        _stateDetail.Text += "\nSaved to " + dir + "  (summary.txt, report.json, raw output). Every Tasks run is also uploaded to test-reports/queues/ on Fedora.";
        OpenFolder(dir);
    }

    internal static void OpenFolder(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            if (OperatingSystem.IsWindows()) Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = false });
            else if (OperatingSystem.IsLinux()) Process.Start(new ProcessStartInfo("xdg-open", dir) { UseShellExecute = false });
        }
        catch { /* folder path is shown in the window anyway */ }
    }

    // ------------------------------------------------------------------ self-test (no UI control; --selftest flag only)
    /// <summary>Drives the real window through the milestone: check connection, run the suite (or cancel it
    /// after cancelAfter seconds), load raw output, save the report. Writes a transcript of what the window showed.</summary>
    public async Task SelfTest(string host, string transcript, int cancelAfter, Func<string, Task> snap)
    {
        var log = new List<string>();
        void Note(string what) => log.Add($"{DateTime.Now:HH:mm:ss} {what}: state='{_state.Text}' detail='{_stateDetail.Text?.Replace("\n", " / ")}' conn='{_conn.Text}'");
        _host.Text = host;
        await CheckConnection(); Note("after Check Connection"); await snap("1-connected");
        if (!_connected) { await File.WriteAllLinesAsync(transcript, log); return; }
        _suites.SelectedIndex = 0; UpdateButtons();
        Note($"run enabled={_run.IsEnabled} cancel enabled={_cancel.IsEnabled}");
        await RunSelected(); Note("after Run"); await snap("2-running");
        var t0 = DateTime.Now;
        while (_activeRun != null && (DateTime.Now - t0).TotalSeconds < 2400)
        {
            await Task.Delay(2000);
            if (cancelAfter > 0 && (DateTime.Now - t0).TotalSeconds > cancelAfter && _cancel.IsEnabled)
            { Note("pressing Cancel"); await CancelRun(); Note("after Cancel"); }
        }
        Note("finished"); await snap("3-finished");
        log.Add("RESULTS: " + string.Join(" | ", (_results.ItemsSource as IEnumerable<Control> ?? Array.Empty<Control>()).OfType<TextBlock>().Select(t => t.Text)));
        _results.SelectedIndex = (_results.ItemsSource as IEnumerable<Control>)?.Select((c, i) => (c, i)).FirstOrDefault(x => (x.c as TextBlock)?.Text?.StartsWith("FAIL") == true).i ?? 1;
        log.Add("DETAIL: " + _detail.Text);
        _rawExpander.IsExpanded = true; await LoadRaw();
        log.Add($"RAW: {(_raw.Text ?? "").Length} chars, first line: {(_raw.Text ?? "").Split('\n')[0]}");
        await snap("4-raw");
        await SaveReport();
        log.Add("SAVED: " + string.Join(", ", Directory.GetFiles(Path.Combine(ReportsRoot(), Str(_report, "run_id"))).Select(Path.GetFileName)));
        log.Add("HISTORY: " + string.Join(" | ", (_history.ItemsSource as IEnumerable<HistoryItem> ?? Array.Empty<HistoryItem>()).Take(3).Select(h => h.ToString().Replace("\n", " "))));
        Note("end");
        await File.WriteAllLinesAsync(transcript, log);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        _poll?.Stop();
        if (Authoring?.ShellDirty == true) Authoring.SaveDraft(false);      // the local draft is never lost on close
        SaveLayoutOnClose();
        base.OnClosing(e);
    }

    static string Str(JsonNode? n, string k) { try { return n?[k]?.ToString() ?? ""; } catch { return ""; } }
    static int Int(JsonNode? n, string k) { try { return n?[k]?.GetValue<int>() ?? 0; } catch { return 0; } }

    sealed record SuiteItem(string Id, string Title, string Candidate)
    {
        public override string ToString() => $"{Title}\n  suite '{Id}', candidate {Candidate}";
    }

    sealed class HistoryItem
    {
        public string RunId { get; }
        readonly string _text;
        public HistoryItem(JsonNode n)
        {
            RunId = Str(n, "run_id");
            _text = $"{Str(n, "started").Replace("T", " ").Replace("+00:00", " UTC")}  {Str(n, "status").ToUpperInvariant()}  " +
                    $"{Int(n, "passed")}/{Int(n, "expected")}  ({Int(n, "elapsed_s")} s)\n  {RunId}";
        }
        public override string ToString() => _text;
    }
}
