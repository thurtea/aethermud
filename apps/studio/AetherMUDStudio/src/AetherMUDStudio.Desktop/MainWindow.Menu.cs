using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using AetherMUDStudio.Core;

namespace AetherMUDStudio.Desktop;

/// <summary>Studio 1.3.0 menu bar (File, Edit, View, Help) and keyboard shortcuts. Every command presses an
/// existing page button (or tab), so it runs the same code; it is enabled exactly when that button is.</summary>
public sealed partial class MainWindow
{
    /// <summary>One menu command. Press runs it; Can is the real state (the button's IsEnabled).</summary>
    public sealed record ShellCommand(string Header, Func<bool> Can, Func<Task> Press, KeyGesture? Key = null, KeyGesture? AltKey = null, Func<string>? HeaderNow = null);

    readonly Menu _menu = new() { Background = new SolidColorBrush(Color.Parse("#2D2D30")) };
    readonly List<(MenuItem Item, ShellCommand Cmd)> _menuItems = new();
    readonly MenuItem _openDraftMenu = new() { Header = "_Open Draft" };
    public Menu MenuBar => _menu;
    public Window? HelpWindow { get; private set; }
    public TextBlock? HelpText { get; private set; }

    static RoutedEventArgs ClickArgs() => new(Button.ClickEvent);
    static KeyGesture G(Key k, KeyModifiers m = KeyModifiers.Control) => new(k, m);

    /// <summary>Area Editor commands switch to that page first, so their dialogs have an owner window.</summary>
    Func<Task> AreaPress(Func<Button> b) => async () =>
    {
        if (_section != Section.Area) await ShowSectionAsync(Section.Area);
        b().RaiseEvent(ClickArgs());
    };
    bool AreaCan(Func<Button> b) => Authoring != null && b().IsEnabled && (b().IsVisible || b() == Authoring.CopyExistingButton);

    public Dictionary<string, ShellCommand> Commands { get; } = new();

