using System.Text.Json;
using System.Text.Json.Nodes;
using AetherMUDStudio.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AetherMUDStudio.Desktop;

/// <summary>Area Editor page (0.8.0): sandbox areas under /domains/sandbox only. Open or create an area,
/// add rooms, edit them, connect exits (standard, vertical, in/out, custom; one-way or with a reverse for
/// standard pairs), save to staging, review, run the isolated load check, publish on explicit
/// confirmation, then copy the update commands and goto path. Studio never reloads anything in the game.
/// Only Studio-generated rooms are editable; others are shown read-only with the reason.</summary>
public sealed class SandboxEditorView : UserControl
{
    const int CellW = 150, CellH = 90, BoxW = 124, BoxH = 60;
    static readonly Dictionary<string, (int Dx, int Dy)> Planar = new()
    {
        ["north"] = (0, -1), ["south"] = (0, 1), ["east"] = (1, 0), ["west"] = (-1, 0),
        ["northeast"] = (1, -1), ["northwest"] = (-1, -1), ["southeast"] = (1, 1), ["southwest"] = (-1, 1),
    };

    readonly MainWindow _main;
    readonly TextBox _area = new() { Watermark = "area name, e.g. myarea or town/upper", MinWidth = 240 };
    readonly Button _open = Btn("Open or Create"), _save = Btn("Save to Staging"), _review = Btn("Review Changes"), _check = Btn("Check in Isolated Driver"),
                    _publish = Btn("Publish..."), _copyUpdate = Btn("Copy Update Commands"), _copyGoto = Btn("Copy Goto Path"), _provision = Btn("Provision Sandbox Root...");
    readonly ListBox _rooms = new() { MinHeight = 160 };
    readonly TextBox _newId = new() { Watermark = "new room ID (e.g. hall)", MinWidth = 150 };
    readonly Button _add = Btn("Add Room");
    readonly ComboBox _floor = new() { MinWidth = 90 };
    readonly Canvas _canvas = new() { Background = Palette.Canvas };
    // room editor
    readonly TextBlock _roomTitle = new() { FontSize = 15, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _roomNote = new() { TextWrapping = TextWrapping.Wrap, Foreground = Palette.Warn };
    readonly TextBox _id = new(), _short = new(), _x = new() { Width = 60 }, _y = new() { Width = 60 }, _z = new() { Width = 60 };
    readonly TextBox _long = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 120 };
    readonly ComboBox _light = new() { ItemsSource = new[] { "0 dark", "1 dim", "2 lit", "3 bright" }, MinWidth = 110 };
    readonly CheckBox _indoors = new() { Content = "Indoors" }, _noAttack = new() { Content = "No attack" }, _noMagic = new() { Content = "No magic" }, _noTeleport = new() { Content = "No teleport" };
    readonly ListBox _exits = new() { MinHeight = 70 };
    readonly Button _removeExit = Btn("Remove Selected Exit");
    readonly ComboBox _dir = new() { ItemsSource = SandboxRules.Standard.Concat(new[] { "(custom name)" }).ToList(), MinWidth = 130, SelectedIndex = 0 };
    readonly TextBox _custom = new() { Watermark = "custom exit name (one word)", MinWidth = 150 };
    readonly ComboBox _destRoom = new() { MinWidth = 150 };
    readonly TextBox _destPath = new() { Watermark = "or a full path, e.g. /domains/Praxis/n_centre1", MinWidth = 260 };
    readonly CheckBox _reverse = new() { Content = "Also add the reverse exit (standard directions, rooms of this area only)", IsChecked = true };
    readonly Button _addExit = Btn("Add Exit");
    readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    readonly TextBox _detail = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 90,
        FontFamily = new FontFamily("Consolas, Cascadia Mono, DejaVu Sans Mono, monospace"), FontSize = 12 };
    public ColumnDefinition SideColumn { get; } = new(new GridLength(LayoutSettings.DefAreaSide));

    SandboxAreaModel? _model;
    SandboxRoom? _sel;
    bool _dirty, _busy, _loadingFields;
    int _shownFloor;
    List<string> _updates = new();
    string _goto = "";

    public SandboxEditorView(MainWindow main)
    {
        _main = main;
        _open.Click += async (_, _) => await Open();
        _save.Click += async (_, _) => await SaveFromShell();
        _review.Click += async (_, _) => await Review();
        _check.Click += async (_, _) => { if (_model != null) { Status("Starting the isolated load check (suite studio-area). The result opens under Advanced.", Palette.Info); await _main.StartSuiteFromEditor(SandboxService.CheckSuite); } };
        _publish.Click += async (_, _) => await Publish();
        _provision.Click += async (_, _) => await Provision();
        _copyUpdate.Click += async (_, _) => await Copy(string.Join("\n", _updates), $"{_updates.Count} update command(s) copied. Type them in the game yourself.");
        _copyGoto.Click += async (_, _) => await Copy("goto " + _goto, $"'goto {_goto}' copied.");
        _add.Click += (_, _) => AddRoom();
        _rooms.SelectionChanged += (_, _) => { if (_rooms.SelectedItem is SandboxRoom r && r != _sel) Select(r); };
        _floor.SelectionChanged += (_, _) => { if (_floor.SelectedItem is int f) { _shownFloor = f; Redraw(); } };
        _addExit.Click += (_, _) => AddExit();
        _removeExit.Click += (_, _) => RemoveExit();
        _dir.SelectionChanged += (_, _) => _custom.IsEnabled = _dir.SelectedItem as string == "(custom name)";
        _canvas.PointerPressed += CanvasPressed;
        foreach (var t in new[] { _id, _short, _long, _x, _y, _z }) t.TextChanged += (_, _) => FieldsChanged();
        _light.SelectionChanged += (_, _) => FieldsChanged();
        foreach (var c in new[] { _indoors, _noAttack, _noMagic, _noTeleport }) c.IsCheckedChanged += (_, _) => FieldsChanged();
        _rooms.ItemTemplate = new FuncDataTemplate<SandboxRoom>((r, _) => new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Text = r == null ? "" : $"{r.Id}{(r.Changed ? " *" : "")}   [{r.State}{(r.ReadOnly && r.State != "read-only" ? ", read-only" : "")}]   floor {r.Floor}",
            Foreground = r?.ReadOnly == true ? Palette.Muted : Palette.Text,
        });
        _exits.ItemTemplate = new FuncDataTemplate<SandboxExit>((e, _) => new TextBlock { Text = e == null ? "" : $"{e.Direction} -> {e.Destination}", TextWrapping = TextWrapping.Wrap });
        _custom.IsEnabled = false;
        Content = Layout();
        Status("Type an area name and press Open or Create. Rooms are written only below /domains/sandbox.", Palette.Muted);
        UpdateButtons();
    }

    static Button Btn(string t) => new() { Content = t, Padding = new Thickness(10, 5) };
    static TextBlock H(string t) => new() { Text = t, FontSize = 15, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 2) };
    static TextBlock L(string t) => new() { Text = t, FontSize = 12, Foreground = Palette.Muted, Margin = new Thickness(0, 4, 0, 0) };
    static StackPanel Row(params Control[] c) { var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 }; foreach (var x in c) p.Children.Add(x); return p; }

    Control Layout()
    {
        var top = new WrapPanel { Margin = new Thickness(12, 10, 12, 4) };
        foreach (var c in new Control[] { new TextBlock { Text = "/domains/sandbox/", VerticalAlignment = VerticalAlignment.Center }, _area, _open, _save, _review, _check, _publish, _copyUpdate, _copyGoto, _provision })
        { c.Margin = new Thickness(0, 0, 6, 6); top.Children.Add(c); }

        var left = new StackPanel { Spacing = 4, Margin = new Thickness(12, 4, 6, 12) };
        left.Children.Add(H("Rooms"));
        left.Children.Add(_rooms);
        left.Children.Add(Row(_newId, _add));
        left.Children.Add(L("New rooms go to the selected empty map cell, or next to the selected room."));
        left.Children.Add(Row(new TextBlock { Text = "Map floor:", VerticalAlignment = VerticalAlignment.Center }, _floor));
        var map = new ScrollViewer { Content = _canvas, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, MinHeight = 260 };
        left.Children.Add(map);
        left.Children.Add(L("Lines: compass exits on this floor. Other exits (up, down, in, out, custom, other floors or areas) are listed in the room box."));

        var ed = new StackPanel { Spacing = 3, Margin = new Thickness(6, 4, 12, 12) };
        ed.Children.Add(_roomTitle); ed.Children.Add(_roomNote);
        ed.Children.Add(L("Room ID (file name; only for rooms not saved yet)")); ed.Children.Add(_id);
        ed.Children.Add(L("Short description (one line)")); ed.Children.Add(_short);
        ed.Children.Add(L("Long description (shown on look; no NPCs or items here)")); ed.Children.Add(_long);
        ed.Children.Add(L("Properties")); ed.Children.Add(Row(new TextBlock { Text = "Light", VerticalAlignment = VerticalAlignment.Center }, _light, _indoors));
        ed.Children.Add(Row(_noAttack, _noMagic, _noTeleport));
        ed.Children.Add(L("Map position (X, Y, floor)")); ed.Children.Add(Row(_x, _y, _z));
        ed.Children.Add(H("Exits"));
        ed.Children.Add(_exits); ed.Children.Add(_removeExit);
        ed.Children.Add(L("Add an exit: direction or custom name, then a room of this area or a full path"));
        ed.Children.Add(Row(_dir, _custom));
        ed.Children.Add(Row(_destRoom, _destPath));
        ed.Children.Add(_reverse); ed.Children.Add(_addExit);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star)); body.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(6))); body.ColumnDefinitions.Add(SideColumn);
        body.Children.Add(new ScrollViewer { Content = left });
        var split = new GridSplitter { Background = Palette.Divider, ResizeDirection = GridResizeDirection.Columns }; Grid.SetColumn(split, 1); body.Children.Add(split);
        var right = new ScrollViewer { Content = ed }; Grid.SetColumn(right, 2); body.Children.Add(right);

        var bottom = new StackPanel { Spacing = 4, Margin = new Thickness(12, 0, 12, 10) };
        bottom.Children.Add(_status);
        bottom.Children.Add(new Expander { Header = "Details (staging results, review diff)", Content = new Panel { Height = 200, Children = { _detail } }, HorizontalAlignment = HorizontalAlignment.Stretch });

        var root = new DockPanel();
        DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
        DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);
        root.Children.Add(body);
        return root;
    }

    // ------------------------------------------------------------------ shell interface
    public bool ShellLoaded => _model != null;
    public bool ShellDirty => _dirty;
    public bool ShellBusy => _busy;
    public string ShellArea => _model == null ? "" : "domains/sandbox/" + _model.Area;

    void Status(string t, IBrush c) { _status.Text = t; _status.Foreground = c; }
    void UpdateButtons()
    {
        var loaded = _model != null;
        _open.IsEnabled = !_busy;
        _save.IsEnabled = !_busy && loaded && _dirty;
        _review.IsEnabled = _check.IsEnabled = !_busy && loaded && !_dirty;
        _publish.IsEnabled = !_busy && loaded && !_dirty && _model!.RootExists;
        _provision.IsVisible = loaded && !_model!.RootExists;
        _copyUpdate.IsEnabled = _updates.Count > 0; _copyGoto.IsEnabled = _goto != "";
        _add.IsEnabled = loaded && !_busy;
        var editable = _sel != null && !_sel.ReadOnly && !_busy;
        foreach (var c in new Control[] { _short, _long, _light, _indoors, _noAttack, _noMagic, _noTeleport, _x, _y, _z, _addExit, _removeExit, _dir, _destRoom, _destPath, _reverse })
            c.IsEnabled = editable;
        _custom.IsEnabled = editable && _dir.SelectedItem as string == "(custom name)";
        _id.IsEnabled = editable && _sel!.State == "new" && _sel.BaseSource == "";
        ToolTip.SetTip(_publish, _model != null && !_model.RootExists ? "The sandbox root does not exist yet: Provision Sandbox Root first." : _dirty ? "Save to staging and run the isolated load check first." : "Publish the checked staged files to /domains/sandbox.");
        ToolTip.SetShowOnDisabled(_publish, true);
    }

    async Task Copy(string text, string done)
    {
        var cb = MainWindow.DialogOwner(this, _main)?.Clipboard;
        if (cb == null || text.Length == 0) return;
        await cb.SetTextAsync(text); Status(done, Palette.Ok);
    }

    static string Why(RemoteResult r)
    {
        try { if (JsonNode.Parse(r.Stdout)?["error"] is { } e) return e.ToString(); } catch { }
        var s = (r.Message + " " + r.Stderr).Trim();
        return s.Length > 0 ? s : "no answer (exit " + r.ExitCode + ")";
    }

    // ------------------------------------------------------------------ open, save, review
    async Task Open()
    {
        if (_dirty && _model != null) { Status("You have unsaved changes. Save to Staging first, or press Open again to discard them.", Palette.Warn); _dirty = false; UpdateButtons(); return; }
        if (!_main.Connected) { Status("Not connected to Fedora. See Tasks (Retry or Connection Settings).", Palette.Error); return; }
        var area = (_area.Text ?? "").Trim().Trim('/');
        if (area.StartsWith("domains/sandbox/")) area = area["domains/sandbox/".Length..];
        if (!SandboxRules.ValidArea(area)) { Status("Area name: 1 to 4 lowercase names of letters, digits and _, for example myarea or town/upper.", Palette.Error); return; }
        _busy = true; UpdateButtons(); Status($"Loading /domains/sandbox/{area} ...", Palette.Info);
        try
        {
            var r = await _main.Remote.SbLoad(area);
            SandboxAreaModel? m = null;
            try { m = JsonSerializer.Deserialize<SandboxAreaModel>(r.Stdout, SandboxRules.Json); } catch (JsonException) { }
            if (m == null || r.ExitCode != 0) { Status("Could not load: " + Why(r), Palette.Error); return; }
            _model = m; _dirty = false; _updates = new(); _goto = "";
            var ro = m.Rooms.Count(x => x.ReadOnly);
            Status($"/domains/sandbox/{m.Area}: {m.Rooms.Count} room(s), {ro} read-only. " + string.Join(" ", m.Messages), m.RootExists ? Palette.Ok : Palette.Warn);
            Refresh(m.Rooms.FirstOrDefault());
        }
        finally { _busy = false; UpdateButtons(); }
    }

    public async Task SaveFromShell()
    {
        if (_model == null) return;
        _busy = true; UpdateButtons(); Status("Staging on Fedora (nothing is published) ...", Palette.Info);
        try
        {
            var r = await _main.Remote.SbSave(JsonSerializer.Serialize(_model, SandboxRules.Json));
            SandboxReport? rep = null;
            try { rep = JsonSerializer.Deserialize<SandboxReport>(r.Stdout, SandboxRules.Json); } catch (JsonException) { }
            if (rep == null) { Status("Save failed: " + Why(r), Palette.Error); return; }
            _detail.Text = string.Join("\n", rep.Files.Select(f => $"{f.Outcome.ToUpperInvariant(),-9} {f.File}  {f.Detail}").Concat(rep.Messages));
            var staged = rep.Files.Count(f => f.Outcome == "staged"); var bad = rep.Files.Count(f => f.Outcome != "staged");
            Status(rep.Passed ? $"Staged {staged} room(s). Next: Review Changes, then Check in Isolated Driver." :
                   $"Staged {staged}; {bad} refused or in conflict (see Details). Nothing was overwritten.", rep.Passed ? Palette.Ok : Palette.Warn);
            if (rep.Passed)
            {
                _dirty = false; var keep = _sel?.Id;
                var re = await _main.Remote.SbLoad(_model.Area);
                try { _model = JsonSerializer.Deserialize<SandboxAreaModel>(re.Stdout, SandboxRules.Json) ?? _model; } catch (JsonException) { }
                Refresh(_model.Rooms.FirstOrDefault(x => x.Id == keep) ?? _model.Rooms.FirstOrDefault());
            }
        }
        finally { _busy = false; UpdateButtons(); }
    }

    async Task<SandboxReport?> Review()
    {
        if (_model == null) return null;
        var r = await _main.Remote.SbReview(_model.Area);
        SandboxReport? rep = null;
        try { rep = JsonSerializer.Deserialize<SandboxReport>(r.Stdout, SandboxRules.Json); } catch (JsonException) { }
        if (rep == null) { Status("Review failed: " + Why(r), Palette.Error); return null; }
        _detail.Text = string.Join("\n", rep.Files.Select(f => $"{f.Outcome.ToUpperInvariant(),-9} /{f.File}  {f.Detail}").Concat(rep.Messages)) + "\n\n" + rep.Diff;
        Status($"Review: {rep.Files.Count(f => f.Outcome == "new")} new, {rep.Files.Count(f => f.Outcome == "changed")} changed, {rep.Files.Count(f => f.Outcome == "unchanged")} unchanged (Details).", Palette.Ok);
        return rep;
    }

    // ------------------------------------------------------------------ publish and provisioning (owner-triggered)
    async Task Publish()
    {
        if (_model == null) return;
        var rev = await Review();
        if (rev == null) return;
        var lr = await _main.Remote.Latest(SandboxService.CheckSuite);
        var last = (lr.Json() as JsonArray)?.FirstOrDefault();
        var run = last?["run_id"]?.ToString() ?? ""; var st = last?["status"]?.ToString() ?? "";
        if (run == "" || st != "success") { Status($"No passing isolated load check yet (latest: {(run == "" ? "none" : run + " " + st)}). Run Check in Isolated Driver after saving.", Palette.Warn); return; }
        var files = rev.Files.Where(f => f.Outcome is "new" or "changed").Select(f => $"  {f.Outcome,-8} /{f.File}").ToList();
        var ok = await Confirm("Publish to the game library",
            $"This writes ONLY into /domains/sandbox/{_model.Area}/ (lib/domains/sandbox/{_model.Area}/ on Fedora).\n\n" +
            $"Checked by run {run}. The server refuses if any staged file changed after that check, or if a live file was edited since it was staged.\n\n" +
            (files.Count > 0 ? "Files:\n" + string.Join("\n", files) : "No new or changed files.") +
            "\n\nNothing is deleted. Nothing is reloaded: afterwards, copy the update commands and type them in the game.", "Publish");
        if (!ok) { Status("Publish cancelled. Nothing was written.", Palette.Muted); return; }
        _busy = true; UpdateButtons();
        try
        {
            var r = await _main.Remote.SbPublish(_model.Area, run);
            SandboxReport? rep = null;
            try { rep = JsonSerializer.Deserialize<SandboxReport>(r.Stdout, SandboxRules.Json); } catch (JsonException) { }
            if (rep == null) { Status("Publish failed: " + Why(r), Palette.Error); return; }
            _detail.Text = string.Join("\n", rep.Files.Select(f => $"{f.Outcome.ToUpperInvariant(),-17} /{f.File}  {f.Detail}").Concat(rep.Messages).Concat(rep.UpdateCommands));
            if (!rep.Passed) { Status(string.Join(" ", rep.Messages), Palette.Error); return; }
            _updates = rep.UpdateCommands; _goto = _sel != null && !_sel.ReadOnly ? SandboxRules.ObjectPath(_model.Area, _sel.Id) : rep.GotoPath;
            Status(string.Join(" ", rep.Messages) + " Use Copy Update Commands, then Copy Goto Path.", Palette.Ok);
        }
        finally { _busy = false; UpdateButtons(); }
    }

    async Task Provision()
    {
        var ok = await Confirm("Provision the sandbox root",
            "Create exactly this one folder in the game library on Fedora:\n\n  /domains/sandbox   (lib/domains/sandbox)\n\n" +
            "Nothing else is created. Studio can never create any other path this way. Area folders inside it are created only when you publish.", "Create /domains/sandbox");
        if (!ok) { Status("Not created.", Palette.Muted); return; }
        var r = await _main.Remote.SbProvisionRoot();
        SandboxReport? rep = null;
        try { rep = JsonSerializer.Deserialize<SandboxReport>(r.Stdout, SandboxRules.Json); } catch (JsonException) { }
        Status(rep == null ? "Provisioning failed: " + Why(r) : string.Join(" ", rep.Messages), rep?.Passed == true ? Palette.Ok : Palette.Error);
        if (rep?.Passed == true && _model != null) { _model.RootExists = true; UpdateButtons(); }
    }

    async Task<bool> Confirm(string title, string text, string yes)
    {
        var owner = MainWindow.DialogOwner(this, _main) as Window;
        if (owner == null) return false;
        var result = false;
        var w = new Window { Title = title, Width = 640, Height = 440, Background = Palette.Window, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var yesB = new Button { Content = yes, Padding = new Thickness(14, 6) }; var noB = new Button { Content = "Cancel", Padding = new Thickness(14, 6) };
        yesB.Click += (_, _) => { result = true; w.Close(); }; noB.Click += (_, _) => w.Close();
        var panel = new DockPanel { Margin = new Thickness(16) };
        var row = Row(yesB, noB); row.HorizontalAlignment = HorizontalAlignment.Right; DockPanel.SetDock(row, Dock.Bottom); panel.Children.Add(row);
        panel.Children.Add(new ScrollViewer { Content = new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap } });
        w.Content = panel;
        await w.ShowDialog(owner);
        return result;
    }

    // ------------------------------------------------------------------ rooms and exits
    void Refresh(SandboxRoom? select)
    {
        if (_model == null) return;
        _rooms.ItemsSource = null; _rooms.ItemsSource = _model.Rooms.OrderBy(r => r.Floor).ThenBy(r => r.Id).ToList();
        var floors = _model.Rooms.Select(r => r.Floor).Append(_shownFloor).Append(0).Distinct().OrderBy(f => f).ToList();
        _floor.ItemsSource = floors; _floor.SelectedItem = select?.Floor ?? _shownFloor;
        _destRoom.ItemsSource = new[] { "(full path)" }.Concat(_model.Rooms.Select(r => r.Id)).ToList(); _destRoom.SelectedIndex = 0;
        Select(select);
    }

    void Select(SandboxRoom? r)
    {
        _sel = r; _loadingFields = true;
        _roomTitle.Text = r == null ? "No room selected" : $"{r.Id}   ({r.State})";
        _roomNote.Text = r?.ReadOnly == true ? "Read-only: " + r.ReadOnlyReason : "";
        _id.Text = r?.Id ?? ""; _short.Text = r?.Short ?? ""; _long.Text = r?.Long ?? "";
        _light.SelectedIndex = r == null ? -1 : Math.Clamp(r.Light, 0, 3);
        _indoors.IsChecked = r?.Indoors; _noAttack.IsChecked = r?.NoAttack; _noMagic.IsChecked = r?.NoMagic; _noTeleport.IsChecked = r?.NoTeleport;
        _x.Text = r?.X.ToString() ?? ""; _y.Text = r?.Y.ToString() ?? ""; _z.Text = r?.Floor.ToString() ?? "";
        _exits.ItemsSource = r?.Exits.ToList();
        if (r != null && _rooms.SelectedItem != r) _rooms.SelectedItem = r;
        if (r != null && r.Floor != _shownFloor) { _shownFloor = r.Floor; _floor.SelectedItem = r.Floor; }
        _loadingFields = false;
        Redraw(); UpdateButtons();
    }

    void FieldsChanged()
    {
        if (_loadingFields || _sel == null || _sel.ReadOnly) return;
        var r = _sel;
        if (_id.IsEnabled && (_id.Text ?? "") != r.Id) r.Id = (_id.Text ?? "").Trim();
        r.Short = _short.Text ?? ""; r.Long = _long.Text ?? "";
        r.Light = _light.SelectedIndex < 0 ? r.Light : _light.SelectedIndex;
        r.Indoors = _indoors.IsChecked == true; r.NoAttack = _noAttack.IsChecked == true; r.NoMagic = _noMagic.IsChecked == true; r.NoTeleport = _noTeleport.IsChecked == true;
        if (int.TryParse(_x.Text, out var x)) r.X = x; if (int.TryParse(_y.Text, out var y)) r.Y = y; if (int.TryParse(_z.Text, out var z)) r.Floor = z;
        r.Changed = true; _dirty = true;
        var problems = SandboxRules.Problems(_model!.Area, r);
        _roomNote.Text = problems.Count > 0 ? string.Join(" ", problems) : "";
        Redraw(); UpdateButtons();
    }

    (int X, int Y)? _emptyCell;
    void AddRoom()
    {
        if (_model == null) return;
        var id = (_newId.Text ?? "").Trim();
        if (!SandboxRules.ValidId(id)) { Status("Room ID: 1 to 41 lowercase letters, digits or _, starting with a letter.", Palette.Error); return; }
        if (_model.Rooms.Any(r => r.Id == id)) { Status($"A room named {id} already exists in this area.", Palette.Error); return; }
        var (x, y) = _emptyCell ?? (_sel != null ? (_sel.X + 1, _sel.Y) : (0, 0));
        while (_model.Rooms.Any(r => r.Floor == _shownFloor && r.X == x && r.Y == y)) x++;
        var room = new SandboxRoom { Id = id, Short = "", Long = "", X = x, Y = y, Floor = _shownFloor, State = "new", Changed = true };
        _model.Rooms.Add(room); _dirty = true; _newId.Text = ""; _emptyCell = null;
        Status($"Added {id}. Fill in the short and long descriptions, then connect exits.", Palette.Ok);
        Refresh(room);
    }

    void AddExit()
    {
        if (_model == null || _sel == null) return;
        var dir = _dir.SelectedItem as string == "(custom name)" ? (_custom.Text ?? "").Trim() : _dir.SelectedItem as string ?? "";
        var dest = _destRoom.SelectedIndex > 0 ? SandboxRules.ObjectPath(_model.Area, (string)_destRoom.SelectedItem!) : (_destPath.Text ?? "").Trim();
        if (dest.EndsWith(".c")) dest = dest[..^2];
        var msg = SandboxRules.Connect(_model, _sel, dir, dest, _reverse.IsChecked == true);
        if (_sel.Changed) _dirty = true;
        Status(msg, msg.Contains("not allowed") || msg.Contains("not a mudlib") || msg.Contains("read-only:") ? Palette.Error : Palette.Ok);
        _exits.ItemsSource = _sel.Exits.ToList(); _rooms.ItemsSource = null; _rooms.ItemsSource = _model.Rooms.OrderBy(r => r.Floor).ThenBy(r => r.Id).ToList(); _rooms.SelectedItem = _sel;
        Redraw(); UpdateButtons();
    }

    void RemoveExit()
    {
        if (_sel == null || _sel.ReadOnly || _exits.SelectedItem is not SandboxExit e) return;
        _sel.Exits.Remove(e); _sel.Changed = true; _dirty = true;
        Status($"Removed {_sel.Id}: {e.Direction}. Exits in other rooms that lead here are not changed.", Palette.Ok);
        _exits.ItemsSource = _sel.Exits.ToList(); Redraw(); UpdateButtons();
    }

    // ------------------------------------------------------------------ offline self-test (--selftest-shell; no SSH)
    public async Task<List<(string Name, bool Ok, string Detail)>> SelfTest(Func<string, Task> snap)
    {
        var res = new List<(string, bool, string)>();
        var hand = new SandboxRoom { Id = "oldhall", Short = "Old hall", Long = "Hand-written.", ReadOnly = true, State = "read-only",
            ReadOnlyReason = "Hand-written room (no Studio marker): opened read-only and never rewritten.", X = 0, Y = 0 };
        _model = new SandboxAreaModel { Area = "demo", RootExists = false, Rooms = { hand } };
        Refresh(hand); await Task.Delay(200);
        res.Add(("E01 a hand-written room is shown read-only: its fields are disabled and the reason is shown",
            !_short.IsEnabled && !_addExit.IsEnabled && (_roomNote.Text ?? "").Contains("Hand-written"), _roomNote.Text ?? ""));
        res.Add(("E02 without the sandbox root, Publish is disabled and Provision Sandbox Root is offered", !_publish.IsEnabled && _provision.IsVisible, ""));
        _emptyCell = (1, 0); _newId.Text = "gate"; AddRoom();
        _short.Text = "A gate"; _long.Text = "An iron gate."; await Task.Delay(100);
        _emptyCell = (1, 1); _newId.Text = "yard"; AddRoom();
        _short.Text = "A yard"; _long.Text = "A muddy yard."; await Task.Delay(100);
        var gate = _model.Rooms.Single(r => r.Id == "gate"); var yard = _model.Rooms.Single(r => r.Id == "yard");
        Select(gate); _dir.SelectedItem = "south"; _destRoom.SelectedItem = "yard"; _reverse.IsChecked = true; AddExit();
        _dir.SelectedItem = "up"; _destRoom.SelectedIndex = 0; _destPath.Text = "/domains/sandbox/demo/tower"; AddExit();
        _dir.SelectedItem = "(custom name)"; _custom.Text = "climb"; _destRoom.SelectedItem = "yard"; AddExit();
        res.Add(("E03 Add Room places new rooms; south with reverse adds yard north; up to an off-floor path and a custom exit are one-way",
            gate.Exits.Any(e => e.Direction == "south") && yard.Exits.Count(e => e.Direction == "north") == 1 && yard.Exits.Count == 1 &&
            gate.Exits.Any(e => e.Direction == "up" && e.Destination == "/domains/sandbox/demo/tower") && gate.Exits.Any(e => e.Direction == "climb") && _dirty,
            string.Join(", ", gate.Exits.Select(e => e.Direction)) + " | yard: " + string.Join(", ", yard.Exits.Select(e => e.Direction))));
        Select(hand); _dir.SelectedItem = "east"; _destRoom.SelectedItem = "gate"; AddExit();
        res.Add(("E04 a read-only room cannot get exits from the editor", hand.Exits.Count == 0, ""));
        Select(gate); _dir.SelectedItem = "(custom name)"; _custom.Text = "climb rope"; AddExit();
        res.Add(("E05 an invalid custom exit name is refused with the reason", (_status.Text ?? "").Contains("not allowed") && !gate.Exits.Any(e => e.Direction == "climb rope"), _status.Text ?? ""));
        res.Add(("E06 unsaved changes enable Save and disable Check and Publish", _save.IsEnabled && !_check.IsEnabled && !_publish.IsEnabled, ""));
        await snap("sandbox-1-editor");
        return res;
    }

    // ------------------------------------------------------------------ map
    void Redraw()
    {
        _canvas.Children.Clear();
        if (_model == null) return;
        var rooms = _model.Rooms.Where(r => r.Floor == _shownFloor).ToList();
        int minX = Math.Min(0, rooms.Select(r => r.X).DefaultIfEmpty(0).Min()) - 1, minY = Math.Min(0, rooms.Select(r => r.Y).DefaultIfEmpty(0).Min()) - 1;
        int maxX = Math.Max(4, rooms.Select(r => r.X).DefaultIfEmpty(0).Max()) + 1, maxY = Math.Max(3, rooms.Select(r => r.Y).DefaultIfEmpty(0).Max()) + 1;
        _origin = (minX, minY);
        _canvas.Width = (maxX - minX + 1) * CellW; _canvas.Height = (maxY - minY + 1) * CellH;
        Point Centre(int x, int y) => new((x - minX) * CellW + CellW / 2.0, (y - minY) * CellH + CellH / 2.0);
        foreach (var r in rooms)
            foreach (var e in r.Exits)
            {
                if (!Planar.ContainsKey(e.Direction)) continue;
                var to = rooms.FirstOrDefault(t => SandboxRules.ObjectPath(_model.Area, t.Id) == e.Destination);
                if (to == null) continue;
                _canvas.Children.Add(new Line { StartPoint = Centre(r.X, r.Y), EndPoint = Centre(to.X, to.Y), Stroke = Palette.Link, StrokeThickness = 2 });
            }
        for (int x = minX; x <= maxX; x++)
            for (int y = minY; y <= maxY; y++)
            {
                var r = rooms.FirstOrDefault(q => q.X == x && q.Y == y);
                var other = r == null ? "" : string.Join(", ", r.Exits.Where(e => !Planar.ContainsKey(e.Direction) || rooms.All(t => SandboxRules.ObjectPath(_model.Area, t.Id) != e.Destination)).Select(e => e.Direction));
                var box = new Border
                {
                    Width = BoxW, Height = BoxH, CornerRadius = new CornerRadius(4),
                    Background = r == null ? Brushes.Transparent : r.ReadOnly ? Palette.RoomReadOnly : r.Changed ? Palette.RoomStaged : r.State == "new" ? Palette.RoomNew : Palette.Room,
                    BorderBrush = r != null && r == _sel ? Palette.Selected : _emptyCell == (x, y) ? Palette.Selected : r == null ? Palette.EmptyCell : Palette.RoomBorder,
                    BorderThickness = new Thickness(r != null && r == _sel || _emptyCell == (x, y) ? 2 : 1),
                    Child = r == null ? null : new TextBlock { Text = r.Id + (other.Length > 0 ? "\n" + other : ""), FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4), Foreground = Palette.Text },
                };
                if (r == null) box.BorderBrush = _emptyCell == (x, y) ? Palette.Selected : new SolidColorBrush(Color.Parse("#333333"));
                Canvas.SetLeft(box, (x - minX) * CellW + (CellW - BoxW) / 2.0); Canvas.SetTop(box, (y - minY) * CellH + (CellH - BoxH) / 2.0);
                _canvas.Children.Add(box);
            }
    }

    (int X, int Y) _origin;
    void CanvasPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_model == null) return;
        var p = e.GetPosition(_canvas);
        int x = (int)(p.X / CellW) + _origin.X, y = (int)(p.Y / CellH) + _origin.Y;
        var r = _model.Rooms.FirstOrDefault(q => q.Floor == _shownFloor && q.X == x && q.Y == y);
        if (r != null) { _emptyCell = null; Select(r); }
        else { _emptyCell = (x, y); Status($"Empty cell {x},{y} on floor {_shownFloor} selected: type an ID and press Add Room.", Palette.Muted); Redraw(); }
    }
}
