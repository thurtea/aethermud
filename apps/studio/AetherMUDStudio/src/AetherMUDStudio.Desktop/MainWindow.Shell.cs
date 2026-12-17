using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using AetherMUDStudio.Core;

namespace AetherMUDStudio.Desktop;

/// <summary>Studio shell: a menu bar (1.3.0, MainWindow.Menu.cs; its commands press the page buttons), three
/// tabs (Tasks, Area Editor, Advanced) and a connection line. No separate toolbar or status band.
/// Studio always opens on Tasks and connects to Fedora by itself. Window placement is restored as before.</summary>
public sealed partial class MainWindow
{
    public Section CurrentSection => _section;
    public string? PlacementNote { get; private set; }
    public ReadyView? Ready { get; private set; }
    /// <summary>1.7.0: the MUD client tab.</summary>
    public ClientView? Client { get; private set; }
    /// <summary>Window self-test only: request payloads the fake staff channel received.</summary>
    public List<string> StaffSubmits { get; } = new();
    /// <summary>1.8.0: the staff rank tab (first slice).</summary>
    public StaffView? StaffPage { get; private set; }
    /// <summary>studioxp-20261209: read-only library browser and help browser (staff login required).</summary>
    public FilesView? FilesPage { get; private set; }
    public FilesView? HelpPage { get; private set; }
    public EditorView? EditorPage { get; private set; }   // 2.0.0

    /// <summary>1.8.6: the Staff tab stays visible. Logged out it is labeled Staff; logged in, the rank the game returned.</summary>
    void RefreshStaffTab()
    {
        if (!_tabs.TryGetValue(Section.Staff, out var t)) return;
        t.IsVisible = true;
        t.Content = Staff != null ? StaffView.TabLabel(Staff) : "Staff";
        StaffPage?.Refresh();
    }

    /// <summary>1.8.0: types a game command into the Client tab's input line and shows the Client tab. Never sends it.</summary>
    public void PutInClient(string command)
    {
        if (Client == null) return;
        ShowSection(Section.Client);
        Client.PutInInput(command);
    }
    public string ProfileHost => _profile.Host;