    void BuildMenu()
    {
        var a = Authoring!;
        ShellCommand C(string id, ShellCommand c) { Commands[id] = c; return c; }
        Func<bool> loaded = () => a.ShellLoaded && !a.Busy;

        var file = Top("_File",
            C("new", new("_New Area", () => !a.Busy && (!a.ShellLoaded || a.CloseAreaButton.IsEnabled), async () =>
            {
                if (_section != Section.Area) await ShowSectionAsync(Section.Area);
                if (a.ShellLoaded) a.CloseAreaButton.RaiseEvent(ClickArgs());        // the same Close Area (unsaved changes are kept and named)
                if (!a.ShellLoaded) a.FocusNewArea();
            }, G(Key.N))),
            C("copyexisting", new("_Copy Existing Area...", () => AreaCan(() => a.CopyExistingButton), AreaPress(() => a.CopyExistingButton), G(Key.O, KeyModifiers.Control | KeyModifiers.Shift))),
            _openDraftMenu,
            C("import", new("_Import Draft...", () => !a.Busy, async () => { if (_section != Section.Area) await ShowSectionAsync(Section.Area); await a.ImportDraft(); })),
            C("genfloor", new("_Generate Floor from Template...", () => !a.Busy, async () => { if (_section != Section.Area) await ShowSectionAsync(Section.Area); await a.GenerateFloor(); })),
            null,
            C("save", new("_Save Draft", () => AreaCan(() => a.SaveDraftButton), AreaPress(() => a.SaveDraftButton), G(Key.S))),
            C("export", new("_Export to Fedora...", () => AreaCan(() => a.ExportButton), AreaPress(() => a.ExportButton), G(Key.E))),
            C("close", new("C_lose Area", () => AreaCan(() => a.CloseAreaButton), AreaPress(() => a.CloseAreaButton), G(Key.W))),
            null,
            C("exit", new("E_xit", () => true, () => { Close(); return Task.CompletedTask; }, G(Key.Q))));
        var edit = Top("_Edit",
            C("undo", new("_Undo", () => AreaCan(() => Authoring!.UndoButton), AreaPress(() => Authoring!.UndoButton), G(Key.Z))),
            C("redo", new("_Redo", () => AreaCan(() => Authoring!.RedoButton), AreaPress(() => Authoring!.RedoButton), G(Key.Y), G(Key.Z, KeyModifiers.Control | KeyModifiers.Shift))),
            null,
            C("find", new("_Find Room...", () => Authoring!.ShellLoaded && Authoring.FindBox.IsEnabled, async () =>
            {
                if (_section != Section.Area) await ShowSectionAsync(Section.Area);
                Authoring!.FindBox.Focus(); Authoring.FindBox.SelectAll();
            }, G(Key.F))),
            C("delete", new("_Delete Room...", () => AreaCan(() => a.DeleteRoomButton), AreaPress(() => a.DeleteRoomButton), G(Key.Delete))));
        var view = Top("_View",
            C("reset", new("_Reset View", () => AreaCan(() => a.ResetViewButton), AreaPress(() => a.ResetViewButton), G(Key.D0), G(Key.NumPad0))),
            C("zoomin", new("Zoom _In", () => AreaCan(() => a.ZoomInButton), AreaPress(() => a.ZoomInButton), G(Key.OemPlus), G(Key.Add))),
            C("zoomout", new("Zoom _Out", () => AreaCan(() => a.ZoomOutButton), AreaPress(() => a.ZoomOutButton), G(Key.OemMinus), G(Key.Subtract))),
            C("floorup", new("Floor _Up", () => AreaCan(() => a.FloorUpButton), AreaPress(() => a.FloorUpButton), G(Key.PageUp))),
            C("floordown", new("Floor _Down", () => AreaCan(() => a.FloorDownButton), AreaPress(() => a.FloorDownButton), G(Key.PageDown))),
            C("hints", new("Hide _Hints", () => AreaCan(() => a.HintsButton), AreaPress(() => a.HintsButton), G(Key.H), HeaderNow: () => a.HintsHidden ? "Show _Hints" : "Hide _Hints")),
            null,
            C("ready", new("_Tasks", () => true, () => Tab(Section.Ready), G(Key.D1))),
            C("area", new("_Area Editor", () => true, () => Tab(Section.Area), G(Key.D2))),
            C("advanced", new("Ad_vanced", () => true, () => Tab(Section.Advanced), G(Key.D3))),
            C("client", new("_Client", () => true, () => Tab(Section.Client), G(Key.D4))));
        var staff = Top("_Staff",
            C("stafflogin", new("_Log In...", () => Staff == null, async () => await ShowStaff())),
            C("stafftools", new("Staff _Tools...", () => Staff != null, async () => await ShowStaff())),
            C("staffout", new("Log _Out", () => Staff != null, () => { Staff = null; NoteStaff(); return Task.CompletedTask; })));
        var help = Top("_Help",
            C("guide", new("_Quick Guide", () => true, () => ShowHelp("Quick Guide", QuickGuide, false), new KeyGesture(Key.F1))),
            C("keys", new("_Keyboard Shortcuts", () => true, () => ShowHelp("Keyboard Shortcuts", ShortcutList(), false))),
            C("status", new("_Connection and Review Root...", () => true, () => ShowHelp("Connection and Review Root", StatusText(), true))),
            null,
            C("about", new("_About AetherMUD Studio", () => true, () => ShowHelp("About AetherMUD Studio", AboutText, false))));
        _menu.ItemsSource = new[] { file, edit, view, staff, help };
        foreach (var top in new[] { file, edit, view, staff, help }) top.SubmenuOpened += (_, e) => { if (e.Source == top) RefreshMenu(); };
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Bubble);
        // 1.3.1: page buttons name their shortcut in the tooltip
        foreach (var (b, id) in new (Button, string)[] { (a.SaveDraftButton, "save"), (a.ExportButton, "export"), (a.CloseAreaButton, "close"), (a.UndoButton, "undo"),
                 (a.RedoButton, "redo"), (a.DeleteRoomButton, "delete"), (a.ResetViewButton, "reset"), (a.ZoomInButton, "zoomin"), (a.ZoomOutButton, "zoomout"),
                 (a.FloorUpButton, "floorup"), (a.FloorDownButton, "floordown"), (a.HintsButton, "hints"), (a.CopyExistingButton, "copyexisting") })
        {
            var k = Commands[id].Key; if (k == null) continue;
            var old = ToolTip.GetTip(b) as string;
            ToolTip.SetTip(b, (string.IsNullOrEmpty(old) ? "" : old + "  ") + "Shortcut: " + KeyText(k));
            ToolTip.SetShowOnDisabled(b, true);
        }
        RefreshMenu();
    }

    static string KeyText(KeyGesture k) => k.ToString().Replace("OemPlus", "+").Replace("OemMinus", "-").Replace("D0", "0").Replace("D1", "1").Replace("D2", "2").Replace("D3", "3").Replace("PageUp", "PgUp").Replace("PageDown", "PgDn");

    /// <summary>1.3.1 Help > Keyboard Shortcuts: generated from the live command table, so it never drifts.</summary>
    public string ShortcutList() => string.Join("\n", Commands.Values.Where(c => c.Key != null)
        .Select(c => $"{KeyText(c.Key!) + (c.AltKey != null ? " or " + KeyText(c.AltKey) : ""),-28}{(c.HeaderNow?.Invoke() ?? c.Header).Replace("_", "")}"));

    /// <summary>The tab buttons' own click (ShowSectionAsync), as when the tab is clicked.</summary>
    Task Tab(Section s) { _tabs[s].RaiseEvent(ClickArgs()); return Task.CompletedTask; }

    MenuItem Top(string header, params object?[] items)
    {
        var top = new MenuItem { Header = header };
        var list = new List<Control>();
        foreach (var o in items)
        {
            if (o == null) { list.Add(new Separator()); continue; }
            if (o is MenuItem mi) { list.Add(mi); continue; }
            var c = (ShellCommand)o;
            var item = new MenuItem { Header = c.Header, InputGesture = c.Key };
            item.Click += async (_, _) => await Run(c);
            _menuItems.Add((item, c)); list.Add(item);
        }
        top.ItemsSource = list;
        return top;
    }

    /// <summary>Menu state from the real state: called when a menu opens (and by the self-test).</summary>
    public void RefreshMenu()
    {
        foreach (var (item, c) in _menuItems)
        {
            item.IsEnabled = c.Can();
            if (c.HeaderNow != null) item.Header = c.HeaderNow();
        }
        var a = Authoring!;
        var names = a.Busy ? new List<string>() : a.DraftNames();
        _openDraftMenu.ItemsSource = names.Count == 0
            ? new List<Control> { new MenuItem { Header = "(no local drafts)", IsEnabled = false } }
            : names.Select(n =>
            {
                var mi = new MenuItem { Header = n };
                mi.Click += async (_, _) => await OpenDraftNamed(n);
                return (Control)mi;
            }).ToList();
        _openDraftMenu.IsEnabled = !a.Busy;
    }

    /// <summary>File > Open Draft > name: choose it in the start page's list and press Open Draft (same code).</summary>
    public async Task OpenDraftNamed(string name)
    {
        var a = Authoring!;
        if (a.Busy) return;
        if (_section != Section.Area) await ShowSectionAsync(Section.Area);
        a.ChooseDraft(name);
        a.OpenDraftButton.RaiseEvent(ClickArgs());
    }

    public async Task Run(ShellCommand c)
    {
        if (!c.Can()) return;              // a shortcut for a disabled command does nothing, like the disabled button
        await c.Press();
        RefreshMenu();
    }

    void OnShortcut(object? s, KeyEventArgs e)
    {
        if (e.Handled) return;             // a text box that used the key (Ctrl+Z in a field, Ctrl+Delete) keeps it
        foreach (var c in Commands.Values)
            if (c.Key?.Matches(e) == true || c.AltKey?.Matches(e) == true)
            {
                e.Handled = true;
                _ = Run(c);
                return;
            }
    }

    // ------------------------------------------------------------------ Help
    const string QuickGuide =
        "Tasks (Ctrl+1)\n" +
        "  The tests the owner should run now. Run This, Run All, View Result. Runs use an isolated test game.\n\n" +
        "Area Editor (Ctrl+2)\n" +
        "  New Area (Ctrl+N): name it, then paint rooms on the grid. Click a room to describe it.\n" +
        "  Copy Existing Area (Ctrl+Shift+O): copy a hand-written area into a new review draft. The originals are only read.\n" +
        "  Save Draft (Ctrl+S) keeps the draft on this computer. Export to Fedora (Ctrl+E) writes only /domains/review/<area>/\n" +
        "  after showing what changes. Export is not approval and not promotion. Then Test This Area.\n" +
        "  Map: Zoom In (Ctrl++), Zoom Out (Ctrl+-), Reset View (Ctrl+0), Floor Up (Ctrl+PgUp), Floor Down (Ctrl+PgDn).\n" +
        "  Right-drag pans the map. Undo (Ctrl+Z), Redo (Ctrl+Y), Delete Room (Ctrl+Del, asks first).\n\n" +
        "Advanced (Ctrl+3)\n" +
        "  One suite with its history, and the 0.8 sandbox editor.\n\n" +
        "Staff\n" +
        "  Log In opens the Staff tab. In the Client tab, type studio login, then enter that character and the code.\n" +
        "  Studio shows the rank the server returns and only the tools that rank has. It never asks for a password.\n\n" +
        "In a text box, Ctrl+Z and Ctrl+Y undo typing in that box.";

    string AboutText =>
        $"AetherMUD Studio {StudioVersion}\n\n" +
        "Area authoring and test runs for AetherMUD, over SSH to the Fedora development machine.\n" +
        "Exports go only to /domains/review/. Nothing is installed, reloaded or restarted from Studio.\n\n" +
        $".NET {Environment.Version}";

    string StatusText() =>
        "Connection: " + _connLine.Text + "\n" +
        (ConnectionError is { Length: > 0 } err && !_connected ? "Last error: " + AetherMUDStudio.Core.EndpointPrivacy.ScrubConnectionText(err, _profile.Host) + "\n" : "") +
        (AetherMUDStudio.Core.EndpointPrivacy.ShouldMask(_profile.Host) ? "The address is not shown here. Connection Settings on Tasks shows it on request.\n\n" : "\n") +
        Authoring!.RootStatus;

    async Task ShowHelp(string title, string text, bool withCheck)
    {
        var body = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas, Cascadia Mono, DejaVu Sans Mono, monospace"), FontSize = 12 };
        var w = new Window { Title = title, Width = 760, SizeToContent = SizeToContent.Height, MaxHeight = 700, Background = Palette.Window, WindowStartupLocation = WindowStartupLocation.CenterOwner, CanResize = false, Icon = Icon };
        var close = new Button { Content = "Close", Padding = new Thickness(14, 6) };
        close.Click += (_, _) => w.Close();
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (withCheck)
        {
            var check = new Button { Content = "Check Review Root Now", Padding = new Thickness(14, 6), IsEnabled = _connected, Tag = "check-root" };
            ToolTip.SetTip(check, "Read only: asks Fedora whether /domains/review exists. Nothing is created.");
            check.Click += async (_, _) => { check.IsEnabled = false; var r = await Authoring!.CheckRootNow(); body.Text = StatusText().Replace(Authoring.RootStatus, r); check.IsEnabled = _connected; };
            row.Children.Add(check);
        }
        row.Children.Add(close);
        var p = new StackPanel { Spacing = 12, Margin = new Thickness(18) };
        p.Children.Add(new ScrollViewer { Content = body, MaxHeight = 560 }); p.Children.Add(row);
        w.Content = p;
        HelpWindow = w; HelpText = body;
        if (SelfTesting) { w.Show(this); return; }        // the self-test reads and closes it
        await w.ShowDialog(this);
        HelpWindow = null; HelpText = null;
    }

    // ------------------------------------------------------------------ icon
    /// <summary>The application icon, generated at build time from Assets/studio-icon.svg (see the .csproj).</summary>
    static WindowIcon? LoadIcon()
    {
        using var s = typeof(MainWindow).Assembly.GetManifestResourceStream("AetherMUDStudio.studio-icon.ico");
        return s == null ? null : new WindowIcon(s);
    }

    // ------------------------------------------------------------------ self-test (--selftest-shell, inside the Area Editor run)
    public async Task<List<(string, bool, string)>> MenuSelfTest(AreaAuthoringView v, Func<string, Task> snap)
    {
        var res = new List<(string, bool, string)>();
        void Check(string n, bool ok, string d = "") => res.Add((n, ok, d));
        async Task Key(Key k, KeyModifiers m = KeyModifiers.Control) { RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = k, KeyModifiers = m, Source = this }); await Task.Delay(250); }
        async Task Menu(string id) { var mi = _menuItems.First(x => x.Cmd == Commands[id]).Item; RefreshMenu(); mi.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); await Task.Delay(250); }
        MenuItem Item(string id) => _menuItems.First(x => x.Cmd == Commands[id]).Item;
        string Headers(MenuItem top) => string.Join("|", ((IEnumerable<Control>)top.ItemsSource!).OfType<MenuItem>().Select(x => (x.Header?.ToString() ?? "").Replace("_", "")));
        var tops = ((IEnumerable<MenuItem>)_menu.ItemsSource!).ToList();

        Check("M01 a menu bar with File, Edit, View, Staff and Help holds the listed commands, with shortcuts shown",
            tops.Select(t => t.Header?.ToString()).SequenceEqual(new[] { "_File", "_Edit", "_View", "_Staff", "_Help" }) &&
            Headers(tops[0]) == "New Area|Copy Existing Area...|Open Draft|Import Draft...|Generate Floor from Template...|Save Draft|Export to Fedora...|Close Area|Exit" &&
            Headers(tops[1]) == "Undo|Redo|Find Room...|Delete Room..." &&
            Headers(tops[2]) == "Reset View|Zoom In|Zoom Out|Floor Up|Floor Down|" + (v.HintsHidden ? "Show Hints" : "Hide Hints") + "|Tasks|Area Editor|Advanced|Client" &&
            Headers(tops[3]) == "Log In...|Staff Tools...|Log Out" &&
            Headers(tops[4]) == "Quick Guide|Keyboard Shortcuts|Connection and Review Root...|About AetherMUD Studio" &&
            new[] { "new", "save", "export", "close", "undo", "redo", "reset", "zoomin", "zoomout", "floorup", "floordown", "ready", "area", "advanced", "guide", "find" }.All(id => Item(id).InputGesture != null),
            string.Join(" / ", tops.Select(Headers)));

        // an area is open (U23's copy): the menu follows the buttons
        RefreshMenu();
        var pairs = new (string Id, Button B)[] { ("save", v.SaveDraftButton), ("export", v.ExportButton), ("close", v.CloseAreaButton), ("undo", v.UndoButton), ("redo", v.RedoButton),
            ("delete", v.DeleteRoomButton), ("reset", v.ResetViewButton), ("zoomin", v.ZoomInButton), ("zoomout", v.ZoomOutButton), ("floorup", v.FloorUpButton), ("floordown", v.FloorDownButton) };
        var mismatch = pairs.Where(p => Item(p.Id).IsEnabled != (p.B.IsEnabled && p.B.IsVisible)).Select(p => p.Id).ToList();
        Check("M02 with an area open each menu item is enabled exactly when its toolbar or inspector button is",
            v.ShellLoaded && mismatch.Count == 0 && Item("save").IsEnabled && Item("reset").IsEnabled, "mismatch: " + string.Join(",", mismatch));

        // Undo from the menu runs the same code as the Undo button
        var room = v.Draft!.Model.Rooms.First(r => !r.ReadOnly && r.Preserved != null);
        v.TestSelect(room.Id);
        var before = room.Long; v.LongBox.Text = before + " (menu test)";      // a field U23 did not type in: typing in one field coalesces into one undo step
        RefreshMenu(); var undoOn = Item("undo").IsEnabled;
        await Menu("undo");
        var after = v.Draft.Model.Rooms.Single(r => r.Id == room.Id).Long;
        Check("M03 Edit > Undo is enabled after a change and undoes it the way the Undo button does", undoOn && after == before && v.StatusText == "Undone.", $"{undoOn} '{after}' {v.StatusText}");

        await Key(Avalonia.Input.Key.S);
        Check("M04 Ctrl+S saves the draft (the Save Draft button's message)", v.StatusText.StartsWith("Draft saved on this computer") && !v.ShellDirty, v.StatusText);

        // Reset View: zoom and scroll only
        var floor = v.Floor; var json = System.Text.Json.JsonSerializer.Serialize(v.Draft.Model, AetherMUDStudio.Core.SandboxRules.Json); var dirty = v.ShellDirty;
        v.TestSetView(2.0, new Vector(400, 300)); await Task.Delay(200);
        var zoomedOk = Math.Abs(v.Zoom - 2.0) < 1e-9;
        await Menu("reset"); await Task.Delay(200);
        var off = v.ViewOffset; var vp = v.ViewSize;
        var boxes = v.Map.Children.OfType<Border>().Where(b => (b.Tag as string ?? "").StartsWith("room:")).ToList();
        var allIn = boxes.Count > 0 && boxes.All(b => Canvas.GetLeft(b) >= off.X - 0.5 && Canvas.GetLeft(b) + b.Width <= off.X + vp.Width + 0.5 &&
                                                       Canvas.GetTop(b) >= off.Y - 0.5 && Canvas.GetTop(b) + b.Height <= off.Y + vp.Height + 0.5);
        Check("M05 View > Reset View restores zoom 100% and brings every drawn room into view; the draft, its saved state and the floor are unchanged",
            zoomedOk && Math.Abs(v.Zoom - 1) < 1e-9 && allIn && v.Floor == floor && v.ShellDirty == dirty &&
            System.Text.Json.JsonSerializer.Serialize(v.Draft.Model, AetherMUDStudio.Core.SandboxRules.Json) == json && v.StatusText.StartsWith("View reset"),
            $"zoom {v.Zoom}, offset {off}, viewport {vp}, {boxes.Count} room box(es), floor {v.Floor}/{floor}");
        v.TestSetView(1.6, new Vector(250, 120)); await Task.Delay(150);
        await Key(Avalonia.Input.Key.D0);
        var resetKey = Math.Abs(v.Zoom - 1) < 1e-9 && v.Floor == floor;
        v.ResetViewButton.RaiseEvent(ClickArgs()); await Task.Delay(150);
        Check("M06 Ctrl+0 and the Reset View toolbar button do the same", resetKey && Math.Abs(v.Zoom - 1) < 1e-9 && v.Floor == floor && v.AllButtons.Contains(v.ResetViewButton), $"zoom {v.Zoom}");
        await snap("menu-1-area-reset-view");

        await Key(Avalonia.Input.Key.OemPlus); var zIn = v.Zoom;
        await Key(Avalonia.Input.Key.OemMinus); var zOut = v.Zoom;
        await Key(Avalonia.Input.Key.PageUp); var up = v.Floor;
        await Key(Avalonia.Input.Key.PageDown); var down = v.Floor;
        Check("M07 Ctrl++ / Ctrl+- zoom like + and -, Ctrl+PgUp / Ctrl+PgDn change the floor like Floor + and Floor -",
            Math.Abs(zIn - 1.25) < 1e-9 && Math.Abs(zOut - 1) < 1e-9 && up == floor + 1 && down == floor, $"{zIn} {zOut} {up} {down}");

        var hintBefore = v.HintsHidden;
        await Key(Avalonia.Input.Key.H); var toggled = v.HintsHidden; RefreshMenu(); var header = Item("hints").Header?.ToString();
        await Menu("hints");
        Check("M08 View > Hide Hints and Ctrl+H toggle the hint line (the menu names the current action)",
            toggled != hintBefore && header == (toggled ? "Show _Hints" : "Hide _Hints") && v.HintsHidden == hintBefore, $"{hintBefore} {toggled} {header}");

        await Key(Avalonia.Input.Key.D1); var s1 = _section;
        await Key(Avalonia.Input.Key.D3); var s3 = _section;
        await Menu("area"); var s2 = _section;
        Check("M09 View and Ctrl+1/2/3 switch between Tasks, Area Editor and Advanced through the tabs",
            s1 == Section.Ready && s3 == Section.Advanced && s2 == Section.Area && _page.Content == Authoring, $"{s1} {s3} {s2}");

        // Close Area, then the menu with no area open
        var area = v.Draft.Model.Area;
        await Key(Avalonia.Input.Key.W);
        RefreshMenu();
        var offWhenClosed = new[] { "save", "export", "close", "undo", "redo", "delete", "reset", "zoomin", "zoomout", "floorup", "floordown", "hints" }.Where(id => Item(id).IsEnabled).ToList();
        var drafts = ((IEnumerable<Control>)_openDraftMenu.ItemsSource!).OfType<MenuItem>().Select(x => x.Header?.ToString()).ToList();
        Check("M10 Ctrl+W closes the area like Close Area; with no area open the area commands are disabled; New Area, Copy Existing Area and Open Draft stay available",
            v.StartVisible && !v.ShellLoaded && offWhenClosed.Count == 0 && Item("new").IsEnabled && Item("copyexisting").IsEnabled && drafts.Contains(area),
            $"still enabled: {string.Join(",", offWhenClosed)}; drafts {string.Join(",", drafts)}");
        await Key(Avalonia.Input.Key.S);
        Check("M11 a shortcut for a disabled command does nothing (Ctrl+S with no area open)", !v.ShellLoaded && !v.StatusText.StartsWith("Draft saved"), v.StatusText);
        await snap("menu-2-no-area");

        await OpenDraftNamed(area); await Task.Delay(250);
        Check("M12 File > Open Draft > name opens that local draft through the Open Draft button", v.EditorVisible && v.Draft?.Model.Area == area, v.StatusText);
        await Key(Avalonia.Input.Key.N);
        Check("M13 File > New Area (Ctrl+N) closes the open area like Close Area and puts the cursor in the Area name box", v.StartVisible && !v.ShellLoaded && v.NewAreaFocused, v.StatusText);

        await Menu("about");
        var about = HelpText?.Text ?? ""; HelpWindow?.Close(); await Task.Delay(200);
        await Menu("status");
        var status = HelpText?.Text ?? "";
        var checkBtn = HelpWindow?.GetLogicalDescendants().OfType<Button>().FirstOrDefault(b => (b.Tag as string) == "check-root");
        await snap("menu-3-status");
        HelpWindow?.Close(); await Task.Delay(200);
        await Menu("guide");
        var guide = HelpText?.Text ?? ""; HelpWindow?.Close(); await Task.Delay(200);
        var host = _profile.Host;
        Check("M14 Help shows the quick guide, the version, and the connection and review-root status without the Fedora address when it is an IP (1.8.4)",
            about.Contains("AetherMUD Studio " + StudioVersion) && status.StartsWith("Connection: " + _connLine.Text) && status.Contains("Review root /domains/review:") &&
            checkBtn != null && guide.Contains("Reset View (Ctrl+0)") && (host == "" || !AetherMUDStudio.Core.EndpointPrivacy.ShouldMask(host) || !(status + about + guide).Contains(host, StringComparison.OrdinalIgnoreCase)),
            status.Replace("\n", " | "));
        Check("M15 the window carries the Studio icon (built from Assets/studio-icon.svg)", Icon != null && LoadIcon() != null);

        // 1.3.1
        await OpenDraftNamed(area); await Task.Delay(250);
        var gate = v.Draft!.Model.Rooms.FirstOrDefault(r => r.Id == "gate");
        if (gate != null) v.TestSelect("gate");
        var exitsN = gate?.Exits.Count ?? -1;
        var listOk = v.ExitsList.MaxHeight is double.PositiveInfinity || double.IsNaN(v.ExitsList.MaxHeight);
        Check("M16 the inspector exit list has no height cap and is labelled Exits (N) with the room's exit count",
            gate != null && v.ExitsLabel == $"Exits ({exitsN})" && listOk && v.ItemsLabel.EndsWith($"({gate.Items.Count})"), $"{v.ExitsLabel} | {v.ItemsLabel} | max {v.ExitsList.MaxHeight}");
        var json2 = System.Text.Json.JsonSerializer.Serialize(v.Draft.Model, AetherMUDStudio.Core.SandboxRules.Json);
        v.TestSelect("gate");
        await Key(Avalonia.Input.Key.F);
        var focused = v.FindBox.IsFocused;
        v.FindBox.Text = "hall"; v.FindRoom(v.FindBox.Text);
        var foundHall = v.Draft.ByKey(v.SelectedKey)?.Id;
        v.FindRoom("OLD"); var first = v.Draft.ByKey(v.SelectedKey)?.Id; v.FindRoom("OLD"); var second = v.Draft.ByKey(v.SelectedKey)?.Id;
        v.FindRoom("no such room zz"); var none = v.StatusText;
        Check("M17 Edit > Find Room (Ctrl+F) focuses the search box; Enter selects a matching room by ID or short (case-insensitive), again cycles matches; no match says so; the draft is unchanged",
            focused && foundHall == "hall" && first != null && second != null && first != second && none.StartsWith("No room") &&
            System.Text.Json.JsonSerializer.Serialize(v.Draft.Model, AetherMUDStudio.Core.SandboxRules.Json) == json2, $"{focused} {foundHall} {first} {second} | {none}");
        await Menu("keys"); var keys = HelpText?.Text ?? ""; HelpWindow?.Close(); await Task.Delay(200);
        Check("M18 Help > Keyboard Shortcuts lists every shortcut from the command table",
            Commands.Values.Where(c => c.Key != null).All(c => keys.Contains(KeyText(c.Key!))) && keys.Contains("Ctrl+F") && keys.Contains("Reset View"), keys.Replace("\n", " | "));
        Check("M19 page buttons name their shortcut in the tooltip", (ToolTip.GetTip(v.SaveDraftButton) as string ?? "").Contains("Shortcut: Ctrl+S") && (ToolTip.GetTip(v.ExportButton) as string ?? "").Contains("Writes only") && (ToolTip.GetTip(v.ExportButton) as string ?? "").Contains("Ctrl+E"));
        CaptureLayout();
        var lay = _layout.LastDraft;
        await Key(Avalonia.Input.Key.W);
        v.PreselectDraft(lay);
        Check("M20 the last opened draft is remembered in layout.json and preselected on the start page", lay == area && v.SelectedDraft == area, $"'{lay}' '{v.SelectedDraft}'");
        return res;
    }
}