    Section _section = Section.Ready;
    LayoutStore _layoutStore = null!;
    LayoutSettings _layout = new();
    SavedWindow? _normal;
    WindowState _lastShownState = WindowState.Normal;
    readonly ContentControl _page = new();
    readonly Dictionary<Section, Button> _tabs = new();
    readonly TextBlock _connLine = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
    readonly TabControl _advanced = new();
    readonly DispatcherTimer _shellTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    static string AppDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "AetherMUDStudio");

    void BuildShell()
    {
        _layoutStore = new LayoutStore(Path.Combine(AppDir, "layout.json"));
        AetherMUDStudio.Core.StudioLog.Context = () => $"tab {_section}; connected {_connected}";
        _layout = _layoutStore.Load();
        Ready = new ReadyView(this);
        Client = new ClientView(this, AppDir);                // 1.7.0
        StaffPage = new StaffView(this);                      // 1.8.0: shown only after a Studio staff login
        FilesPage = new FilesView(this, "", "The game library, read only. /secure, /log and save data are never shown.");
        HelpPage = new FilesView(this, BrowseRules.HelpRoot, "Help pages (doc/help), read only: user for players, creator and wiz for staff.");
        EditorPage = new EditorView(this);

        var tabRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 6, 0, 0) };
        foreach (var (s, text) in new[] { (Section.Ready, "Tasks"), (Section.Area, "Area Editor"), (Section.Advanced, "Advanced"), (Section.Client, "Client"), (Section.Staff, "Staff"), (Section.Files, "Files"), (Section.Editor, "Editor"), (Section.Help, "Help") })
        {
            var b = new Button { Content = text, Padding = new Thickness(16, 7), Margin = new Thickness(0, 0, 4, 0), CornerRadius = new CornerRadius(4, 4, 0, 0), FontSize = 14 };
            var sec = s;
            b.Click += async (_, _) => await ShowSectionAsync(sec);
            _tabs[s] = b; tabRow.Children.Add(b);
        }
        _tabs[Section.Staff].IsVisible = true;                // 1.8.6: login card lives on this tab
        var bar = new DockPanel { Background = new SolidColorBrush(Color.Parse("#252526")) };
        DockPanel.SetDock(_connLine, Dock.Right); bar.Children.Add(_connLine); bar.Children.Add(tabRow);

        TabItem Tab(string h, Control c) => new() { Header = h, Content = c, FontSize = 14 };
        _advanced.ItemsSource = new[]
        {
            Tab("Run one suite (catalog and history)", _testsPage!),
            Tab("Sandbox areas (0.8: stage, check, publish)", Sandbox!),
        };
        _advanced.Margin = new Thickness(6, 4, 6, 6);

        BuildMenu();
        Icon = LoadIcon();
        var root = new DockPanel();
        DockPanel.SetDock(_menu, Dock.Top); root.Children.Add(_menu);
        DockPanel.SetDock(bar, Dock.Top); root.Children.Add(bar);
        root.Children.Add(_page);
        Content = root;

        _testsLeft.Width = new GridLength(_layout.TestsLeftWidth);
        Authoring!.SideColumn.Width = new GridLength(_layout.AreaSideWidth);
        Authoring.PreselectDraft(_layout.LastDraft);
        ShowSection(Section.Ready);                      // always opens on Tasks

        ApplyPlacement(_layout.Window, "startup");
        Opened += async (_, _) =>
        {
            if (PlacementNote == null || PlacementNote.StartsWith("deferred")) ApplyPlacement(_layout.Window, "opened");
            TrackNormal();
            if (!SelfTesting) { if (StaffPage != null) await StaffPage.CheckGameLogin(); await Connect(); }
            if (!SelfTesting) ShowCrashNoticeIfNeeded();
        };
        PositionChanged += (_, _) => TrackNormal();
        Resized += (_, _) => TrackNormal();
        if (Screens != null) Screens.Changed += (_, _) => Dispatcher.UIThread.Post(ReclampToScreens);
        _shellTimer.Tick += (_, _) => RefreshShell();
        _shellTimer.Start();
        RefreshShell();
    }

    /// <summary>Set by the self-tests so the window does not open an SSH connection on its own.</summary>
    public bool SelfTesting { get; set; }

    /// <summary>1.6.3: the self-test replaces this; production sends through tools/studio/crash.sh.</summary>
    public Func<string, Task<RemoteResult>>? CrashTransport { get; set; }
    public Task<RemoteResult> SendCrashReport(string text) => CrashTransport != null ? CrashTransport(text) : Remote.SendCrash(text);
    public CrashNotice? LastCrashNotice { get; private set; }

    /// <summary>1.6.3: once per unexpected end, after the connection attempt.</summary>
    public CrashNotice? ShowCrashNoticeIfNeeded()
    {
        var end = AetherMUDStudio.Core.StudioLog.LastEnd;
        if (end == null) return null;
        AetherMUDStudio.Core.StudioLog.AcknowledgeLastEnd();
        AetherMUDStudio.Core.StudioLog.Info("crash notice shown");
        var n = new CrashNotice(this, end);
        LastCrashNotice = n;
        n.Show(this);
        return n;
    }

    public void ShowSection(Section s)
    {
        if (_section != s) AetherMUDStudio.Core.StudioLog.Info($"tab {s}");
        if (_section == Section.Client && s != Section.Client) Client?.HideAddress();   // 1.8.4: a revealed game address is hidden again
        _section = s;
        _page.Content = s switch { Section.Ready => Ready, Section.Area => Authoring, Section.Client => Client, Section.Staff => StaffPage, Section.Files => FilesPage, Section.Help => HelpPage, Section.Editor => EditorPage, _ => _advanced };
        if (s == Section.Area && Authoring != null) _ = Authoring.OnShown();          // 1.8.1: list every domain and area once
        if (s == Section.Files && FilesPage != null) _ = FilesPage.OnShown();        // studioxp: first listing after login
        if (s == Section.Help && HelpPage != null) _ = HelpPage.OnShown();
        if (s == Section.Editor && EditorPage != null) _ = EditorPage.OnShown();
        foreach (var (k, b) in _tabs)
        {
            b.Background = k == s ? new SolidColorBrush(Color.Parse("#1E1E1E")) : Brushes.Transparent;
            b.FontWeight = k == s ? FontWeight.SemiBold : FontWeight.Normal;
        }
        RefreshShell();
    }

    async Task ShowSectionAsync(Section s)
    {
        ShowSection(s);
        if (s == Section.Ready && Ready != null) await Ready.OnShown();
    }

    void ShowAdvancedTests() { ShowSection(Section.Advanced); _advanced.SelectedIndex = 0; }

    void RefreshShell()
    {
        // 1.0.1: the friendly name only (the SSH alias, never resolved); never the address.
        _connLine.Text = Connecting ? AetherMUDStudio.Core.EndpointPrivacy.Connecting(_profile.Host)
                       : _connected ? AetherMUDStudio.Core.EndpointPrivacy.Connected(_profile.Host)
                       : AetherMUDStudio.Core.EndpointPrivacy.NotConnected(_profile.Host);
        _connLine.Foreground = _connected ? Palette.Ok : Connecting ? Palette.Info : Palette.Warn;
        Ready?.Render();
    }

    // ------------------------------------------------------------------ connection
    public bool Connecting { get; private set; }
    public string? ConnectionError { get; private set; }
    public bool HasProfile => _profile.Validate() == null;

    /// <summary>Connects with the saved settings. Returns true when the Fedora runner answered.</summary>
    public async Task<bool> Connect()
    {
        if (Connecting) return _connected;
        Connecting = true; RefreshShell();
        try { await CheckConnection(); }
        finally { Connecting = false; RefreshShell(); }
        return _connected;
    }

    /// <summary>The existing connection settings (host, user, port, project directory) in a small window.</summary>
    public async Task ShowConnectionSettings()
    {
        var host = new TextBox { Text = _profile.Host, Watermark = "Fedora machine host name or IP" };
        var user = new TextBox { Text = _profile.User };
        var port = new TextBox { Text = _profile.Port.ToString() };
        var dir = new TextBox { Text = _profile.ProjectDir };
        var lib = new TextBox { Text = _profile.LibDir };
        var driver = new TextBox { Text = _profile.DriverPath };
        var config = new TextBox { Text = _profile.ConfigPath };
        var err = new TextBlock { Foreground = Palette.Error, TextWrapping = TextWrapping.Wrap };
        var w = new Window { Title = "Connection Settings", Width = 520, SizeToContent = SizeToContent.Height, Background = Palette.Window, WindowStartupLocation = WindowStartupLocation.CenterOwner, CanResize = false };
        var save = new Button { Content = "Save and Connect", Padding = new Thickness(14, 6), Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(14, 6) };
        var p = new StackPanel { Spacing = 8, Margin = new Thickness(18) };
        p.Children.Add(Labeled("Host", MaskedHost(host, out _))); SettingsHost = host; p.Children.Add(Labeled("SSH user", user)); p.Children.Add(Labeled("SSH port", port)); p.Children.Add(Labeled("Project directory (on Fedora)", dir));
        p.Children.Add(Labeled("Library directory (on Fedora)", lib));
        p.Children.Add(Labeled("Driver file (on Fedora)", driver));
        p.Children.Add(Labeled("Driver config file (on Fedora)", config));
        p.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Palette.Muted, FontSize = 12,
            Text = "Uses your existing SSH key and known_hosts through the Windows OpenSSH client. No passwords are stored; unknown or changed host keys are refused." });
        p.Children.Add(err);
        var row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(save); row.Children.Add(cancel); p.Children.Add(row);
        w.Content = p;
        var ok = false;
        save.Click += (_, _) =>
        {
            _host.Text = host.Text; _user.Text = user.Text; _port.Text = port.Text; _dir.Text = dir.Text;
            _lib.Text = lib.Text; _driver.Text = driver.Text; _config.Text = config.Text;
            if (!ReadProfile()) { err.Text = _stateDetail.Text; return; }
            ok = true; w.Close();
        };
        cancel.Click += (_, _) => w.Close();
        SettingsWindow = w;
        if (SelfTesting) { w.Show(this); return; }       // the self-test inspects and closes it
        await w.ShowDialog(this);
        SettingsWindow = null;
        if (ok) { await Connect(); if (Ready != null) Ready.Render(); }
    }
    public Window? SettingsWindow { get; private set; }
    /// <summary>The Host box of the open Connection Settings window (self-test only). A new, masked box is made each time it opens.</summary>
    public TextBox? SettingsHost { get; private set; }

    public async Task ShowText(string title, string path, string text)
    {
        var box = new TextBox { Text = text, IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily("Consolas, Cascadia Mono, DejaVu Sans Mono, monospace"), FontSize = 12, Margin = new Thickness(12, 0, 12, 12) };
        var copy = new Button { Content = "Copy Text", Padding = new Thickness(10, 4), Margin = new Thickness(0, 0, 8, 0) };
        var note = new TextBlock { Foreground = Palette.Muted, VerticalAlignment = VerticalAlignment.Center };
        var w = new Window { Title = title, Width = 980, Height = 720, Background = Palette.Window, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        copy.Click += async (_, _) => { if (w.Clipboard != null) { await w.Clipboard.SetTextAsync(text); note.Text = "Copied."; } };
        var head = new StackPanel { Spacing = 4, Margin = new Thickness(12) };
        head.Children.Add(new SelectableTextBlock { Text = path, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold, Foreground = Palette.Ok });
        var r = new StackPanel { Orientation = Orientation.Horizontal }; r.Children.Add(copy); r.Children.Add(note); head.Children.Add(r);
        var dock = new DockPanel(); DockPanel.SetDock(head, Dock.Top); dock.Children.Add(head); dock.Children.Add(box);
        w.Content = dock;
        await w.ShowDialog(this);
    }

    // ------------------------------------------------------------------ layout persistence and window placement
    static double W(ColumnDefinition c, double def) => c.Width.IsAbsolute ? c.Width.Value : c.ActualWidth > 0 ? c.ActualWidth : def;

    void CaptureLayout()
    {
        _layout.TestsLeftWidth = W(_testsLeft, LayoutSettings.DefTestsLeft);
        if (Authoring != null) { _layout.AreaSideWidth = W(Authoring.SideColumn, LayoutSettings.DefAreaSide); if (Authoring.LastDraft != "") _layout.LastDraft = Authoring.LastDraft; }
        TrackNormal();
        if (_normal != null)
            _layout.Window = new SavedWindow { X = _normal.X, Y = _normal.Y, Width = _normal.Width, Height = _normal.Height, Scaling = _normal.Scaling,
                                               Maximized = WindowState == WindowState.Maximized || (WindowState == WindowState.Minimized && _lastShownState == WindowState.Maximized) };
        _layout.Sanitized();
    }

    void SaveLayoutOnClose()
    {
        try { CaptureLayout(); _layoutStore.Save(_layout); } catch { /* layout is a convenience; never block closing */ }
    }

    List<MonitorInfo> Monitors() =>
        Screens?.All.Select(s => new MonitorInfo(new PxRect(s.WorkingArea.X, s.WorkingArea.Y, s.WorkingArea.Width, s.WorkingArea.Height), s.Scaling, s.IsPrimary)).ToList()
        ?? new List<MonitorInfo>();

    void ApplyPlacement(SavedWindow? saved, string when)
    {
        var mons = Monitors();
        if (mons.Count == 0) { PlacementNote = "deferred: no monitor information at " + when; return; }
        var p = WindowPlacement.Restore(saved, mons);
        WindowStartupLocation = WindowStartupLocation.Manual;
        if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
        MinWidth = p.MinWidth; MinHeight = p.MinHeight;
        Width = p.Width; Height = p.Height;
        Position = new PixelPoint(p.X, p.Y);
        if (p.Maximized) WindowState = WindowState.Maximized;
        PlacementNote = $"{when}: {p.Note} (monitor {p.Monitor + 1} of {mons.Count}, {p.Width:0}x{p.Height:0} at {p.X},{p.Y}{(p.Maximized ? ", maximized" : "")})";
    }

    void ReclampToScreens()
    {
        if (WindowState != WindowState.Normal) return;
        TrackNormal();
        if (_normal != null) ApplyPlacement(new SavedWindow { X = _normal.X, Y = _normal.Y, Width = _normal.Width, Height = _normal.Height, Scaling = _normal.Scaling }, "monitors changed");
    }

    void TrackNormal()
    {
        if (WindowState != WindowState.Minimized) _lastShownState = WindowState;
        if (WindowState != WindowState.Normal || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
        var scale = Screens?.ScreenFromWindow(this)?.Scaling ?? DesktopScaling;
        _normal = new SavedWindow { X = Position.X, Y = Position.Y, Width = ClientSize.Width, Height = ClientSize.Height, Scaling = scale };
    }

    // ------------------------------------------------------------------ self-test (--selftest-shell only; offline, no gameplay suite)
    public async Task<string> SelfTestShell(Func<string, Task> snap)
    {
        var log = new List<string>();
        int pass = 0, fail = 0;
        void Check(string name, bool ok, string detail = "") { if (ok) pass++; else fail++; log.Add($"{(ok ? "PASS" : "FAIL")} {name}{(detail == "" ? "" : " :: " + detail)}"); }
        async Task Click(Button b) { b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(250); }
        bool Inside(Control c)
        {
            var tl = c.TranslatePoint(new Point(0, 0), this);
            return tl != null && c.IsEffectivelyVisible && tl.Value.X >= 0 && tl.Value.Y >= 0 &&
                   tl.Value.X + c.Bounds.Width <= ClientSize.Width + 0.5 && tl.Value.Y + c.Bounds.Height <= ClientSize.Height + 0.5;
        }
        var rv = Ready!;
        await Task.Delay(600);
        var mons = Monitors();
        log.Add($"monitors: {string.Join(" | ", mons.Select(m => $"{m.WorkArea} scale {m.Scaling}{(m.Primary ? " primary" : "")}"))}");
        log.Add($"placement: {PlacementNote}; window at {Position} size {ClientSize}");
        Check("S01 a saved position far off-screen is restored onto a monitor",
            WindowPlacement.FitsOnAny(Position.X, Position.Y, ClientSize.Width, ClientSize.Height, mons) && (PlacementNote ?? "").Contains("off-screen"), PlacementNote ?? "");
        var root = (DockPanel)Content!;
        Check("S02 Studio opens on Tasks; one menu bar above the tabs (Tasks, Area Editor, Advanced, Client, Staff, Files, Help); no toolbar or status band (studioxp)",
            _section == Section.Ready && _page.Content == rv && _tabs.Values.Where(b => b.IsVisible).Select(b => b.Content?.ToString()).SequenceEqual(new[] { "Tasks", "Area Editor", "Advanced", "Client", "Staff", "Files", "Editor", "Help" })
            && root.GetLogicalDescendants().OfType<Menu>().Count() == 1 && root.Children.Count == 3 && root.Children[0] == _menu,
            string.Join(",", _tabs.Values.Select(b => b.Content)));

        // connection failure, using the configured (unreachable) connection: the page itself tries it
        await Connect();
        rv.Render(); await Task.Delay(300);
        Check("S03 a failed connection says 'Could not connect to Fedora.', shows the error and offers Retry and Connection Settings on the page",
            rv.Banner.IsVisible && rv.BannerHead.Text == "Could not connect to Fedora." && (ConnectionError ?? "").Length > 5 && rv.Retry.IsVisible && rv.Settings.IsVisible && Inside(rv.Retry) && Inside(rv.Settings),
            ConnectionError ?? "");
        await snap("ready-1-could-not-connect");
        _ = ShowConnectionSettings(); await Task.Delay(500);
        var sw = SettingsWindow;
        Check("S04 Connection Settings opens the existing settings (host, user, port, project directory)", sw != null && sw.IsVisible && (sw.Content as StackPanel)?.Children.Count >= 6);
        sw?.Close(); await Task.Delay(300);
        // 1.0.1 privacy: the configured endpoint is never on screen by default (run with a synthetic IP host)
        var hostNow = _profile.Host;
        var savedFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AetherMUDStudio", "connection.json");
        var savedBefore = File.Exists(savedFile) ? File.ReadAllText(savedFile) : "";
        bool NoHost(string? t) => hostNow == "" || !AetherMUDStudio.Core.EndpointPrivacy.ShouldMask(hostNow) || !(t ?? "").Contains(hostNow, StringComparison.OrdinalIgnoreCase);   // 1.8.4: a host name may show
        var visibleText = string.Join("\n", this.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
        Check("S19 the connection line, banner, error, state and window title never show the endpoint; the line says 'Not connected' (IP host) or the alias name",
            NoHost(_connLine.Text) && NoHost(ConnectionError) && NoHost(string.Join(" ", rv.Banner.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text))) && NoHost(_stateDetail.Text) && NoHost(Title) && NoHost(visibleText)
            && _connLine.Text == AetherMUDStudio.Core.EndpointPrivacy.NotConnected(hostNow),
            $"{_connLine.Text} | {ConnectionError}");
        var hb = SettingsHost;
        var reveal = sw?.GetLogicalDescendants().OfType<Button>().FirstOrDefault(x => (x.Tag as string) == "reveal");
        var mustMask = AetherMUDStudio.Core.EndpointPrivacy.ShouldMask(hostNow);      // 1.8.4: only an address is masked
        var maskedAtOpen = hb != null && hb.PasswordChar != default && !hb.RevealPassword;
        if (reveal != null && reveal.IsVisible) await Click(reveal);
        var shown = hb != null && hb.RevealPassword && hb.Text == hostNow && reveal?.Content?.ToString() == "Hide address";
        Check("S20 Connection Settings masks an address Host by default and Show address reveals the real, unchanged value; a host name is shown unmasked (1.8.4)",
            mustMask ? maskedAtOpen && shown : hb != null && hb.PasswordChar == default && reveal != null && !reveal.IsVisible, $"host is address {mustMask}, masked {maskedAtOpen}, shown {shown}");
        sw?.Close(); await Task.Delay(300);
        _ = ShowConnectionSettings(); await Task.Delay(500);
        var hb2 = SettingsHost;
        Check("S21 closing the settings hides the address again; nothing was saved or changed by showing it",
            hb2 != null && hb2 != hb && (hb2.PasswordChar != default) == mustMask && !hb2.RevealPassword && _profile.Host == hostNow
            && (File.Exists(savedFile) ? File.ReadAllText(savedFile) : "") == savedBefore);
        SettingsWindow?.Close(); await Task.Delay(300);
        var advReveal = _connExpander.GetLogicalDescendants().OfType<Button>().FirstOrDefault(x => (x.Tag as string) == "reveal");
        _connExpander.IsExpanded = true; await Task.Delay(200);
        var advMasked = (_host.PasswordChar != default) == mustMask && !_host.RevealPassword;
        if (advReveal != null && advReveal.IsVisible) await Click(advReveal);
        var advShown = _host.RevealPassword == mustMask;
        _connExpander.IsExpanded = false; await Task.Delay(200);
        Check("S22 the Advanced connection settings are masked too, and collapsing them hides a revealed address", advMasked && advShown && !_host.RevealPassword, $"{advMasked} {advShown} {_host.RevealPassword}");

        // offline batch through a fake runner (no SSH, nothing real is started)
        var fake = new SelfTestRunner();
        rv.UseOfflineRunner(fake, Path.Combine(AppDir, "ready-selftest.json"));
        await rv.SelfTestRefresh(); await Task.Delay(300);
        var cards = rv.List.Children.OfType<Border>().ToList();
        string StatusOf(int i) => rv.List.Children.OfType<Border>().ElementAt(i).GetLogicalDescendants().OfType<TextBlock>().First(t => (t.Tag as string) == "status").Text ?? "";
        Button Btn(int i, string tag) => rv.List.Children.OfType<Border>().ElementAt(i).GetLogicalDescendants().OfType<Button>().First(b => (b.Tag as string) == tag);
        Check("S05 the current batch is listed by plain name, each with a status, one sentence and Run This; Run All and Stop After Current at the top",
            cards.Count == 2 && cards[0].GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Text == "Help, skills and meditation") && StatusOf(0) == "Not run" && StatusOf(1) == "Not run"
            && Btn(0, "run").IsVisible && Btn(0, "run").IsEnabled && rv.RunAll.IsEnabled && !rv.Stop.IsEnabled && !rv.Banner.IsVisible,
            $"{cards.Count} cards, {StatusOf(0)}");
        await snap("ready-2-batch");
        foreach (var (ww, hh) in new[] { (900.0, 600.0), (1024.0, 640.0) })
        {
            WindowState = WindowState.Normal; Width = ww; Height = hh; await Task.Delay(500);
            var main = new Control[] { rv.RunAll, rv.Stop, rv.ViewReport, Btn(0, "run"), _tabs[Section.Ready], _tabs[Section.Advanced] };
            var outside = main.Where(c => !Inside(c)).Select(c => (c as Button)?.Content?.ToString() ?? c.GetType().Name).ToList();
            Check($"S{(ww == 900 ? "06" : "07")} at {ww:0}x{hh:0} the main actions are fully visible without scrolling", outside.Count == 0, string.Join(",", outside));
            await snap($"ready-small-{ww:0}x{hh:0}");
        }
        Width = 1250; Height = 820; await Task.Delay(300);

        await Click(Btn(0, "run")); await Click(Btn(0, "run").IsVisible ? Btn(0, "run") : rv.RunAll);
        await rv.SelfTestTick(); await rv.SelfTestTick();
        Check("S08 Run This starts exactly that test once (a second press starts nothing); it shows Running with elapsed time",
            fake.Starts.SequenceEqual(new[] { "fixes" }) && StatusOf(0) == "Running" && (rv.NowText.Text ?? "").StartsWith("Running: Help, skills and meditation.") && rv.Stop.IsEnabled,
            string.Join(",", fake.Starts) + " | " + rv.NowText.Text);
        await snap("ready-3-running");
        fake.Finish("fixes", passed: true); await rv.SelfTestTick(); await rv.SelfTestTick(); await rv.SelfTestTick();
        Check("S09 a passed test shows Passed and View Result; the footer names the Fedora folder it was uploaded to (1.8.3)",
            StatusOf(0) == "Passed" && Btn(0, "view").IsVisible && !Btn(0, "run").IsVisible && (rv.ReportText.Text ?? "").StartsWith("Uploaded to Fedora: ") && (rv.ReportText.Text ?? "").Contains("/test-reports/"), StatusOf(0) + " | " + rv.ReportText.Text);
        await Click(rv.RunAll); await rv.SelfTestTick(); await rv.SelfTestTick();
        fake.Finish("integ-lives", passed: false); await rv.SelfTestTick(); await rv.SelfTestTick(); await rv.SelfTestTick();
        Check("S10 Run All skips the passed test and runs the other; a failure shows Failed with Run Again",
            fake.Starts.SequenceEqual(new[] { "fixes", "integ-lives" }) && StatusOf(1) == "Failed" && Btn(1, "run").Content?.ToString() == "Run Again", string.Join(",", fake.Starts) + " " + StatusOf(1));
        await Click(Btn(1, "view")); await Task.Delay(400);
        Check("S11 View Result of a failure shows the failed checks first, the comparison kept separate, and the raw log collapsed under Details",
            rv.ResultPanel.IsVisible && rv.ResultVerdict.Text == "Failed" && rv.ResultFailures.Children.Count == 1 && !rv.Details.IsExpanded
            && rv.ResultPanel.GetLogicalDescendants().OfType<TextBlock>().Any(t => (t.Text ?? "").Contains("never decides the result")));
        await snap("ready-4-failed-result");
        {
            var fb = rv.ResultFailures.Children.OfType<Border>().First();
            var tb = fb.GetLogicalDescendants().OfType<TextBox>().First(x => (x.Tag as string) == "failure-detail");
            await Click(fb.GetLogicalDescendants().OfType<Button>().First(x => (x.Tag as string) == "copy-failure"));
            var one = rv.LastCopied;
            var noCopyAll = !rv.ResultPanel.GetLogicalDescendants().OfType<Button>().Any(x => x.Content?.ToString() == "Copy All Failures");
            Check("S26 each failure is its own block: heading 'FAIL [mode] check', the detail as read-only monospace lines (not one wrapped line), Copy copies exactly that block; there is no Copy All Failures (1.8.3)",
                tb.IsReadOnly && (tb.FontFamily?.ToString() ?? "").Contains("Consolas") && tb.Text == "expected 1\ngot 0" && one == (fb.Tag as string)
                && one.StartsWith("FAIL [candidate] C04 check 4\n\nexpected 1\ngot 0") && rv.LastCopied == one && noCopyAll,
                $"{tb.Text} | {one}");
        }

        // 1.8.0 Stop Now: Run Again on the failed test, then stop it while it runs (scripted runner, nothing real)
        Check("S24 Stop Now is at the top next to Stop After Current and is disabled while nothing runs",
            rv.StopNow.Parent == rv.Stop.Parent && !rv.StopNow.IsEnabled && Inside(rv.StopNow), $"{rv.StopNow.IsEnabled}");
        await Click(Btn(1, "run")); await rv.SelfTestTick(); await rv.SelfTestTick();
        var runningNow = StatusOf(1) == "Running" && rv.StopNow.IsEnabled;
        rv.SelfTestAutoConfirm = true;
        await Click(rv.StopNow); await Task.Delay(400);
        for (var k = 0; k < 4; k++) await rv.SelfTestTick();
        rv.SelfTestAutoConfirm = false;
        Check("S25 Stop Now asks first, cancels exactly the running run once, and the card shows Stopped with Run Again; nothing else starts",
            runningNow && rv.LastConfirm.StartsWith("Stop the running task now?") && fake.Cancels.Count == 1 && StatusOf(1) == "Stopped"
            && Btn(1, "run").Content?.ToString() == "Run Again" && fake.Starts.SequenceEqual(new[] { "fixes", "integ-lives", "integ-lives" }) && !rv.StopNow.IsEnabled,
            $"{runningNow} | {rv.LastConfirm} | {fake.Cancels.Count} | {StatusOf(1)} | {string.Join(",", fake.Starts)}");
        await snap("ready-5-stopped");

        // Advanced and Area Editor stay separate
        await ShowSectionAsync(Section.Advanced); await Task.Delay(300);
        Check("S12 Advanced holds the suite catalog with history and the 0.8 sandbox editor (the Review Bundle tab was removed in 1.8.3)", _page.Content == _advanced && _advanced.ItemCount == 2);
        await snap("advanced");
        await ShowSectionAsync(Section.Ready);
        _advanced.SelectedIndex = 1; await Task.Delay(400);
        foreach (var (name, ok, detail) in await Sandbox!.SelfTest(snap)) Check(name, ok, detail);
        _advanced.SelectedIndex = 0;
        ShowSection(Section.Area); await Task.Delay(400);
        Check("S23 the Area Editor tab opens the grid editor (Export to Fedora into /domains/review)", _page.Content == Authoring);
        foreach (var (name, ok, detail) in await StaffSelfTest(snap)) Check(name, ok, detail);
        // 1.7.1: the client looks like Mudlet: one display row per game line (no gaps), the prompt in the text flow.
        {
            var prevSection = _section;
            ShowSection(Section.Client); await Task.Delay(200);
            var cv = Client!;
            cv.SendOverride = _ => Task.CompletedTask;
            var welcomeFile = "/home/thurtea/servers/am/nightmare3_fluffos_v2/lib/news/welcome";
            var body = File.Exists(welcomeFile) ? File.ReadAllText(welcomeFile) : "\n   _____\n  /  _  \\\n\n     A post-apocalyptic roleplaying game.\n";
            var wire = body.Replace("\r\n", "\n").Replace("\n", "\r\n") + "\r\nWhat name do you wish? ";
            var expectedRows = body.Replace("\r\n", "\n").Split('\n').Length + 1;   // the text's lines, the empty line, the prompt
            var start = cv.Lines.Count;
            var bytes = System.Text.Encoding.UTF8.GetBytes(wire);
            await cv.Receive(bytes, bytes.Length); await Task.Delay(500);
            var rows = cv.Lines.Count - start;
            var lastText = string.Concat(cv.Lines[^1].Select(r => r.Text));
            var heights = cv.Display.GetRealizedContainers().Select(c => c.Bounds.Height).Where(h => h > 0).ToList();
            await snap("client-1-login-screen");
            Check("X05 the login screen shows one row per game line, rows at most 16 px apart, and the name prompt as the last line (1.7.1)",
                rows == expectedRows && lastText == "What name do you wish? " && heights.Count > 0 && heights.Max() <= 16,
                $"rows {rows} of {expectedRows}; last '{lastText}'; row height max {(heights.Count > 0 ? heights.Max() : 0):0.#}");
            // 1.8.0: font and size chosen on the Client tab: every row redraws with the new font, size and a row
            // height scaled from 15 px at 13; the choice is saved in client.json with the host and port only.
            cv.FontBox.SelectedItem = "Consolas"; cv.SizeBox.SelectedItem = 20; await Task.Delay(500);
            var tbs = cv.Display.GetRealizedContainers().SelectMany(c => c.GetLogicalDescendants().OfType<TextBlock>().Prepend(c as TextBlock)).Where(x => x != null).Cast<TextBlock>().ToList();
            var h20 = cv.Display.GetRealizedContainers().Select(c => c.Bounds.Height).Where(h => h > 0).ToList();
            var saved = File.Exists(Path.Combine(AppDir, "client.json")) ? File.ReadAllText(Path.Combine(AppDir, "client.json")) : "";
            await snap("client-2-consolas-20");
            Check("X06 Font and Size on the Client tab redraw every row (Consolas 20, row height 23) and the input; saved with host and port only (1.8.0)",
                tbs.Count > 0 && tbs.All(x => x.FontSize == 20 && (x.FontFamily?.Name ?? "").StartsWith("Consolas") && x.LineHeight == 23)
                && cv.Input.FontSize == 20 && cv.RowHeight == 23 && h20.Count > 0 && h20.Max() <= 24
                && saved.Contains("\"FontName\":\"Consolas\"") && saved.Contains("\"FontSize\":20") && !saved.Contains("ass"),
                $"{tbs.Count} rows; sizes {string.Join(",", tbs.Select(x => x.FontSize).Distinct())}; heights max {(h20.Count > 0 ? h20.Max() : 0):0.#}; {saved}");
            cv.FontBox.SelectedItem = ClientSettings.DefaultFont; cv.SizeBox.SelectedItem = ClientSettings.DefaultSize; await Task.Delay(300);
            Check("X07 choosing Courier New 13 again restores the 1.7.1 look (row height 15) (1.8.0)", cv.RowHeight == 15 && cv.Input.FontSize == 13 && cv.FontName == "Courier New");
            cv.SendOverride = null;
            // 1.8.4 owner rule on the real Client tab controls (nothing stubbed): an IP game host is masked until Show
            // address; a host name stays visible; leaving the tab hides it again; showing saves nothing; a real failed
            // connection to an IP never prints the address.
            {
                var clientFile = Path.Combine(AppDir, "client.json");
                string ReadClient() => File.Exists(clientFile) ? File.ReadAllText(clientFile) : "";
                var clientBefore = ReadClient();
                var origHost = cv.HostBox.Text; var origPort = cv.PortBox.Text;
                const string Ip = "192.0.2.10";                                   // TEST-NET-1, documentation only
                cv.HostBox.Text = Ip; await Task.Delay(250);
                var rb = cv.RevealButton;
                var tabText = string.Join("\n", cv.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
                var masked = cv.HostBox.PasswordChar != default && !cv.HostBox.RevealPassword && rb != null && rb.IsEffectivelyVisible && rb.Content?.ToString() == "Show address";
                await snap("client-3-ip-masked");
                Check("H01 Client tab: an IP game host is masked by default with Show address beside it, and no visible text on the tab carries it (1.8.4)",
                    masked && !tabText.Contains(Ip), $"char {(int)cv.HostBox.PasswordChar} reveal {cv.HostBox.RevealPassword} button {rb?.IsEffectivelyVisible}");
                if (rb != null) await Click(rb);
                var revealed = cv.HostBox.RevealPassword && cv.HostBox.Text == Ip && rb?.Content?.ToString() == "Hide address";
                await snap("client-4-ip-revealed");
                if (rb != null) await Click(rb);
                var hiddenAgain = !cv.HostBox.RevealPassword && cv.HostBox.PasswordChar != default && rb?.Content?.ToString() == "Show address";
                Check("H02 a click on Show address reveals the real, unchanged IP; a click on Hide address masks it again (1.8.4)", revealed && hiddenAgain, $"{revealed} {hiddenAgain}");
                if (rb != null) await Click(rb);
                ShowSection(Section.Ready); await Task.Delay(200); ShowSection(Section.Client); await Task.Delay(200);
                Check("H03 leaving the Client tab hides a revealed address again (1.8.4)",
                    !cv.HostBox.RevealPassword && cv.HostBox.PasswordChar != default && rb?.Content?.ToString() == "Show address");
                Check("H04 showing and hiding the address changes no stored setting (client.json byte for byte) (1.8.4)", ReadClient() == clientBefore);
                cv.HostBox.Text = "aethermud.com"; await Task.Delay(250);
                await snap("client-5-hostname-visible");
                Check("H05 a host name (aethermud.com) is shown as typed, unmasked, with no Show address button (1.8.4)",
                    cv.HostBox.PasswordChar == default && !cv.HostBox.RevealPassword && rb != null && !rb.IsVisible);
                cv.HostBox.Text = "10.0."; await Task.Delay(150);
                var partial = cv.HostBox.PasswordChar != default;
                cv.HostBox.Text = "fedora"; await Task.Delay(150);
                Check("H06 an IP is masked from its first digits while typed; a short alias (fedora) is not (1.8.4)", partial && cv.HostBox.PasswordChar == default);
                cv.HostBox.Text = "127.0.0.1"; cv.PortBox.Text = "9"; await Task.Delay(150);
                await Click(cv.ConnectButton);
                for (var i = 0; i < 60 && !(cv.StatusLine.Text ?? "").StartsWith("Could not connect"); i++) await Task.Delay(200);
                var st = cv.StatusLine.Text ?? "";
                await snap("client-6-connect-failed");
                Check("H07 a real failed connection to an IP (closed loopback port) gives the reason without the address (1.8.4)",
                    st.StartsWith("Could not connect") && !st.Contains("127.0.0.1") && cv.HostBox.PasswordChar != default, st);
                cv.HostBox.Text = origHost; cv.PortBox.Text = origPort;
                if (clientBefore != "") File.WriteAllText(clientFile, clientBefore);   // Connect saved 127.0.0.1:9; put the disposable file back
            }
            ShowSection(prevSection);
        }
        foreach (var (name, ok, detail) in await AuthoringSelfTest.Run(this, Authoring!, snap, Inside)) Check(name, ok, detail);
        ShowSection(Section.Ready);

        WindowState = WindowState.Maximized; await Task.Delay(500);
        var maxSize = ClientSize;
        WindowState = WindowState.Normal; await Task.Delay(500);
        Check("S16 maximize then restore returns to normal bounds", WindowState == WindowState.Normal && ClientSize.Width < maxSize.Width + 1);
        Width = 6000; Height = 4000; await Task.Delay(400);
        ReclampToScreens(); await Task.Delay(400);
        Check("S17 an oversize window is clamped back onto the monitor", WindowPlacement.FitsOnAny(Position.X, Position.Y, Width, Height, mons), PlacementNote ?? "");
        WindowState = WindowState.Maximized; await Task.Delay(300);
        CaptureLayout();
        Check("S18 closing while maximized saves the normal bounds plus the maximized flag", _layout.Window is { Maximized: true } w && w.Width < 6000);
        WindowState = WindowState.Normal;
        log.Add($"SUMMARY shell checks {pass} / {pass + fail}");
        return string.Join("\n", log);
    }

    /// <summary>1.6.0: login and rank tools, with a fake channel. Runs before the area checks turn creation back on.</summary>
    bool _refuseCommandsForTest;          // 1.8.5 self-test only: the simulated channel refuses 'commands'
    async Task<List<(string, bool, string)>> StaffSelfTest(Func<string, Task> snap)
    {
        var res = new List<(string, bool, string)>();
        void Check(string n, bool ok, string d = "") => res.Add((n, ok, d));
        static RemoteResult Ok(string json) => new(0, json, "", RemoteFailure.None, "");
        static RemoteResult No(string error) => new(2, "{\"ok\":false,\"error\":\"" + error + "\"}", "", RemoteFailure.None, "");
        StaffTransport = (verb, json) =>
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (verb == "review") return Task.FromResult(Ok("{\"ok\":true,\"pending\":[]}"));
            // 2.0.0 editor, simulated channel (the real verbs are checked by tools/studio/staff_files_check.py)
            if (verb == "draft-list") return Task.FromResult(Ok("{\"ok\":true,\"drafts\":[{\"path\":\"domains/Praxis/room.c\"}],\"writable\":[\"domains/Praxis\"]}"));
            if (verb == "file-status") return Task.FromResult(Ok("{\"ok\":true,\"requests\":[]}"));
            if (verb == "draft-load") return Task.FromResult(root.GetProperty("path").GetString() == "std/room.c" ? No("Studio never writes /std")
                : Ok("{\"ok\":true,\"path\":\"domains/Praxis/room.c\",\"draft\":false,\"live\":true,\"text\":\"inherit ROOM;\\nvoid create() { }\\n\"}"));
            if (verb == "draft-save") { StaffSubmits.Add(verb + " " + json); return Task.FromResult(Ok("{\"ok\":true,\"path\":\"domains/Praxis/room.c\",\"bytes\":40}")); }
            if (verb == "draft-diff") return Task.FromResult(Ok("{\"ok\":true,\"path\":\"domains/Praxis/room.c\",\"new_file\":false,\"diff\":\"-void create() { }\\n+void create() { ::create(); }\\n\"}"));
            if (verb == "file-request") { StaffSubmits.Add(verb + " " + json); return Task.FromResult(Ok("{\"ok\":true,\"id\":\"0123456789abcdef\",\"where\":\"pending\"}")); }
            if (verb == "commands")       // 1.8.5, simulated channel: the real verb is checked by staff_commands_check.py
                return Task.FromResult(!_refuseCommandsForTest && root.GetProperty("token").GetString() == new string('a', 64)
                    ? Ok("{\"ok\":true,\"position\":\"rp_wiz\",\"role\":\"rp\",\"groups\":[{\"dir\":\"/cmds/hm\",\"commands\":[\"title\",\"marry\"]}],\"tools\":[\"rp_skill_tool\",\"tattoo_gun\"],\"source\":\"std/living.c init_path\"}")
                    : No("no session"));
            if (verb == "submit") { StaffSubmits.Add(json); return Task.FromResult(Ok("{\"ok\":true,\"id\":\"r0011aa\"}")); }
            if (verb == "approve")
                return Task.FromResult(Ok(new JsonObject
                {
                    ["ok"] = true, ["id"] = root.GetProperty("id").GetString()
                }.ToJsonString()));
            if (verb != "redeem") return Task.FromResult(No("not used"));
            var name = root.GetProperty("character").GetString() ?? "";
            var code = root.GetProperty("code").GetString() ?? "";
            if (code != "ABCDE-FGHIJ") return Task.FromResult(No("does not match"));
            (string role, string pos, string[] ops) row = name switch
            {
                "qrp" => ("rp", "rp_wiz", new[] { "skill.grant", "language.grant", "occ.assign" }),
                "qdom" => ("domain", "domain_wiz", new[] { "domain.reset" }),
                "qcode" => ("coding", "creator", Array.Empty<string>()),
                "qadmin" => ("admin", "head_arch", new[] { "skill.grant", "language.grant", "occ.assign", "domain.reset" }),
                "qapprentice" => ("apprentice", "apprentice", Array.Empty<string>()),
                _ => ("", "", Array.Empty<string>())
            };
            if (row.role.Length == 0) return Task.FromResult(No("does not match"));
            var body = new JsonObject
            {
                ["ok"] = true, ["character"] = name, ["role"] = row.role, ["position"] = row.pos,
                ["domains"] = row.role == "domain" ? new JsonArray("Praxis") : new JsonArray(),
                ["operations"] = new JsonArray(row.ops.Select(x => (JsonNode)x).ToArray()),
                ["token"] = new string('a', 64)
            };
            return Task.FromResult(Ok(body.ToJsonString()));
        };
        Check("L01 logged out, area copy stays locked", Authoring!.CopyExistingButton.IsEnabled == false);
        bool NoLoginWindow()
        {
            if (Avalonia.Application.Current?.ApplicationLifetime is not Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime life)
                return true;
            return life.Windows.All(x => (x.Title ?? "").Contains("login") == false);
        }
        await ShowStaff();
        var w = StaffPage!;
        await Task.Delay(200);
        await snap("staff-0-logged-out");
        w.NameBox.Text = "qrp"; w.CodeBox.Text = "WRONG-CODE1";
        w.LoginButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(250);
        Check("L02 a bad code stays on the login card and opens no window (1.8.6)",
            Staff == null && w.LoginCard.IsVisible && (w.RankText.Text ?? "").Contains("Not logged in") && NoLoginWindow() && _page.Content == w);
        async Task As(string name)
        {
            Staff = null; NoteStaff();
            w.NameBox.Text = name; w.CodeBox.Text = "ABCDE-FGHIJ";
            w.LoginButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(250);
        }
        string Rank() => w.RankText.Text ?? "";
        await As("qrp");
        Check("L03 a roleplay wizard sees the rank and the grant form, not area copy",
            Staff?.Role == "rp" && Rank().Contains("roleplay wizard") && w.GrantPanel.IsVisible && !w.DomainPanel.IsVisible && !Authoring.CopyExistingButton.IsEnabled,
            Rank());
        await As("qdom");
        Check("L04 a domain wizard sees domain reset and not the grant form or area copy",
            Staff?.Role == "domain" && Rank().Contains("domain wizard") && w.DomainPanel.IsVisible && !w.GrantPanel.IsVisible && !Authoring.CopyExistingButton.IsEnabled,
            Rank());
        await As("qcode");
        Check("L05 a coding wizard gets area copy and no request form",
            Staff?.Role == "coding" && Rank().Contains("coding wizard") && !w.GrantPanel.IsVisible && !w.DomainPanel.IsVisible && Authoring.CopyExistingButton.IsEnabled,
            Rank());
        await As("qadmin");
        Check("L06 an admin wizard gets the grant form, domain reset, review and area copy",
            Staff?.Role == "admin" && Rank().Contains("admin wizard") && w.GrantPanel.IsVisible && w.DomainPanel.IsVisible && w.Review.IsVisible && Authoring.CopyExistingButton.IsEnabled,
            Rank());
        w.RequestIdBox.Text = "0123456789abcdef";
        w.ApproveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(250);
        Check("L07 approval keeps the in-game apply command and request id visible after refreshing the review list",
            (w.Command.Text ?? "") == "studio apply 0123456789abcdef" && (w.StatusText.Text ?? "").Contains("Approved 0123456789abcdef"),
            (w.Command.Text ?? "") + " | " + (w.StatusText.Text ?? ""));
        await As("qapprentice");
        Check("L08 an apprentice sees their rank without request tools or area copy",
            Staff?.Role == "apprentice" && Rank().Contains("apprentice") && !w.GrantPanel.IsVisible && !w.DomainPanel.IsVisible
            && !w.Review.IsVisible && !Authoring.CopyExistingButton.IsEnabled, Rank());
        // 1.8.0 staff rank tab (first slice): named by the rank the game returned, only the server's operations,
        // commands go into the Client input unsent.
        {
            var sectionBefore = _section;
            var tab = _tabs[Section.Staff]; var sp = StaffPage!;
            Staff = null; NoteStaff();
            var outOk = tab.IsVisible && tab.Content?.ToString() == "Staff" && sp.LoginCard.IsVisible && !sp.SessionBar.IsVisible;
            await As("qrp");
            var rpOk = tab.IsVisible && tab.Content?.ToString() == "Roleplay Wizard" && sp.Requests.IsVisible && sp.GrantSkill.IsVisible
                       && !sp.DomainReset.IsVisible && !sp.Review.IsVisible && !sp.Areas.IsVisible;
            await As("qdom");
            var domOk = tab.Content?.ToString() == "Domain Wizard" && sp.DomainReset.IsVisible && !sp.Requests.IsVisible
                        && (sp.DomainBox.ItemsSource as string[] ?? Array.Empty<string>()).SequenceEqual(new[] { "Praxis" }) && !sp.Review.IsVisible;
            await As("qcode");
            var codeOk = tab.Content?.ToString() == "Coding Wizard" && sp.Areas.IsVisible && !sp.Requests.IsVisible && !sp.DomainReset.IsVisible && !sp.Review.IsVisible;
            Check("L13 the Staff tab stays visible while logged out, and after login is named by the game's rank and shows only that rank's operations (1.8.6)",
                outOk && rpOk && domOk && codeOk, $"out {outOk} {rpOk} {domOk} {codeOk}");
            await As("qadmin");
            await ShowSectionAsync(Section.Staff); await Task.Delay(200);
            Check("L14 an admin wizard's tab shows requests, domain reset, review and areas (1.8.0)",
                _page.Content == sp && tab.Content?.ToString() == "Admin Wizard" && sp.Requests.IsVisible && sp.DomainReset.IsVisible && sp.Review.IsVisible && sp.Areas.IsVisible);
            await snap("staff-1-admin-tab");
            StaffSubmits.Clear();
            sp.GrantSkill.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(250);
            Check("L15 a request goes through the staff channel with the session token and gives the in-game command 'studio apply <id>' (1.8.0)",
                StaffSubmits.Count == 1 && StaffSubmits[0].Contains("\"op\":\"skill.grant\"") && StaffSubmits[0].Contains(new string('a', 64))
                && sp.Command.Text == "studio apply r0011aa" && sp.PutInClient.IsEnabled, sp.Command.Text ?? "");
            var staffSent = new List<byte[]>();
            Client!.SendOverride = b => { staffSent.Add(b); return Task.CompletedTask; };
            sp.PutInClient.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(250);
            await snap("staff-2-command-in-client");
            Check("L16 Put in Client input shows the Client tab with the command typed in the input line, NOT sent (1.8.0)",
                _page.Content == Client && Client.Input.Text == "studio apply r0011aa" && staffSent.Count == 0, $"{Client.Input.Text} sent {staffSent.Count}");
            Client.Input.Text = ""; Client.SendOverride = null;
            await As("qrp");
            StaffSubmits.Clear();
            sp.ResetDomain.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(200);
            Check("L17 an operation the server did not list for this rank is refused in Studio and never sent (1.8.0)",
                StaffSubmits.Count == 0 && (sp.Status.Text ?? "").Contains("not open for this rank"), sp.Status.Text ?? "");
            await ShowSectionAsync(Section.Staff);
            await sp.LoadCommands(); await Task.Delay(150);
            var cmdText = sp.CommandList.Text ?? "";
            await snap("staff-3-my-commands");
            Check("L19 My commands shows what the server listed for the rank: the tools and each command folder with its commands (1.8.5, simulated staff channel)",
                sp.MyCommands.IsVisible && cmdText.Contains("Tools the game gives this rank: rp_skill_tool, tattoo_gun") && cmdText.Contains("/cmds/hm (2)") && cmdText.Contains("title marry"), cmdText);
            _refuseCommandsForTest = true;
            await sp.LoadCommands(); await Task.Delay(150);
            _refuseCommandsForTest = false;
            Check("L20 a refused command reference says so and shows nothing invented (1.8.5, simulated staff channel)",
                (sp.Status.Text ?? "").Contains("refused") && (sp.CommandList.Text ?? "") == cmdText, sp.Status.Text ?? "");
            Staff = null; NoteStaff(); await Task.Delay(150);
            Check("L18 logging out returns to the login card on the Staff tab; the last command is cleared and no window opens (1.8.6)",
                tab.IsVisible && _section == Section.Staff && sp.LoginCard.IsVisible && !sp.SessionBar.IsVisible
                && (sp.Command.Text ?? "") == "" && !sp.PutInClient.IsEnabled && NoLoginWindow(), _section.ToString());
            // 2.0.0 Editor tab (simulated staff channel)
            {
                var ed = EditorPage!;
                await As("qdom");
                await ShowSectionAsync(Section.Editor); await Task.Delay(300);
                Check("ED01 the Editor tab lists the rank's drafts and where it may write (2.0.0, simulated staff channel)",
                    _page.Content == ed && (ed.Drafts.ItemsSource as IEnumerable<string> ?? []).SequenceEqual(new[] { "domains/Praxis/room.c" })
                    && (ed.Writable.Text ?? "").Contains("/domains/Praxis"), ed.Writable.Text ?? "");
                await ed.Open("domains/Praxis/room.c"); await Task.Delay(200);
                Check("ED02 Open loads the file into the editor with LPC highlighting",
                    ed.Editor.Text == "inherit ROOM;\nvoid create() { }\n" && ed.Editor.SyntaxHighlighting?.Name == "LPC" && !ed.Dirty, ed.Status.Text ?? "");
                StaffSubmits.Clear();
                ed.Editor.Text = "inherit ROOM;\nvoid create() { ::create(); }\n";
                Check("ED03 an edit marks the draft unsaved", ed.Dirty && ed.SaveButton.Content?.ToString() == "Save draft *");
                ed.DiffButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(300);
                Check("ED04 Diff saves the draft first, then shows live against draft",
                    StaffSubmits.Count == 1 && StaffSubmits[0].StartsWith("draft-save") && StaffSubmits[0].Contains("::create()") && StaffSubmits[0].Contains(new string('a', 64))
                    && (ed.Output.Text ?? "").Contains("+void create() { ::create(); }") && !ed.Dirty, string.Join(" | ", StaffSubmits));
                ed.SendButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(300);
                await snap("editor-1-sent");
                Check("ED05 Send for review files a request and says an admin approves it and the owner puts it live; update is shown, not run",
                    StaffSubmits.Count == 2 && StaffSubmits[1].StartsWith("file-request") && (ed.Status.Text ?? "").Contains("0123456789abcdef")
                    && (ed.Status.Text ?? "").Contains("update /domains/Praxis/room"), ed.Status.Text ?? "");
                ed.Editor.Text += "/* unsaved */\n";
                await ed.Open("std/room.c"); await Task.Delay(200);
                Check("ED08 Open with unsaved changes asks first and keeps the text (2.0.1)",
                    (ed.Status.Text ?? "").Contains("unsaved changes") && ed.Editor.Text.Contains("/* unsaved */"), ed.Status.Text ?? "");
                await ed.Open("std/room.c"); await Task.Delay(200);
                Check("ED06 a path the server refuses is shown as refused and nothing is loaded",
                    (ed.Status.Text ?? "").Contains("Studio never writes /std") && ed.Editor.Text.Contains("::create()"), ed.Status.Text ?? "");
                Staff = null; NoteStaff(); await Task.Delay(100);
                Check("ED07 logged out, the editor's buttons are disabled", !ed.SaveButton.IsEnabled && !ed.SendButton.IsEnabled);
            }
            await As("qadmin");
            ShowSection(sectionBefore);               // the checks that follow start where they always did
        }
        Staff = null; StaffTransport = null; NoteStaff();
        Check("L09 logging out clears the rank and hides the request tools",
            Rank().Contains("Not logged in") && w.LoginCard.IsVisible && !w.GrantPanel.IsVisible && !w.DomainPanel.IsVisible && !w.Review.IsVisible,
            Rank());
        await Task.Delay(150);
        var reopen = "";
        try { await ShowStaff(); await Task.Delay(200); } catch (Exception ex) { reopen = ex.GetType().Name + ": " + ex.Message; }
        Check("L10 Staff > Log In shows the Staff tab and focuses the code field; no second window opens (1.8.6)",
            reopen.Length == 0 && _section == Section.Staff && _page.Content == w && w.LoginCard.IsVisible && w.CodeBox.IsFocused && NoLoginWindow(),
            reopen.Length > 0 ? reopen : "focused " + w.CodeBox.IsFocused);

        // 1.6.3: the login card says plainly when the game has no staff login (staff.sh status).
        var gameHas = false;
        StaffTransport = (verb, json) => Task.FromResult(verb == "status"
            ? Ok("{\"ok\":true,\"installed\":" + (gameHas ? "true" : "false") + ",\"missing\":[]}")
            : No(gameHas ? "does not match" : "not installed"));
        await Task.Delay(150);
        await ShowStaff(); await Task.Delay(150);
        await w.CheckGameLogin();
        Check("L11 game without studiostaff: the login card says it is not installed and Log in is disabled (1.6.3)",
            w.GameHasLogin == false && w.InstructionBlock.Text == StaffView.NotInstalledText && !w.LoginButton.IsEnabled,
            w.InstructionBlock.Text ?? "");
        gameHas = true;
        await w.CheckGameLogin();
        Check("L12 game with studiostaff: the usual instruction and Log in enabled (1.6.3)",
            w.GameHasLogin == true && w.InstructionBlock.Text == StaffView.InstructionText && w.LoginButton.IsEnabled,
            w.InstructionBlock.Text ?? "");
        var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AetherMUDStudio");
        string ReadFile(string name) { var p = Path.Combine(appData, name); return File.Exists(p) ? File.ReadAllText(p) : ""; }
        var clientBefore = ReadFile("client.json"); var connBefore = ReadFile("connection.json");
        Client!.TestConnected = false;
        w.GetCodeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(150);
        Check("L21 Get code does nothing while the Client tab is disconnected (1.8.6)",
            !w.GetCodeButton.IsEnabled && (w.CodeBox.Text ?? "").Length == 0, w.CodeBox.Text ?? "");
        var codeSent = new List<byte>();
        Client.SendOverride = b => { codeSent.AddRange(b); return Task.CompletedTask; };
        Client.TestConnected = true;
        w.GetCodeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(200);
        var reply = System.Text.Encoding.UTF8.GetBytes("Studio code: ZZZZZ-99999\r\n");
        await Client.Receive(reply, reply.Length);
        await Task.Delay(150);
        var codeSentText = System.Text.Encoding.UTF8.GetString(codeSent.ToArray());
        var clientAfter = ReadFile("client.json"); var connAfter = ReadFile("connection.json");
        var codeLog = Path.Combine(AetherMUDStudio.Core.StudioLog.LogDir, $"studio-{DateTime.UtcNow:yyyyMMdd}.log");
        var codeLogText = File.Exists(codeLog) ? File.ReadAllText(codeLog) : "";
        Check("L22 Get code sends studio login on the connected Client tab and fills the code, which is not written to disk (1.8.6)",
            w.GetCodeButton.IsEnabled && codeSentText.Contains("studio login") && w.CodeBox.Text == "ZZZZZ-99999"
            && clientAfter == clientBefore && connAfter == connBefore && !codeLogText.Contains("ZZZZZ-99999") && !clientAfter.Contains("ZZZZZ-99999"),
            $"sent {codeSentText.Length} box {w.CodeBox.Text}");
        w.CodeBox.Text = ""; Client.TestConnected = false; Client.SendOverride = null;
        StaffTransport = null;

        // 1.6.3: crash file, next-launch notice and Send to Fedora (fake transport), and no code in the session log.
        var crashPath = AetherMUDStudio.Core.StudioLog.WriteCrash(new InvalidOperationException("self-test crash"), "self-test");
        var crashText = crashPath != null && File.Exists(crashPath) ? File.ReadAllText(crashPath) : "";
        Check("R01 a crash writes crash\\crash-*.txt with the source, the exception and the session log lines (1.6.3)",
            crashText.Contains("Source: self-test") && crashText.Contains("InvalidOperationException: self-test crash") && crashText.Contains("Last 200 session log lines"),
            crashPath ?? "no file");
        var sent = "";
        CrashTransport = t => { sent = t; return Task.FromResult(Ok("{\"ok\":true,\"saved\":\"apps/studio/staging/crash/selftest.txt\",\"bytes\":1}")); };
        var notice = new CrashNotice(this, new AetherMUDStudio.Core.StudioLog.PreviousEnd(DateTime.UtcNow, crashPath, Array.Empty<string>()));
        notice.Show(this); await Task.Delay(200);
        notice.Send.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(300);
        Check("R02 the notice sends the redacted report to Fedora and says where it was saved (1.6.3)",
            sent.Contains("self-test crash") && (notice.Status.Text ?? "").Contains("Saved on Fedora: apps/studio/staging/crash/selftest.txt"),
            notice.Status.Text ?? "");
        notice.Close(); CrashTransport = null;
        var today = Path.Combine(AetherMUDStudio.Core.StudioLog.LogDir, $"studio-{DateTime.UtcNow:yyyyMMdd}.log");
        var logText = File.Exists(today) ? File.ReadAllText(today) : "";
        Check("R03 the session log records actions and never the one-time code used above (1.6.3)",
            logText.Contains("staff login available in game") && !logText.Contains("ABCDE-FGHIJ") && !logText.Contains("ZZZZZ-99999"), today);

        // 1.7.0 Client tab, through the same receive and typing paths as a real connection (no socket).
        var before = _section;
        ShowSection(Section.Client); await Task.Delay(200);
        var cv = Client!;
        var sentBytes = new List<byte>();
        cv.SendOverride = b => { sentBytes.AddRange(b); return Task.CompletedTask; };
        Check("X01 the Client tab shows the client: Courier New 13, wrap 100, scrollback 100000 (1.7.0)",
            _page.Content == cv && cv.Input.FontFamily.Name.StartsWith("Courier New") && cv.Input.FontSize == 13
            && ClientView.WrapColumns == 100 && ClientView.ScrollbackLines == 100_000, cv.Input.FontFamily.Name);
        var pw = System.Text.Encoding.UTF8.GetBytes("Password: ").Concat(new byte[] { 255, 251, 1 }).ToArray();
        await cv.Receive(pw, pw.Length);
        var masked = cv.Masked && cv.Input.PasswordChar == '*';
        await cv.TypeLine("hunter2secret");
        var sentText = System.Text.Encoding.UTF8.GetString(sentBytes.ToArray());
        var shown = string.Join("\n", cv.Lines.Select(l => string.Concat(l.Select(r => r.Text))));
        var log2 = File.Exists(today) ? File.ReadAllText(today) : "";
        Check("X02 no-echo from the game masks the input; the typed password is sent but never shown, kept in history or logged (1.7.0)",
            masked && sentText.Contains("hunter2secret\r\n") && sentBytes.Take(3).SequenceEqual(new byte[] { 255, 253, 1 }) && !shown.Contains("hunter2secret")
            && !cv.History.Contains("hunter2secret") && !log2.Contains("hunter2secret"), $"masked {masked}; shown {shown.Length} chars");
        var on = new byte[] { 255, 252, 1 };
        await cv.Receive(on, on.Length);
        await cv.TypeLine("look");
        shown = string.Join("\n", cv.Lines.Select(l => string.Concat(l.Select(r => r.Text))));
        Check("X03 echo back on: the input is plain again, the typed line is echoed and kept in history (1.7.0)",
            !cv.Masked && cv.Input.PasswordChar == default(char) && shown.Contains("look") && cv.History.Contains("look"), shown);
        var col = System.Text.Encoding.UTF8.GetBytes("\x1b[1;32mThere are two exits: test, out\x1b[0m\r\n");
        await cv.Receive(col, col.Length);
        var last = cv.Lines[^1];
        Check("X04 the game's ANSI colors reach the display (bold green exits) (1.7.0)",
            last.Count == 1 && last[0].Color == 2 && last[0].Bold && last[0].Text.Contains("exits"), string.Join("|", last.Select(r => $"{r.Color}/{r.Bold}")));
        cv.SendOverride = null;
        ShowSection(before);                              // the authoring self-test that follows expects its tab
        return res;
    }

    /// <summary>A scripted runner for the window self-test: answers like run_suite.py, starts nothing real.</summary>
    sealed class SelfTestRunner : IQueueRunner
    {
        readonly Dictionary<string, (string Suite, string Verdict, string Started)> _runs = new();
        public List<string> Starts { get; } = new();
        int _n;
        static RunnerReply Ok(JsonNode n) => new(true, 0, n.ToJsonString(), "");
        string? Active(string suite) => _runs.FirstOrDefault(kv => kv.Value.Suite == suite && kv.Value.Verdict == "running").Key;
        string? Last(string suite) => _runs.LastOrDefault(kv => kv.Value.Suite == suite).Key;
        public void Finish(string suite, bool passed) { if (Active(suite) is not { } id) return; _runs[id] = (suite, passed ? "passed" : "failed", _runs[id].Started); }   // not started yet: the check that follows fails instead of the whole self-test aborting
        JsonObject Report(string id)
        {
            var (suite, v, st) = _runs[id];
            JsonObject Mode(string m, int p, int e, bool cmp) => new() { ["mode"] = m, ["status"] = p == e ? "success" : "assertion_failure", ["passed"] = p, ["expected"] = e,
                ["results"] = new JsonArray(Enumerable.Range(1, e).Select(i => (JsonNode)new JsonObject { ["name"] = $"C{i:D2} check {i}", ["passed"] = i <= p, ["detail"] = "expected 1 | got 0" }).ToArray()) };
            return new JsonObject { ["run_id"] = id, ["suite"] = suite, ["status"] = v == "running" ? "running" : v == "passed" ? "success" : v == "cancelled" ? "cancelled" : "assertion_failure", ["verdict"] = v,
                ["started"] = st, ["elapsed_s"] = 60, ["modes"] = v is "running" or "cancelled" ? new JsonArray() : new JsonArray(Mode("baseline", 2, 4, true), Mode("candidate", v == "passed" ? 4 : 3, 4, false)) };
        }
        public Task<RunnerReply> StartExclusive(string suite)
        {
            if (_runs.Values.Any(r => r.Verdict == "running")) return Task.FromResult(new RunnerReply(true, 3, new JsonObject { ["error"] = "already running" }.ToJsonString(), ""));
            var id = $"suite-20261123-2200{_n:D2}-{_n++:x6}"; Starts.Add(suite);
            _runs[id] = (suite, "running", DateTime.UtcNow.AddSeconds(-75).ToString("o"));
            return Task.FromResult(Ok(new JsonObject { ["run_id"] = id, ["status"] = "running" }));
        }
        public Task<RunnerReply> Status(string runId) => Task.FromResult(_runs.ContainsKey(runId) ? Ok(Report(runId)) : new RunnerReply(true, 2, "{}", "no such run"));
        public List<string> Cancels { get; } = new();
        public Task<RunnerReply> Cancel(string runId)
        {
            Cancels.Add(runId);
            if (!_runs.TryGetValue(runId, out var r) || r.Verdict != "running") return Task.FromResult(Ok(new JsonObject { ["run_id"] = runId, ["status"] = "success", ["note"] = "not running" }));
            _runs[runId] = (r.Suite, "cancelled", r.Started);
            return Task.FromResult(Ok(new JsonObject { ["run_id"] = runId, ["status"] = "cancelled", ["stopped"] = new JsonArray("worker 1") }));
        }
        public Task<RunnerReply> Active() => Task.FromResult(Ok(new JsonArray(_runs.Where(kv => kv.Value.Verdict == "running").Select(kv => (JsonNode)Report(kv.Key)).ToArray())));
        public Task<RunnerReply> Latest(string suite) => Task.FromResult(Ok(Last(suite) is { } l ? new JsonArray(Report(l)) : new JsonArray()));
        public Task<RunnerReply> Deliver(string runId) => Task.FromResult(Ok(new JsonObject { ["run_id"] = runId, ["state"] = "saved", ["path"] = "/home/thurtea/servers/am/test-reports/runs/" + runId }));
        public Task<RunnerReply> DeliverQueue(string payload) => Task.FromResult(Ok(new JsonObject { ["state"] = "saved", ["path"] = "/home/thurtea/servers/am/test-reports/queues/q/rev-01/combined.txt", ["runs_saved"] = new JsonArray() }));
        public Task<RunnerReply> Requests()
        {
            JsonObject R(string id, string suite, string name, int est)
            {
                var o = new JsonObject { ["id"] = id, ["suite"] = suite, ["title"] = name, ["name"] = name, ["summary"] = "What changed: " + name.ToLowerInvariant() + ".",
                    ["in_batch"] = true, ["current"] = true, ["estimate_s"] = est, ["state"] = "ready", ["requires"] = new JsonArray(), ["waiting_on"] = new JsonArray() };
                if (Active(suite) is { } a) { o["state"] = "running"; o["active_run"] = new JsonObject { ["run_id"] = a }; }
                else if (Last(suite) is { } l)
                {
                    var v = _runs[l].Verdict;
                    o["state"] = v == "cancelled" ? "needs_review" : v; o["latest_run"] = new JsonObject { ["run_id"] = l, ["verdict"] = v, ["modes"] = new JsonArray($"candidate {(v == "passed" ? 4 : 3)}/4") };
                    if (v == "passed") o["satisfied_by"] = new JsonObject { ["run_id"] = l, ["modes"] = new JsonArray("candidate 4/4") };
                }
                return o;
            }
            return Task.FromResult(Ok(new JsonArray(R("fixes-20261123", "fixes", "Help, skills and meditation", 1500), R("integ-lives", "integ-lives", "Combined lives persistence", 600))));
        }
    }
}
