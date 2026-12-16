using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AetherMUDStudio.Core;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;

namespace AetherMUDStudio.Desktop;

/// <summary>The calls the Area Editor makes to Fedora. The real one goes through the fixed entry points over
/// SSH; the window self-test uses an in-process one on a disposable lib.</summary>
public interface IReviewRemote
{
    Task<RemoteResult> Load(string area);
    Task<RemoteResult> Preview(string json);
    Task<RemoteResult> Export(string json);
    Task<RemoteResult> Register(string area, string revision);
    Task<RemoteResult> ProvisionRoot();
    Task<RemoteResult> SandboxLoad(string area);
    Task<RemoteResult> CopySource(string dir);
    Task<RemoteResult> ListAreas();
    Task<RemoteResult> Latest(string suite);
    Task<RemoteResult> Status(string runId);
    Task<RemoteResult> Handoff(string runId);
    Task<RemoteResult> Staff(string verb, string json);
}

sealed class SshReviewRemote(Func<RemoteRunner> r) : IReviewRemote
{
    public Task<RemoteResult> Load(string area) => r().RvLoad(area);
    public Task<RemoteResult> Preview(string json) => r().RvPreview(json);
    public Task<RemoteResult> Export(string json) => r().RvExport(json);
    public Task<RemoteResult> Register(string area, string revision) => r().RvRegister(area, revision);
    public Task<RemoteResult> ProvisionRoot() => r().RvProvisionRoot();
    public Task<RemoteResult> SandboxLoad(string area) => r().SbLoad(area);
    public Task<RemoteResult> CopySource(string dir) => r().RvCopySource(dir);
    public Task<RemoteResult> ListAreas() => r().LibAreas();
    public Task<RemoteResult> Latest(string suite) => r().Latest(suite);
    public Task<RemoteResult> Status(string runId) => r().Status(runId);
    public Task<RemoteResult> Handoff(string runId) => r().Handoff(runId);
    public Task<RemoteResult> Staff(string verb, string json) => r().Staff(verb, json);
}

/// <summary>Area Editor page (1.1.0; 1.1.1: start screen, next-action hint, area test panel on this page). Paint rooms on a grid, connect them, describe each room and its
/// examinable details, save the draft locally at any time, Export to Fedora (only into /domains/review/&lt;area&gt;/,
/// after a summary and confirmation), then Test This Area (the exact exported revision, in an isolated
/// driver copy). Export is not approval and not promotion; this page has no publish or promote action.</summary>
public sealed class AreaAuthoringView : UserControl
{
    enum Tool { Paint, Select, Connect }
    const double CellW = 116, CellH = 74, BoxW = 98, BoxH = 56;
    static readonly HashSet<string> Planar = new(StringComparer.Ordinal) { "north", "south", "east", "west", "northeast", "northwest", "southeast", "southwest" };

    readonly MainWindow? _main;
    // 1.8.5: after an export, the update and goto lines it calls for; "Put in Client input" types the chosen one into the
    // Client tab's input line and switches there. Never sent: the staff member presses Enter (MainWindow.PutInClient).
    readonly ComboBox _gameLines = new() { MinWidth = 360, IsVisible = false };
    readonly Button _putLine = new() { Content = "Put in Client input", IsVisible = false };
    readonly TextBlock _gameLinesLabel = new() { Text = "In the game:", VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, IsVisible = false };
    public ComboBox GameLines => _gameLines;
    public Button PutLineButton => _putLine;
    public void ShowGameLines(IReadOnlyList<string> lines)
    {
        _gameLines.ItemsSource = lines.ToList(); _gameLines.SelectedIndex = lines.Count > 0 ? 0 : -1;
        _gameLines.IsVisible = _putLine.IsVisible = _gameLinesLabel.IsVisible = lines.Count > 0;
    }
    Func<IReviewRemote> _remote;
    AreaProjectStore _store;
    AreaTestController _testCtl;
    readonly Avalonia.Threading.DispatcherTimer _testTimer = new() { Interval = TimeSpan.FromSeconds(3) };

    // start screen (no area open)
    readonly TextBox _startName = new() { Watermark = "e.g. The Old Mill", Width = 300, HorizontalAlignment = HorizontalAlignment.Left };
    readonly TextBox _areaBox = new() { Watermark = "e.g. old_mill", Width = 300, HorizontalAlignment = HorizontalAlignment.Left };
    readonly TextBlock _startDest = new() { FontFamily = new FontFamily("Consolas, Cascadia Mono, DejaVu Sans Mono, monospace") };
    readonly TextBlock _startWhy = new() { TextWrapping = TextWrapping.Wrap, Foreground = Palette.Warn };
    readonly TextBlock _startMsg = new() { TextWrapping = TextWrapping.Wrap };
    readonly ScrollViewer _startScreen = new();
    readonly DockPanel _editor = new();
    bool _idEdited, _settingId;
    // editor toolbar
    readonly TextBlock _destLabel = new() { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold };
    readonly Button _closeArea = Btn("Close Area");
    // next-action hint and the area test panel
    readonly TextBlock _hint = new() { TextWrapping = TextWrapping.Wrap, Foreground = Palette.Info, VerticalAlignment = VerticalAlignment.Center };
    readonly Button _hideHints = Btn("Hide hints");
    bool _hintsHidden;
    readonly Border _testPanel = new() { BorderBrush = Palette.Divider, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 4), IsVisible = false };
    readonly TextBlock _testHead = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _testMsg = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    readonly StackPanel _testFailures = new() { Spacing = 2 };
    readonly Button _runAfter = Btn("Run After It"), _cancelWait = Btn("Cancel"), _viewReport = Btn("View Report");
    string? _lastTestedRev;
    readonly Button _new = Btn("Create Area"), _openDraft = Btn("Open Draft"), _openFedora = Btn("Open from Fedora"), _copySandbox = Btn("Copy from Sandbox..."), _copyExisting = Btn("Copy Existing Area..."),
                    _saveDraft = Btn("Save Draft"), _export = Btn("Export to Fedora..."), _test = Btn("Test This Area"), _provision = Btn("Provision Review Root...");
    readonly ComboBox _drafts = new() { MinWidth = 140, PlaceholderText = "local drafts" };
    // 1.8.1: every domain and area folder on Fedora, listed (read only) when the Area Editor opens
    readonly ListBox _library = new() { MaxHeight = 300, MinHeight = 120 };
    readonly TextBlock _libraryMsg = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    readonly Button _copyLibrary = Btn("Copy Selected Area..."), _refreshLibrary = Btn("Refresh List");
    List<LibraryAreas.Entry> _libAreas = new();
    bool _libLoaded, _libLoading;
    readonly Button _tPaint = Btn("Paint Rooms"), _tSelect = Btn("Select / Move"), _tConnect = Btn("Connect"),
                    _floorDown = Btn("Floor -"), _floorUp = Btn("Floor +"), _zoomOut = Btn("-"), _zoomIn = Btn("+"), _resetView = Btn("Reset View"), _undo = Btn("Undo"), _redo = Btn("Redo");
    readonly CheckBox _autoJoin = new() { Content = "Join painted neighbours", IsChecked = false };
    readonly CheckBox _twoWay = new() { Content = "Two-way", IsChecked = true };
    readonly TextBlock _floorText = new() { VerticalAlignment = VerticalAlignment.Center, MinWidth = 54, TextAlignment = TextAlignment.Center };
    // map
    readonly Canvas _canvas = new() { Background = Palette.Canvas };
    readonly LayoutTransformControl _zoomHost = new();
    readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
    // inspector
    readonly TextBlock _roomTitle = new() { FontSize = 15, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _roomIssues = new() { TextWrapping = TextWrapping.Wrap, Foreground = Palette.Warn };
    readonly TextBox _id = new() { Width = 170 }, _short = new(), _long = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 96 };
    readonly Button _rename = Btn("Rename");
    readonly TextBlock _keyText = new() { FontSize = 11, Foreground = Palette.Muted, VerticalAlignment = VerticalAlignment.Center };
    readonly ListBox _items = new();          // 1.3.1: no height cap (a cap hid entries); count in the label
    readonly TextBox _itemNames = new() { Watermark = "names a player can look at, comma separated" };
    readonly TextBox _itemDesc = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 54, Watermark = "what they see" };
    readonly Button _addItem = Btn("Add Item"), _removeItem = Btn("Remove Item");
    // 1.5.0 castle: the room inherits /domains/castle/std/castle_room; secret ways, locked ways, triggers (one per line, fields split by |)
    readonly CheckBox _castle = new() { Content = "Castle room (staff only; needs castle-20261126 on Fedora)" };
    readonly TextBox _secrets = new() { AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, MinHeight = 40, Watermark = "thing | direction | room ID or path | text found" },
                     _locks = new() { AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, MinHeight = 40, Watermark = "direction | room ID or path | key id | text when locked" },
                     _triggers = new() { AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, MinHeight = 40, Watermark = "verb | object | text | secret thing it opens (or empty)" };
    // 1.4.0 (E2): text for the explicit smell, listen and search commands (the "default" entry)
    readonly TextBox _smell = new() { AcceptsReturn = false, TextWrapping = TextWrapping.Wrap, Watermark = "what 'smell' shows (empty: nothing)" },
                     _listen = new() { AcceptsReturn = false, TextWrapping = TextWrapping.Wrap, Watermark = "what 'listen' shows (empty: nothing)" },
                     _search = new() { AcceptsReturn = false, TextWrapping = TextWrapping.Wrap, Watermark = "what 'search' finds (empty: nothing)" };
    readonly ComboBox _light = new() { ItemsSource = new[] { "0 dark", "1 dim", "2 lit", "3 bright" }, MinWidth = 100 };
    readonly CheckBox _indoors = new() { Content = "Indoors" }, _noAttack = new() { Content = "No attack" }, _noMagic = new() { Content = "No magic" }, _noTeleport = new() { Content = "No teleport" };
    readonly ListBox _exits = new();          // 1.3.1: no height cap (the plaza showed 3 of 4 exits); count in the label
    readonly TextBlock _exitsLabel = L("Exits (0)"), _itemsLabel = L("Examinable items (descriptive details only) (0)");
    readonly TextBox _find = new() { Watermark = "Find room (ID or short)", Width = 190 };
    readonly Button _removeExit = Btn("Remove Exit"), _addExit = Btn("Add Exit"), _delete = Btn("Delete Room...");
    readonly ComboBox _dir = new() { ItemsSource = SandboxRules.Standard.Concat(new[] { "(custom name)" }).ToList(), MinWidth = 120, SelectedIndex = 0 };
    readonly TextBox _custom = new() { Watermark = "custom name", Width = 110 };
    readonly ComboBox _destRoom = new() { MinWidth = 130 };
    readonly TextBox _destPath = new() { Watermark = "or a full path, e.g. /domains/Praxis/n_centre1" };
    readonly CheckBox _exitTwoWay = new() { Content = "Two-way (standard directions, rooms of this area)", IsChecked = true };
    // bottom
    readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _testLine = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Palette.Muted };
    readonly Expander _summaryBox = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly TextBox _summary = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas, Cascadia Mono, DejaVu Sans Mono, monospace"), FontSize = 12 };
    readonly Panel _summaryPanel = new() { Height = 150 };
    public ColumnDefinition SideColumn { get; } = new(new GridLength(LayoutSettings.DefAreaSide));

    AreaDraft? _draft;
    string? _selKey, _connectFrom, _dragKey;
    int _itemIndex = -1;
    Tool _tool = Tool.Paint;
    int _floor;
    double _zoom = 1;
    bool _busy, _loading, _painting, _rootMissing, _savedSinceChange = true;
    (int X, int Y) _origin;
    Point? _panFrom; Vector _panOffset;
    string _exportReport = "";
    string? _lastRegistered;

    public AreaAuthoringView(MainWindow? main, Func<IReviewRemote> remote, Func<IQueueRunner> runner, string draftFolder)
    {
        _main = main; _remote = remote; _store = new AreaProjectStore(draftFolder);
        _testCtl = NewController(runner);
        _testTimer.Tick += async (_, _) => await TestTick();
        _closeArea.Click += (_, _) => CloseArea();
        _hideHints.Click += (_, _) => { _hintsHidden = !_hintsHidden; RefreshHint(); };
        _runAfter.Click += (_, _) => { _testCtl.RunAfterOther(); RenderTest(); };
        _cancelWait.Click += (_, _) => { _testCtl.Cancel(); RenderTest(); };
        _viewReport.Click += async (_, _) => await ViewReport();
        OnText(_startName, () => { if (!_idEdited) { _settingId = true; _areaBox.Text = AreaProjectStore.SuggestId(_startName.Text); _settingId = false; } StartChanged(); });
        OnText(_areaBox, () => { if (!_settingId) _idEdited = (_areaBox.Text ?? "") != AreaProjectStore.SuggestId(_startName.Text); StartChanged(); });
        _new.Click += (_, _) => NewArea();
        _openDraft.Click += (_, _) => OpenDraft();
        _openFedora.Click += async (_, _) => await OpenFromFedora();
        _copySandbox.Click += async (_, _) => await CopyFromSandbox();
        _copyExisting.Click += async (_, _) => await CopyExisting();
        _copyLibrary.Click += async (_, _) => { if (SelectedLibrary() is { } d) await CopyExisting(d); };
        _library.DoubleTapped += async (_, _) => { if (SelectedLibrary() is { } d && _copyLibrary.IsEnabled) await CopyExisting(d); };
        _library.SelectionChanged += (_, _) => UpdateButtons();
        _refreshLibrary.Click += async (_, _) => await LoadLibrary(true);
        _saveDraft.Click += (_, _) => SaveDraft(true);
        _export.Click += async (_, _) => await ExportToFedora();
        _test.Click += async (_, _) => await TestThisArea();
        _provision.Click += async (_, _) => await Provision();
        _tPaint.Click += (_, _) => SetTool(Tool.Paint);
        _tSelect.Click += (_, _) => SetTool(Tool.Select);
        _tConnect.Click += (_, _) => SetTool(Tool.Connect);
        _floorDown.Click += (_, _) => { _floor--; Redraw(); };
        _floorUp.Click += (_, _) => { _floor++; Redraw(); };
        _zoomOut.Click += (_, _) => SetZoom(_zoom / 1.25);
        _zoomIn.Click += (_, _) => SetZoom(_zoom * 1.25);
        _resetView.Click += (_, _) => ResetView();
        _find.KeyDown += (_, e) => { if (e.Key == Key.Enter) { FindRoom(_find.Text); e.Handled = true; } };
        ToolTip.SetTip(_find, "Type part of a room ID or short description and press Enter. Enter again shows the next match. Selecting a room never changes the draft.");
        _undo.Click += (_, _) => { if (_draft?.Undo() == true) AfterHistory("Undone."); };
        _redo.Click += (_, _) => { if (_draft?.Redo() == true) AfterHistory("Redone."); };
        _rename.Click += (_, _) => Rename();
        _addItem.Click += (_, _) => AddItem();
        _removeItem.Click += (_, _) => RemoveItem();
        _addExit.Click += (_, _) => AddExit();
        _removeExit.Click += (_, _) => RemoveExit();
        _delete.Click += async (_, _) => await DeleteRoom();
        _dir.SelectionChanged += (_, _) => UpdateButtons();
        _items.SelectionChanged += (_, _) => { if (!_loading) { _itemIndex = _items.SelectedIndex; ShowItem(); } };
        OnText(_short, () => Field("short", r => r.Short = _short.Text ?? ""));
        OnText(_long, () => Field("long", r => r.Long = _long.Text ?? ""));
        OnText(_smell, () => Field("smell", r => r.Smell = _smell.Text ?? ""));
        OnText(_secrets, () => Field("castle", r => r.Secrets = CastleRules.ParseSecrets(_secrets.Text, _draft!.Model.Area, _draft.Root)));
        OnText(_locks, () => Field("castle", r => r.Locks = CastleRules.ParseLocks(_locks.Text, _draft!.Model.Area, _draft.Root)));
        OnText(_triggers, () => Field("castle", r => r.Triggers = CastleRules.ParseTriggers(_triggers.Text)));
        _castle.IsCheckedChanged += (_, _) => { if (!_loading && _draft != null && Sel is { } cr) { _draft.Change(cr, x => x.Castle = _castle.IsChecked == true, "castle"); ShowIssuesFor(cr); } };
        OnText(_listen, () => Field("listen", r => r.Listen = _listen.Text ?? ""));
        OnText(_search, () => Field("search", r => r.Search = _search.Text ?? ""));
        OnText(_itemNames, () => ItemField("names", it => it.Names = (_itemNames.Text ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList()));
        OnText(_itemDesc, () => ItemField("desc", it => it.Description = _itemDesc.Text ?? ""));
        _light.SelectionChanged += (_, _) => Prop(r => r.Light = Math.Max(0, _light.SelectedIndex));
        _indoors.IsCheckedChanged += (_, _) => Prop(r => r.Indoors = _indoors.IsChecked == true);
        _noAttack.IsCheckedChanged += (_, _) => Prop(r => r.NoAttack = _noAttack.IsChecked == true);
        _noMagic.IsCheckedChanged += (_, _) => Prop(r => r.NoMagic = _noMagic.IsChecked == true);
        _noTeleport.IsCheckedChanged += (_, _) => Prop(r => r.NoTeleport = _noTeleport.IsChecked == true);
        _canvas.PointerPressed += CanvasPressed;
        _canvas.PointerMoved += CanvasMoved;
        _canvas.PointerReleased += CanvasReleased;
        _items.ItemTemplate = new FuncDataTemplate<RoomDetail>((it, _) => new TextBlock { TextWrapping = TextWrapping.Wrap,
            Text = it == null ? "" : (it.Names.Count == 0 ? "(no name)" : string.Join(", ", it.Names)) + ": " + (it.Description.Length == 0 ? "(no description yet)" : Cut(it.Description, 50)) });
        _exits.ItemTemplate = new FuncDataTemplate<SandboxExit>((e, _) => new TextBlock { TextWrapping = TextWrapping.Wrap, Text = e == null ? "" : ExitLabel(e) });
        ToolTip.SetTip(_autoJoin, "Only for rooms painted in one stroke: adds two-way north/south/east/west exits to neighbouring rooms. Off: rooms are never connected unless you connect them.");
        ToolTip.SetTip(_export, "Writes only into /domains/review/<area>/ on Fedora after showing what changes. Not approval, not promotion.");
        ToolTip.SetShowOnDisabled(_test, true);
        _zoomHost.Child = _canvas; _scroll.Content = _zoomHost;
        _summaryPanel.Children.Add(_summary);
        _summaryBox.Content = _summaryPanel;
        // the summary never takes the map's room on a small window: about a fifth of the page, 80 to 170 px
        SizeChanged += (_, e) => _summaryPanel.Height = Math.Clamp(e.NewSize.Height * 0.2, 80, 170);
        Content = Build();
        SetTool(Tool.Paint);
        RefreshDrafts();
        ShowStartOrEditor(); StartChanged();
        UpdateButtons();
    }

    AreaTestController NewController(Func<IQueueRunner> runner) => new(runner(), async (area, rev) =>
    {
        var r = await _remote().Register(area, rev);
        SandboxReport? rep = null;
        try { rep = JsonSerializer.Deserialize<SandboxReport>(r.Stdout, SandboxRules.Json); } catch (JsonException) { }
        return (rep?.Passed == true, rep?.Messages.FirstOrDefault() ?? Why(r));
    });

    // ------------------------------------------------------------------ start screen
    const string Limits = "Review areas are not approved for the public world, but are not access-restricted. Export writes files; it does not load or reload the live game. Test This Area uses an isolated test game.";

    Control BuildStart()
    {
        var p = new StackPanel { Spacing = 6, Margin = new Thickness(24, 18), MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left };
        p.Children.Add(new TextBlock { Text = "Create an Area", FontSize = 20, FontWeight = FontWeight.SemiBold });
        p.Children.Add(new TextBlock { Text = "This release authors areas and rooms (descriptions, examinable items, exits). Quests and campaigns are not part of Studio yet.", TextWrapping = TextWrapping.Wrap, Foreground = Palette.Muted });
        p.Children.Add(L("Area name")); p.Children.Add(_startName);
        p.Children.Add(L("Area ID (the folder name; suggested from the name, you can change it)")); p.Children.Add(_areaBox);
        p.Children.Add(L("Destination when you export")); p.Children.Add(_startDest);
        p.Children.Add(_startWhy);
        _new.FontWeight = FontWeight.SemiBold; _new.Padding = new Thickness(16, 6);
        p.Children.Add(_new);
        p.Children.Add(new TextBlock { Text = Limits, TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Palette.Muted, Margin = new Thickness(0, 6, 0, 0) });
        p.Children.Add(new Border { Height = 1, Background = Palette.Divider, Margin = new Thickness(0, 12, 0, 6) });
        p.Children.Add(new TextBlock { Text = "Or continue earlier work", FontWeight = FontWeight.SemiBold });
        p.Children.Add(Row(_drafts, _openDraft));
        p.Children.Add(Row(_openFedora, _copySandbox, _copyExisting));
        p.Children.Add(new TextBlock { Text = "Open from Fedora opens the area ID above from /domains/review (read only until you export). Copy from Sandbox copies an old sandbox area into a new draft. Copy Existing Area copies a hand-written area (for example domains/LoneStar/areas) into a new draft: the originals are only read, and each copy keeps all of its code; you can edit short and long descriptions and exits.", TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Palette.Muted });
        p.Children.Add(_startMsg);
        // 1.8.1: every domain and area, in a second column so it is in view as soon as the tab opens
        var lib = new StackPanel { Spacing = 6, Margin = new Thickness(12, 18, 24, 18), MinWidth = 360, MaxWidth = 620 };
        lib.Children.Add(new TextBlock { Text = "Every domain and area on Fedora", FontSize = 20, FontWeight = FontWeight.SemiBold });
        lib.Children.Add(new TextBlock { Text = "Listed automatically when the Area Editor opens (read only: names and file counts). Select a folder and press Copy Selected Area, or double-click it, to copy it into a new review draft the same way as Copy Existing Area. The originals are never changed.", TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Palette.Muted });
        lib.Children.Add(_libraryMsg);
        lib.Children.Add(Row(_copyLibrary, _refreshLibrary));
        _library.MaxHeight = 640; _library.MinHeight = 240;
        lib.Children.Add(_library);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(p, 0); Grid.SetColumn(lib, 1);
        grid.Children.Add(p); grid.Children.Add(lib);
        _startScreen.Content = grid;
        return _startScreen;
    }

    void StartChanged()
    {
        var id = (_areaBox.Text ?? "").Trim();
        _startDest.Text = "/domains/review/" + (id == "" ? "<area-id>" : id) + "/";
        var why = _store.CreateProblem(_startName.Text, id);
        _startWhy.Text = why == null ? "" : "Create Area is not available yet: " + why;
        _new.IsEnabled = why == null && !_busy;
    }

    void ShowStartOrEditor()
    {
        var open = _draft != null;
        _startScreen.IsVisible = !open; _editor.IsVisible = open;
        if (open) _destLabel.Text = $"/domains/review/{_draft!.Model.Area}/" + (_draft.Model.Name != "" ? $"  ({_draft.Model.Name})" : "");
        else StartChanged();
    }

    void CloseArea()
    {
        if (_testCtl.Busy) { Status("The area test is still in progress; close the area after it finishes.", Palette.Warn); return; }
        if (!ConfirmDiscard()) return;
        _draft = null; _selKey = null; _testPanel.IsVisible = false; _lastTestedRev = null;
        _startName.Text = ""; _idEdited = false; _areaBox.Text = ""; _startMsg.Text = "";
        RefreshDrafts(); ShowStartOrEditor(); UpdateButtons();
    }

    // ------------------------------------------------------------------ next-action hint
    void RefreshHint()
    {
        _hideHints.Content = _hintsHidden ? "Show hints" : "Hide hints";
        _hint.IsVisible = !_hintsHidden;
        _hint.Text = _draft == null ? "" : AreaHints.Next(_draft, Sel, _testCtl.State == AreaTestController.Phase.Idle ? null : _testCtl, _lastTestedRev);
    }
    public string HintText => _hint.IsVisible ? _hint.Text ?? "" : "";
    public void ToggleHints() { _hintsHidden = !_hintsHidden; RefreshHint(); }

    // ------------------------------------------------------------------ area test panel (stays on this page)
    async Task TestTick()
    {
        if (_testCtl.State is not (AreaTestController.Phase.Waiting or AreaTestController.Phase.Running)) { _testTimer.Stop(); return; }
        await _testCtl.Tick();
        if (_testCtl.Finished) { _testTimer.Stop(); if (_testCtl.RunId != null && _testCtl.Area == _draft?.Model.Area) _lastTestedRev = _testCtl.Revision; }
        RenderTest();
    }
    public Task SelfTestTick() => TestTick();

    void RenderTest()
    {
        var t = _testCtl;
        _testPanel.IsVisible = t.State != AreaTestController.Phase.Idle;
        _testLine.IsVisible = !_testPanel.IsVisible;          // the panel is the current word on the area test
        _testHead.Text = $"Area test: {t.Word}" + (t.State == AreaTestController.Phase.Running ? $" ({t.Elapsed()})" : "") +
                         (t.Revision.Length == 64 ? $"   revision {t.Revision[..12]} of /domains/review/{t.Area}" : "");
        _testHead.Foreground = t.State switch { AreaTestController.Phase.Passed => Palette.Ok, AreaTestController.Phase.Failed => Palette.Error, AreaTestController.Phase.CouldNotRun => Palette.Warn, _ => Palette.Text };
        _testMsg.Text = t.Message + (t.ReportSaved != "" ? " " + t.ReportSaved : "");
        _testFailures.Children.Clear();
        if (t.State == AreaTestController.Phase.Failed)
            foreach (var (n, d) in t.Failures().Take(8))
                _testFailures.Children.Add(new TextBlock { Text = "Failed: " + n + (d == "" ? "" : "\n  " + Cut(Redactor.Redact(d, new()), 220)), TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Palette.Error });
        _runAfter.IsVisible = t.State == AreaTestController.Phase.Blocked;
        _cancelWait.IsVisible = t.State is AreaTestController.Phase.Blocked or AreaTestController.Phase.Waiting;
        _viewReport.IsVisible = t.Finished && t.RunId != null;
        if (t.State is AreaTestController.Phase.Waiting or AreaTestController.Phase.Running && !_testTimer.IsEnabled) _testTimer.Start();
        RefreshHint(); UpdateButtons();
    }

    public Func<string, string, Task>? ShowReportOverride { get; set; }

    async Task<string> HandoffText()
    {
        var id = _testCtl.RunId!;
        var h = await _remote().Handoff(id);
        return h.Ok && h.Stdout.Trim() != "" ? h.Stdout.Trim() : $"(run {id}; the details could not be read: {h.Message})";
    }

    async Task ViewReport()
    {
        if (_testCtl.RunId == null) return;
        var text = Redactor.Redact(await HandoffText(), new());
        if (ShowReportOverride != null) { await ShowReportOverride("Area test report " + _testCtl.RunId, text); return; }
        if (_main != null) await _main.ShowText("Area test report", "test-reports/runs/" + _testCtl.RunId + " on Fedora", text);
    }

    /// <summary>Text edits are applied synchronously from the Text property (TextChanged is raised later, after
    /// a selection change could already have moved to another room).</summary>
    static void OnText(TextBox t, Action a) => t.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) a(); };

    static Button Btn(string t) => new() { Content = t, Padding = new Thickness(9, 4) };
    static TextBlock L(string t) => new() { Text = t, FontSize = 12, Foreground = Palette.Muted, Margin = new Thickness(0, 6, 0, 0) };
    static StackPanel Row(params Control[] c) { var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 }; foreach (var x in c) p.Children.Add(x); return p; }
    static string Cut(string s, int n) { s = s.Replace('\n', ' '); return s.Length <= n ? s : s[..n] + "..."; }

    Control Build()
    {
        WrapPanel Wrap(params Control[] cs) { var w = new WrapPanel { Margin = new Thickness(10, 6, 10, 0) }; foreach (var c in cs) { c.Margin = new Thickness(0, 0, 6, 4); w.Children.Add(c); } return w; }
        // one wrapping toolbar: area actions first, then the map tools (fewer lines on a small window)
        var row1 = Wrap(_destLabel, _saveDraft, _export, _test, _provision, _closeArea,
            new Border { Width = 1, Height = 24, Background = Palette.Divider }, _tPaint, _tSelect, _tConnect, _autoJoin, _twoWay,
            _floorDown, _floorText, _floorUp, new TextBlock { Text = "Zoom", VerticalAlignment = VerticalAlignment.Center }, _zoomOut, _zoomIn, _resetView, _undo, _redo, _find);

        var ed = new StackPanel { Spacing = 3, Margin = new Thickness(8, 4, 12, 12) };
        ed.Children.Add(_roomTitle); ed.Children.Add(_roomIssues);
        ed.Children.Add(L("Room ID (the file name; can change only until the first export)")); ed.Children.Add(Row(_id, _rename, _keyText));
        ed.Children.Add(L("Short description (one line)")); ed.Children.Add(_short);
        ed.Children.Add(L("Long description (shown on look; no NPCs or objects here)")); ed.Children.Add(_long);
        ed.Children.Add(_itemsLabel); ed.Children.Add(_items); ed.Children.Add(Row(_addItem, _removeItem));
        ed.Children.Add(_itemNames); ed.Children.Add(_itemDesc);
        ed.Children.Add(L("Smell (shown only when a player types 'smell')")); ed.Children.Add(_smell);
        ed.Children.Add(L("Listen (shown only when a player types 'listen')")); ed.Children.Add(_listen);
        ed.Children.Add(L("Search (shown when a player types 'search')")); ed.Children.Add(_search);
        ed.Children.Add(L("Wizard's Castle")); ed.Children.Add(_castle);
        ed.Children.Add(L("Secret ways: 'search <thing>' opens them until reset")); ed.Children.Add(_secrets);
        ed.Children.Add(L("Locked ways: pass only while carrying the key item")); ed.Children.Add(_locks);
        ed.Children.Add(L("Triggers: '<verb> <object>' shows the text (and may open a secret way)")); ed.Children.Add(_triggers);
        ed.Children.Add(L("Properties")); ed.Children.Add(Row(new TextBlock { Text = "Light", VerticalAlignment = VerticalAlignment.Center }, _light, _indoors));
        ed.Children.Add(Row(_noAttack, _noMagic, _noTeleport));
        ed.Children.Add(_exitsLabel); ed.Children.Add(_exits); ed.Children.Add(_removeExit);
        ed.Children.Add(L("Add an exit: direction or custom name, then a room of this area or a full path"));
        ed.Children.Add(Row(_dir, _custom)); ed.Children.Add(_destRoom); ed.Children.Add(_destPath); ed.Children.Add(_exitTwoWay); ed.Children.Add(_addExit);
        ed.Children.Add(new Border { Height = 10 }); ed.Children.Add(_delete);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star)); body.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(6))); body.ColumnDefinitions.Add(SideColumn);
        body.Children.Add(_scroll);
        var split = new GridSplitter { Background = Palette.Divider, ResizeDirection = GridResizeDirection.Columns }; Grid.SetColumn(split, 1); body.Children.Add(split);
        var right = new ScrollViewer { Content = ed }; Grid.SetColumn(right, 2); body.Children.Add(right);

        var hintRow = new DockPanel { Margin = new Thickness(10, 0, 10, 4) };
        DockPanel.SetDock(_hideHints, Dock.Right); _hideHints.Padding = new Thickness(6, 1); _hideHints.FontSize = 11; hintRow.Children.Add(_hideHints); hintRow.Children.Add(_hint);
        var tp = new StackPanel { Spacing = 2 };
        tp.Children.Add(_testHead); tp.Children.Add(_testFailures); tp.Children.Add(_testMsg);
        tp.Children.Add(Row(_runAfter, _cancelWait, _viewReport));
        _testPanel.Child = tp;
        var bottom = new StackPanel { Spacing = 2, Margin = new Thickness(10, 2, 10, 6) };
        _putLine.Click += (_, _) => { if (_gameLines.SelectedItem is string l && l.Length > 0) _main?.PutInClient(l); };
        ToolTip.SetTip(_putLine, "Copies the chosen line into the Client tab. Nothing is sent until you press Enter there.");
        var gl = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
        gl.Children.Add(_gameLinesLabel); gl.Children.Add(_gameLines); gl.Children.Add(_putLine);
        bottom.Children.Add(_status); bottom.Children.Add(gl); bottom.Children.Add(_testPanel); bottom.Children.Add(_testLine); bottom.Children.Add(_summaryBox);
        var root = _editor;
        DockPanel.SetDock(row1, Dock.Top); root.Children.Add(row1);
        DockPanel.SetDock(hintRow, Dock.Top); root.Children.Add(hintRow);
        DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);
        root.Children.Add(body);
        return new Panel { Children = { BuildStart(), _editor } };
    }

    // ------------------------------------------------------------------ shell interface
    public bool ShellLoaded => _draft != null;
    public bool ShellDirty => _draft != null && !_savedSinceChange;
    public bool ShellBusy => _busy;
    /// <summary>1.6.0: area copy and export are the creation tools (admin and coding). Logged out, this is false.</summary>
    public Func<bool> AllowCreation { get; set; } = () => false;
    public void RefreshAccess() => UpdateButtons();
    public string ShellArea => _draft == null ? "" : "domains/review/" + _draft.Model.Area;
    public AreaDraft? Draft => _draft;

    void Status(string t, IBrush c) { _status.Text = t; _status.Foreground = c; if (_draft == null) { _startMsg.Text = t; _startMsg.Foreground = c; } }
    SandboxRoom? Sel => _draft?.ByKey(_selKey);

    void UpdateButtons()
    {
        var loaded = _draft != null;
        foreach (var b in new Control[] { _openDraft, _openFedora, _copySandbox, _drafts, _areaBox, _startName }) b.IsEnabled = !_busy;
        _copyExisting.IsEnabled = !_busy && AllowCreation();
        _copyLibrary.IsEnabled = !_busy && AllowCreation() && SelectedLibrary() != null;
        _refreshLibrary.IsEnabled = !_libLoading;
        _new.IsEnabled = !_busy && _store.CreateProblem(_startName.Text, (_areaBox.Text ?? "").Trim()) == null;
        foreach (var b in new Control[] { _saveDraft, _tPaint, _tSelect, _tConnect, _floorDown, _floorUp, _zoomIn, _zoomOut, _resetView, _find, _autoJoin, _twoWay, _closeArea, _hideHints }) b.IsEnabled = loaded && !_busy;
        _export.IsEnabled = loaded && !_busy && AllowCreation();
        var exportedClean = loaded && _draft!.Model.Revision != "" && !_draft.HasUnexported;
        _test.IsEnabled = loaded && !_busy && exportedClean && !_testCtl.Busy && _testCtl.State != AreaTestController.Phase.Blocked;
        ToolTip.SetTip(_test, !loaded ? "Open an area first." : _testCtl.Busy ? "This area's test is already in progress." : exportedClean ? "Test the exact exported revision in an isolated test game." : "Export to Fedora first: the test runs the exact exported revision.");
        _provision.IsVisible = loaded && _rootMissing;
        _undo.IsEnabled = loaded && !_busy && _draft!.CanUndo; _redo.IsEnabled = loaded && !_busy && _draft!.CanRedo;
        var r = Sel; var editable = r != null && !r.ReadOnly && !_busy;
        // 1.2.0: a copied hand-written room allows only the fields PreservedRules can write; the rest stay as written
        bool Can(string f) => editable && PreservedRules.Lock(r!, f) == null;
        _short.IsEnabled = Can("short"); _long.IsEnabled = Can("long");
        foreach (var c in new Control[] { _light, _indoors, _noAttack, _noMagic, _noTeleport }) c.IsEnabled = Can("props");
        _addItem.IsEnabled = Can("items");
        _smell.IsEnabled = Can("smell"); _listen.IsEnabled = Can("listen"); _search.IsEnabled = Can("search");
        _castle.IsEnabled = Can("castle"); _secrets.IsEnabled = _locks.IsEnabled = _triggers.IsEnabled = Can("castle");
        foreach (var (box, f) in new[] { (_smell, "smell"), (_listen, "listen"), (_search, "search") }) ToolTip.SetTip(box, r == null ? null : PreservedRules.Lock(r, f));
        foreach (var c in new Control[] { _addExit, _dir, _destRoom, _destPath, _exitTwoWay, _removeExit }) c.IsEnabled = Can("exits");
        _delete.IsEnabled = editable;
        _custom.IsEnabled = Can("exits") && _dir.SelectedItem as string == "(custom name)";
        var renamable = editable && r!.BaseHash == "" && r.State is not ("live" or "staged");
        _id.IsEnabled = _rename.IsEnabled = renamable;
        _removeItem.IsEnabled = _itemNames.IsEnabled = _itemDesc.IsEnabled = Can("items") && _itemIndex >= 0 && _itemIndex < r!.Items.Count;
        foreach (var (b, t) in new[] { (_tPaint, Tool.Paint), (_tSelect, Tool.Select), (_tConnect, Tool.Connect) })
        {
            if (_tool == t) { b.Background = Palette.Selected; b.Foreground = Brushes.Black; }
            else { b.ClearValue(Button.BackgroundProperty); b.ClearValue(Button.ForegroundProperty); }
        }
        _floorText.Text = $"floor {_floor}";
    }

    void SetTool(Tool t)
    {
        _tool = t; _connectFrom = null;
        if (_draft != null) Status(t switch
        {
            Tool.Paint => "Paint Rooms: click an empty cell to create a room, or drag across cells to create several. Click a room to edit it.",
            Tool.Select => "Select / Move: click a room to edit it; drag it to an empty cell to move it (its file name and exits stay). Right-drag pans.",
            _ => "Connect: click a room, then a neighbouring room (or change floor and click the room above or below). Others: use Add Exit.",
        }, Palette.Muted);
        UpdateButtons(); Redraw();
    }

    void SetZoom(double z) { _zoom = Math.Clamp(z, 0.4, 2.5); _zoomHost.LayoutTransform = new ScaleTransform(_zoom, _zoom); }

    /// <summary>1.3.0 Reset View: default zoom, then scroll so the rooms drawn on the current floor are centred
    /// (all rooms when this floor has none). Changes only zoom and scroll: never the draft or the floor.</summary>
    public void ResetView()
    {
        if (_draft == null) return;
        SetZoom(1);
        _scroll.UpdateLayout();
        var drawn = _draft.Model.Rooms.Where(r => r.Floor == _floor).ToList();
        var on = drawn.Count > 0 ? drawn : _draft.Model.Rooms.ToList();
        if (on.Count == 0) { _scroll.Offset = default; Status("View reset: zoom 100%. No rooms yet.", Palette.Muted); return; }
        var cx = ((on.Min(r => r.X) + on.Max(r => r.X) + 1) / 2.0 - _origin.X) * CellW;
        var cy = ((on.Min(r => r.Y) + on.Max(r => r.Y) + 1) / 2.0 - _origin.Y) * CellH;
        var vp = _scroll.Viewport; var ext = _scroll.Extent;
        _scroll.Offset = new Vector(Math.Clamp(cx - vp.Width / 2, 0, Math.Max(0, ext.Width - vp.Width)),
                                    Math.Clamp(cy - vp.Height / 2, 0, Math.Max(0, ext.Height - vp.Height)));
        Status($"View reset: zoom 100%, centred on {on.Count} room(s) " + (drawn.Count > 0 ? $"of floor {_floor}." : "(none on this floor, so all floors).") +
               " The draft and the floor are unchanged.", Palette.Muted);
    }

    int _findIndex = -1; string _findText = "";
    /// <summary>1.3.1 room search: selects the next room whose ID or short contains the text (any floor) and
    /// scrolls it into view. Only selection, floor shown and scroll change; never the draft.</summary>
    public void FindRoom(string? text)
    {
        if (_draft == null) return;
        var t = (text ?? "").Trim();
        if (t == "") { Status("Type part of a room ID or short description to find it.", Palette.Muted); return; }
        var hits = _draft.Model.Rooms.Where(r => r.Id.Contains(t, StringComparison.OrdinalIgnoreCase) || r.Short.Contains(t, StringComparison.OrdinalIgnoreCase))
                                     .OrderBy(r => r.Floor).ThenBy(r => r.Y).ThenBy(r => r.X).ToList();
        if (hits.Count == 0) { Status($"No room ID or short description contains '{t}'.", Palette.Warn); return; }
        _findIndex = t == _findText ? (_findIndex + 1) % hits.Count : 0; _findText = t;
        var r = hits[_findIndex];
        Select(r);
        _scroll.UpdateLayout();
        var cx = (r.X - _origin.X) * CellW + CellW / 2; var cy = (r.Y - _origin.Y) * CellH + CellH / 2;
        var vp = _scroll.Viewport; var ext = _scroll.Extent;
        _scroll.Offset = new Vector(Math.Clamp(cx * _zoom - vp.Width / 2, 0, Math.Max(0, ext.Width - vp.Width)), Math.Clamp(cy * _zoom - vp.Height / 2, 0, Math.Max(0, ext.Height - vp.Height)));
        Status($"Found {hits.Count} room(s) matching '{t}'; showing {_findIndex + 1} of {hits.Count}: {r.Id} on floor {r.Floor}. Enter again for the next.", Palette.Info);
    }
    public TextBox FindBox => _find;
    public string? SelectedKey => _selKey;
    public string ExitsLabel => _exitsLabel.Text ?? "";
    public string ItemsLabel => _itemsLabel.Text ?? "";
    public ListBox ExitsList => _exits;

    /// <summary>1.3.1: the last draft opened or created; the start page preselects it next time.</summary>
    public string LastDraft { get; private set; } = "";
    public void PreselectDraft(string? area)
    {
        if (string.IsNullOrEmpty(area) || !SandboxRules.ValidArea(area)) return;
        RefreshDrafts();
        if (_store.List().Contains(area)) { _drafts.SelectedItem = area; LastDraft = area; }
    }
    public string SelectedDraft => _drafts.SelectedItem as string ?? "";

    // ------------------------------------------------------------------ 1.5.0 castle floor template, import draft
    /// <summary>File > Generate Floor from Template: a new local draft castle/fNNN (floor 0: castle/lobby) with
    /// PLACEHOLDER text that counts as unfinished. Nothing is sent to Fedora.</summary>
    public async Task GenerateFloor()
    {
        if (!ConfirmDiscard()) return;
        var ans = await Ask("Generate a castle floor from a template",
            "Makes a NEW local draft for one floor of the Wizard's Castle: a corridor, side rooms north and south, and a stair room. Every text is PLACEHOLDER, so export waits until you describe each room. Floor 0 is the lobby (castle/lobby); floor N is castle/fNNN. The stair links down to the floor below; add 'up' once the floor above exists.",
            new[] { ("Floor number (0 = lobby)", "1"), ("Corridor length (rooms)", "8"), ("Side room pairs", "4"), ("Stair position (corridor room number)", "1") }, "Generate");
        if (ans == null) { Status("Nothing generated.", Palette.Muted); return; }
        if (!int.TryParse(ans[0].Trim(), out var f) || !int.TryParse(ans[1].Trim(), out var c) || !int.TryParse(ans[2].Trim(), out var sp) || !int.TryParse(ans[3].Trim(), out var st))
        { Status("Each answer must be a whole number.", Palette.Error); return; }
        var why = CastleTemplate.Problem(f, c, sp, st);
        if (why != null) { Status(why, Palette.Error); return; }
        var area = CastleTemplate.AreaOf(f);
        if (_store.Load(area) != null) { Status($"A local draft named {area} already exists; open it with Open Draft instead.", Palette.Error); return; }
        var m = CastleTemplate.Floor(f, c, sp, st);
        Adopt(m, $"Generated {area}: {m.Rooms.Count} rooms with placeholder text (unfinished until described). Nothing was sent to Fedora.", Palette.Ok);
        SaveDraft(false);
    }

    /// <summary>File > Import Draft: copy a draft file (.area.json or .area2.json, for example one Claude prepared)
    /// into the drafts folder after checking it is a review project, then open it. Never overwrites a draft.</summary>
    public string ImportDraftFile(string path)
    {
        if (!ConfirmDiscard()) return "Save or discard the open draft first.";
        SandboxAreaModel? m;
        try { m = JsonSerializer.Deserialize<SandboxAreaModel>(File.ReadAllText(path), SandboxRules.Json); }
        catch (Exception e) { Status("Not imported: the file is not a Studio draft (" + e.Message + ").", Palette.Error); return StatusText; }
        if (m == null || m.Root != SandboxRules.ReviewRootRel || !SandboxRules.ValidArea(m.Area) || m.Rooms.Count == 0)
        { Status("Not imported: the file is not a review-area draft with rooms.", Palette.Error); return StatusText; }
        if (_store.Load(m.Area) != null) { Status($"Not imported: a local draft named {m.Area} already exists. Nothing was changed.", Palette.Error); return StatusText; }
        if (m.Rooms.Any(r => r.BaseHash != "" || r.ReadOnly)) { Status("Not imported: the draft says some rooms are already on Fedora; open that area from Fedora instead.", Palette.Error); return StatusText; }
        foreach (var r in m.Rooms) { r.Changed = true; r.State = "new"; }
        m.Revision = ""; m.PlanHash = ""; m.RootExists = true;
        _store.Save(m);
        Adopt(m, $"Imported {m.Area} ({m.Rooms.Count} rooms) into your drafts. Nothing was sent to Fedora.", Palette.Ok);
        return StatusText;
    }

    public async Task ImportDraft()
    {
        var top = MainWindow.DialogOwner(this, _main);
        if (top == null) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "Import a Studio draft", AllowMultiple = false,
            FileTypeFilter = new[] { new Avalonia.Platform.Storage.FilePickerFileType("Studio drafts") { Patterns = new[] { "*.area.json", "*.area2.json" } } },
        });
        var p = files.FirstOrDefault() is { } pick ? Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(pick) : null;
        if (p == null) { Status("Nothing imported.", Palette.Muted); return; }
        ImportDraftFile(p);
    }

    // ------------------------------------------------------------------ project open / save
    string AreaText() { var a = (_areaBox.Text ?? "").Trim().Trim('/'); return a.StartsWith("domains/review/") ? a["domains/review/".Length..] : a; }

    bool ConfirmDiscard()
    {
        if (_draft == null || _savedSinceChange) return true;
        Status("This draft has unsaved changes: press Save Draft first (or press again to discard them).", Palette.Warn);
        _savedSinceChange = true;
        return false;
    }

    void Adopt(SandboxAreaModel m, string message, IBrush color)
    {
        _draft = new AreaDraft(m);
        ShowGameLines(Array.Empty<string>());          // 1.8.5: lines belong to the export of the area that made them
        LastDraft = m.Area;
        _draft.Changed += OnDraftChanged;
        _floor = m.Rooms.Select(r => r.Floor).DefaultIfEmpty(0).Min();
        if (!_testCtl.Busy) { _testCtl.Cancel(); _testPanel.IsVisible = false; }
        _lastTestedRev = null; _tool = Tool.Paint;
        _selKey = m.Rooms.FirstOrDefault()?.Key; _connectFrom = null; _exportReport = ""; _lastRegistered = null;
        _rootMissing = !m.RootExists && m.Messages.Any(x => x.Contains("Provision Review Root"));
        _savedSinceChange = true;
        ShowStartOrEditor();
        SetTool(Tool.Paint);
        Status(message, color);
        ShowRoom(); Redraw(); RefreshSummary(); UpdateButtons(); RefreshHint();
        _ = RefreshTestLine();
    }

    public void NewArea()
    {
        if (!ConfirmDiscard()) return;
        var area = AreaText();
        var why = _store.CreateProblem(_startName.Text, area);
        if (why != null) { _startWhy.Text = "Create Area is not available yet: " + why; return; }
        var m = AreaProjectStore.NewReview(area); m.RootExists = true; m.Name = (_startName.Text ?? "").Trim();
        Adopt(m, "Click or drag on the grid to create rooms. Nothing is sent to Fedora until Export to Fedora.", Palette.Ok);
        SaveDraft(false);
    }

    void OpenDraft()
    {
        if (!ConfirmDiscard()) return;
        var area = _drafts.SelectedItem as string ?? AreaText();
        var m = _store.Load(area);
        if (m == null) { Status($"No local draft named '{area}'.", Palette.Error); return; }
        if (m.Root != SandboxRules.ReviewRootRel) { Status("That draft is not a review project.", Palette.Error); return; }
        m.RootExists = true;
        Adopt(m, $"Opened the local draft {area}: {m.Rooms.Count} room(s).", Palette.Ok);
    }

    public void SaveDraft(bool say)
    {
        if (_draft == null) return;
        try { _store.Save(_draft.Model); _savedSinceChange = true; RefreshDrafts(); if (say) Status($"Draft saved on this computer ({_store.PathOf(_draft.Model.Area)}). Unfinished rooms are fine in a draft.", Palette.Ok); }
        catch (Exception e) { Status("Could not save the draft: " + e.Message, Palette.Error); }
    }

    void RefreshDrafts() { var sel = _drafts.SelectedItem; _drafts.ItemsSource = _store.List(); _drafts.SelectedItem = sel; }

    static string Why(RemoteResult r)
    {
        try { if (JsonNode.Parse(r.Stdout)?["error"] is { } e) return e.ToString(); } catch { }
        var s = (r.Message + " " + r.Stderr).Trim();
        return s.Length > 0 ? s : "no answer (exit " + r.ExitCode + ")";
    }
    static T? Parse<T>(RemoteResult r) where T : class { try { return JsonSerializer.Deserialize<T>(r.Stdout, SandboxRules.Json); } catch (JsonException) { return null; } }

    async Task OpenFromFedora()
    {
        if (!ConfirmDiscard()) return;
        var area = AreaText();
        if (!SandboxRules.ValidArea(area)) { Status("Type the area id first (for example old_mill).", Palette.Error); return; }
        _busy = true; UpdateButtons(); Status($"Reading /domains/review/{area} on Fedora (read only) ...", Palette.Info);
        try
        {
            var r = await _remote().Load(area);
            var m = Parse<SandboxAreaModel>(r);
            if (m == null || r.ExitCode != 0) { Status("Could not open: " + Why(r), Palette.Error); return; }
            if (m.Root != SandboxRules.ReviewRootRel) { Status("Fedora answered for a different root; nothing opened.", Palette.Error); return; }
            SeenRoot(m.RootExists, "Open from Fedora");
            var local = _store.Load(area);
            if (local != null && local.Rooms.Any(x => x.Changed || x.BaseHash == ""))
            { Status($"Your local draft {area} has changes that are not on Fedora. Open Draft instead, or save it under another id first.", Palette.Warn); return; }
            foreach (var x in m.Rooms) x.Changed = false;
            if (local != null) m.Source = local.Source;
            var ro = m.Rooms.Count(x => x.ReadOnly);
            Adopt(m, $"Opened /domains/review/{area} from Fedora: {m.Rooms.Count} room(s), {ro} read-only. " + string.Join(" ", m.Messages), m.RootExists ? Palette.Ok : Palette.Warn);
            SaveDraft(false);
        }
        finally { _busy = false; UpdateButtons(); }
    }

    async Task CopyFromSandbox()
    {
        if (!ConfirmDiscard()) return;
        var ans = await Ask("Copy a sandbox area into a new review project",
            "This reads a sandbox area (read only) and copies its Studio rooms into a NEW local review draft. The sandbox files are not moved, changed or deleted. Hand-written rooms are not copied.",
            new[] { ("Sandbox area (below /domains/sandbox/)", ""), ("New review area id (below /domains/review/)", AreaText()) }, "Copy");
        if (ans == null) { Status("Nothing copied.", Palette.Muted); return; }
        var (sb, target) = (ans[0].Trim().Trim('/'), ans[1].Trim().Trim('/'));
        if (!SandboxRules.ValidArea(sb) || !SandboxRules.ValidArea(target)) { Status("Both area ids must be 1 to 4 lowercase names (letters, digits, _).", Palette.Error); return; }
        if (_store.Load(target) != null) { Status($"A local draft named {target} already exists; choose another id.", Palette.Error); return; }
        _busy = true; UpdateButtons();
        try
        {
            var r = await _remote().SandboxLoad(sb);
            var m = Parse<SandboxAreaModel>(r);
            if (m == null || r.ExitCode != 0) { Status("Could not read the sandbox area: " + Why(r), Palette.Error); return; }
            var (p, notes) = AreaProjectStore.CopyFromSandbox(m, target);
            p.RootExists = true;
            Adopt(p, $"Copied {p.Rooms.Count} room(s) from /domains/sandbox/{sb} into the new draft {target}. The sandbox was not changed.", Palette.Ok);
            _exportReport = "Copy from sandbox:\n" + (notes.Count == 0 ? "  (nothing to note)" : string.Join("\n", notes.Select(n => "  " + n)));
            SaveDraft(false); RefreshSummary();
        }
        finally { _busy = false; UpdateButtons(); }
    }

    /// <summary>1.2.0: explicit copy of an existing hand-written area into a NEW review draft. Fedora only reads the
    /// folder; nothing on Fedora changes until an owner-confirmed Export to Fedora (review root only).</summary>
    async Task CopyExisting(string? folder = null)
    {
        if (!ConfirmDiscard()) return;
        var ans = await Ask("Copy an existing area into a new review project",
            "Fedora reads the room files of one area folder (read only) and Studio copies them into a NEW local review draft. The originals are not changed. Each copy keeps all of its code; Studio can change only its short and long descriptions and its exits, and only where they are plain literal calls. Exits between copied rooms are pointed at the copies.",
            new[] { ("Existing area folder (below domains/), for example domains/LoneStar/areas", folder ?? "domains/"), ("New review area id (below /domains/review/)", folder != null && AreaText() == "" ? SuggestId(folder) : AreaText()) }, "Copy");
        if (ans == null) { Status("Nothing copied.", Palette.Muted); return; }
        var (src, target) = (ans[0].Trim().Trim('/'), ans[1].Trim().Trim('/'));
        try { RemoteRunner.CheckCopyDir(src); } catch (ArgumentException) { Status("The folder must be below domains/, for example domains/LoneStar/areas.", Palette.Error); return; }
        if (!SandboxRules.ValidArea(target)) { Status("The new area id must be 1 to 4 lowercase names (letters, digits, _).", Palette.Error); return; }
        if (_store.Load(target) != null) { Status($"A local draft named {target} already exists; choose another id.", Palette.Error); return; }
        _busy = true; UpdateButtons(); Status($"Reading /{src} on Fedora (read only) ...", Palette.Info);
        try
        {
            var r = await _remote().CopySource(src);
            var m = Parse<SandboxAreaModel>(r);
            if (m == null || r.ExitCode != 0 || m.Root != SandboxRules.ReviewRootRel) { Status("Could not read the area: " + Why(r), Palette.Error); return; }
            SeenRoot(m.RootExists, "Copy Existing Area");
            var (p, notes) = AreaProjectStore.CopyFromSource(m, target);
            p.RootExists = true; p.Name = target;
            var ed = p.Rooms.Count(x => x.Preserved != null && !x.ReadOnly);
            Adopt(p, $"Copied {ed} room(s) from /{src} into the new draft {target}; {p.Rooms.Count - ed} read-only. The originals were not changed.", Palette.Ok);
            _exportReport = $"Copy of /{src}:\n" + (notes.Count == 0 ? "  (nothing to note)" : string.Join("\n", notes.Select(n => "  " + n)));
            SaveDraft(false); RefreshSummary();
        }
        finally { _busy = false; UpdateButtons(); }
    }

    // ------------------------------------------------------------------ 1.8.1 every domain and area (read only list)
    string? SelectedLibrary() => _library.SelectedIndex >= 0 && _library.SelectedIndex < _libAreas.Count ? _libAreas[_library.SelectedIndex].Folder : null;

    /// <summary>A suggested review id for a copy: the folder below domains/ in lowercase, joined by _ (at most 40
    /// characters, starting with a letter). Only a suggestion in the Copy dialog; the usual checks still apply.</summary>
    public static string SuggestId(string folder)
    {
        var s = System.Text.RegularExpressions.Regex.Replace(folder.Substring("domains/".Length).ToLowerInvariant().Replace('/', '_'), "[^a-z0-9_]", "");
        s = s.TrimStart('_', '0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        return s.Length > 40 ? s[..40].TrimEnd('_') : s;
    }

    /// <summary>Called whenever the Area Editor tab is shown: lists every area folder once (read only); a failed
    /// attempt is tried again the next time the tab opens or with Refresh List.</summary>
    public Task OnShown() => _libLoaded || _libLoading ? Task.CompletedTask : LoadLibrary(false);

    public async Task LoadLibrary(bool refresh)
    {
        if (_libLoading) return;
        _libLoading = true; UpdateButtons();
        _libraryMsg.Text = "Listing every domain and area on Fedora (read only) ..."; _libraryMsg.Foreground = Palette.Info;
        try
        {
            var r = await _remote().ListAreas();
            var list = r.ExitCode == 0 ? LibraryAreas.Parse(r.Stdout) : null;
            if (list == null)
            {
                _libraryMsg.Text = "Could not list the areas: " + Why(r) + (r.Failure == RemoteFailure.Remote || r.ExitCode != 0 && r.Failure == RemoteFailure.None
                    ? " (Fedora needs the areas verb of tools/studio/library.py, Studio 1.8.1.)" : " The list loads by itself once Studio is connected, or press Refresh List.") + " Copy Existing Area still works with a typed folder.";
                _libraryMsg.Foreground = Palette.Error; return;
            }
            var keep = SelectedLibrary();
            _libAreas = list;
            _library.ItemsSource = list.Select(e => $"{e.Folder}   ({e.Files} file{(e.Files == 1 ? "" : "s")})").ToList();
            if (keep != null) _library.SelectedIndex = list.FindIndex(e => e.Folder == keep);
            _libLoaded = true;
            var domains = list.Select(e => e.Folder.Split('/')[1]).Distinct().Count();
            _libraryMsg.Text = $"{domains} domain(s), {list.Count} area folder(s), {list.Sum(e => e.Files)} .c file(s)" + (refresh ? " (refreshed)." : ".");
            _libraryMsg.Foreground = Palette.Ok;
        }
        finally { _libLoading = false; UpdateButtons(); }
    }

    public int LibraryCount => _libAreas.Count;
    public bool LibraryLoading => _libLoading;
    public string LibraryMessage => _libraryMsg.Text ?? "";
    public IReadOnlyList<string> LibraryFolders => _libAreas.Select(e => e.Folder).ToList();
    public void SelectLibrary(string folder) => _library.SelectedIndex = _libAreas.FindIndex(e => e.Folder == folder);
    public Button CopyLibraryButton => _copyLibrary;

    // ------------------------------------------------------------------ export, test, provision
    string ProjectJson() => JsonSerializer.Serialize(_draft!.Model, SandboxRules.Json);

    public async Task ExportToFedora()
    {
        if (_draft == null) return;
        var issues = _draft.Issues().Where(i => i.Blocking).ToList();
        if (issues.Count > 0)
        {
            _summaryBox.IsExpanded = true; RefreshSummary();
            Status($"Not exported: {issues.Count} item(s) to finish first (see the review summary). Your draft is kept; Save Draft works any time.", Palette.Warn);
            return;
        }
        _busy = true; UpdateButtons(); Status("Asking Fedora what an export would change (nothing is written) ...", Palette.Info);
        try
        {
            _draft.Model.PlanHash = "";
            var pr = await _remote().Preview(ProjectJson());
            var plan = Parse<SandboxReport>(pr);
            if (plan == null) { Status("Could not get the export summary: " + Why(pr), Palette.Error); return; }
            _rootMissing = !plan.RootExists; SeenRoot(plan.RootExists, "the export summary");
            _exportReport = "Export summary for " + plan.Destination + "\n" + Lines(plan);
            RefreshSummary();
            if (!plan.Passed)
            {
                _summaryBox.IsExpanded = true;
                Status(_rootMissing ? "The review root /domains/review does not exist on Fedora yet. Press Provision Review Root (it creates only that folder), then export."
                                    : "Export refused: " + string.Join(" ", plan.Messages.DefaultIfEmpty("see the summary (conflicts are never overwritten).")), Palette.Error);
                return;
            }
            int N(string o) => plan.Files.Count(f => f.Outcome == o);
            var text = $"Destination on Fedora:\n  {plan.Destination}   (lib{plan.Destination} only)\n\n" +
                       $"New {N("new")}, changed {N("changed")}, unchanged {N("unchanged")}, kept on Fedora (not in this project) {N("kept")}.\n\n" +
                       string.Join("\n", plan.Files.Where(f => f.Outcome is "new" or "changed" or "kept").Select(f => $"  {f.Outcome,-9} /{f.File}")) +
                       "\n\nNothing is deleted. Nothing is reloaded or restarted. This is not approval and not promotion: next, Test This Area.\n\n" + Limits;
            if (_draft.Model.Rooms.Any(SandboxRules.UsesCastle) && !plan.Features.Contains("castle"))
            {
                Status("Export refused: this draft has castle rooms, and the Studio tools on Fedora are older than 1.5.0 (they would not write the castle data). Nothing was written.", Palette.Error);
                return;
            }
            if (_draft.Model.Rooms.Any(SandboxRules.UsesE2) && !plan.Features.Contains("e2"))
            {
                Status("Export refused: this draft uses smell, listen, search or items on copied rooms, and the Studio tools on Fedora are older than 1.4.0 (they would not write them). Nothing was written.", Palette.Error);
                return;
            }
            if (N("new") + N("changed") == 0) { Status("Nothing to export: Fedora already has this revision.", Palette.Ok); _draft.Model.Revision = _draft.Model.Revision; return; }
            if (!await Confirm("Export to Fedora", text, "Export"))
            {
                Status(NoDialogWindow ? "Export NOT done: Studio could not open the confirmation window. Nothing was written."
                                      : "Export cancelled. Nothing was written.", NoDialogWindow ? Palette.Error : Palette.Muted);
                return;
            }
            _draft.Model.PlanHash = plan.PlanHash;
            var er = await _remote().Export(ProjectJson());
            _draft.Model.PlanHash = "";
            var rep = Parse<SandboxReport>(er);
            if (rep == null) { Status("Export failed: " + Why(er), Palette.Error); return; }
            _exportReport = "Export to " + rep.Destination + "\n" + Lines(rep);
            if (!rep.Passed) { _summaryBox.IsExpanded = true; RefreshSummary(); Status(string.Join(" ", rep.Messages), Palette.Error); return; }
            foreach (var r in _draft.Model.Rooms.Where(r => !r.ReadOnly))
                if (rep.Bases.TryGetValue(r.Id, out var b)) { r.BaseHash = b; r.BaseSource = "live"; r.State = "live"; r.Changed = false; }
            _draft.Model.Revision = rep.Revision;
            SaveDraft(false); RefreshSummary(); Redraw(); ShowRoom();
            Status($"{string.Join(" ", rep.Messages)} Revision {rep.Revision[..12]}.", Palette.Ok);
            ShowGameLines(ExportGameLines.For(rep, _draft.Model.Area, _draft.Model.Rooms.Select(r => r.Id)));
            RefreshHint();
            await RefreshTestLine();
        }
        catch (Exception e)
        {
            // 1.8.2: before this, an error here escaped the click handler with no message on the status line.
            Status("Export to Fedora stopped with an error: " + e.Message + " If the confirmation was accepted, check the review summary " +
                   "and Fedora's export log before exporting again; Studio never overwrites a changed file.", Palette.Error);
        }
        finally { _busy = false; UpdateButtons(); }
    }

    static string Lines(SandboxReport r) =>
        string.Join("\n", r.Files.Select(f => $"  {f.Outcome.ToUpperInvariant(),-16} /{f.File}  {f.Detail}").Concat(r.Messages.Select(m => "  " + m)));

    public async Task TestThisArea()
    {
        if (_draft == null) return;
        if (_draft.HasUnexported || _draft.Model.Revision == "") { Status("Export to Fedora first: the test runs the exact exported revision, and this draft has changes that are not on Fedora.", Palette.Warn); return; }
        if (_testCtl.Busy) { Status("This area's test is already in progress; nothing else was started.", Palette.Muted); return; }
        _test.IsEnabled = false;                       // one click, one request: disabled before the first await
        var msg = await _testCtl.Request(_draft.Model.Area, _draft.Model.Revision);
        if (_testCtl.State == AreaTestController.Phase.Running) _lastRegistered = _draft.Model.Revision;
        Status(msg, _testCtl.State == AreaTestController.Phase.CouldNotRun ? Palette.Error : _testCtl.State == AreaTestController.Phase.Blocked ? Palette.Warn : Palette.Info);
        RenderTest();
    }

    static readonly Regex TestedRx = new(@"R01 revision ([0-9a-f]{64}) of /domains/review/(\S+) ");

    /// <summary>The latest studio-review run, and whether it tested this exact revision.</summary>
    public async Task RefreshTestLine()
    {
        if (_draft == null) { _testLine.Text = ""; return; }
        try
        {
            var lr = await _remote().Latest(SandboxService.ReviewCheckSuite);
            var last = (lr.Json() as JsonArray)?.FirstOrDefault();
            var run = last?["run_id"]?.ToString() ?? "";
            if (run == "") { _testLine.Text = "Test: not tested yet."; return; }
            var st = await _remote().Status(run);
            var rep = st.Json();
            var names = (rep?["modes"] as JsonArray)?.SelectMany(m => (m?["results"] as JsonArray) ?? new JsonArray()).Select(x => x?["name"]?.ToString() ?? "").ToList() ?? new();
            var m = names.Select(n => TestedRx.Match(n + " ")).FirstOrDefault(x => x.Success);
            var status = rep?["status"]?.ToString() ?? last?["status"]?.ToString() ?? "";
            var sameArea = m != null && m.Groups[2].Value == _draft.Model.Area;
            var sameRev = sameArea && m!.Groups[1].Value == _draft.Model.Revision && !_draft.HasUnexported;
            if (sameArea && status != "running") { _lastTestedRev = m!.Groups[1].Value; RefreshHint(); }
            _testLine.Text = status == "running" ? $"Test: running ({run})." :
                !sameArea ? "Test: this area has no test yet (the last test was another area)." :
                !sameRev ? $"Test: the last test ({run}) was for an older revision; the content changed since. Export, then Test This Area." :
                status == "success" ? $"Test: PASSED for this exact revision ({run})." : $"Test: did not pass for this revision ({run}, {status}). View it under Advanced.";
            _testLine.Foreground = status == "success" && sameRev ? Palette.Ok : sameRev ? Palette.Error : Palette.Muted;
        }
        catch { _testLine.Text = "Test: could not read the last result."; }
    }

    async Task Provision()
    {
        if (!await Confirm("Provision the review root",
            "Create exactly this one folder in the game library on Fedora:\n\n  /domains/review   (lib/domains/review)\n\nNothing else is created. Area folders inside it are created only when you export. " +
            "This does not connect anything to the game world.", "Create /domains/review")) { Status("Not created.", Palette.Muted); return; }
        var r = await _remote().ProvisionRoot();
        var rep = Parse<SandboxReport>(r);
        Status(rep == null ? "Provisioning failed: " + Why(r) : string.Join(" ", rep.Messages), rep?.Passed == true ? Palette.Ok : Palette.Error);
        if (rep?.Passed == true) { _rootMissing = false; SeenRoot(true, "Provision Review Root"); UpdateButtons(); }
    }

    // ------------------------------------------------------------------ dialogs (the self-test answers them)
    public Func<string, string, bool>? AutoConfirm { get; set; }
    public Func<string, string[]?>? AutoAsk { get; set; }
    public List<string> DialogLog { get; } = new();

    /// <summary>1.8.2: set when the last Confirm could not find a window to show itself in.</summary>
    public bool NoDialogWindow { get; private set; }

    async Task<bool> Confirm(string title, string text, string yes)
    {
        DialogLog.Add(title + "\n" + text);
        if (AutoConfirm != null) return AutoConfirm(title, text);
        if (MainWindow.DialogOwner(this, _main) is not Window owner) { NoDialogWindow = true; return false; }
        NoDialogWindow = false;
        var result = false;
        var w = new Window { Title = title, Width = 620, Height = 430, Background = Palette.Window, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var yesB = new Button { Content = yes, Padding = new Thickness(14, 6) }; var noB = new Button { Content = "Cancel", Padding = new Thickness(14, 6) };
        yesB.Click += (_, _) => { result = true; w.Close(); }; noB.Click += (_, _) => w.Close();
        var panel = new DockPanel { Margin = new Thickness(16) };
        var row = Row(yesB, noB); row.HorizontalAlignment = HorizontalAlignment.Right; DockPanel.SetDock(row, Dock.Bottom); panel.Children.Add(row);
        panel.Children.Add(new ScrollViewer { Content = new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap } });
        w.Content = panel;
        await w.ShowDialog(owner);
        return result;
    }

    async Task<string[]?> Ask(string title, string text, (string Label, string Value)[] fields, string yes)
    {
        DialogLog.Add(title + "\n" + text + string.Concat(fields.Select(f => "\n" + f.Label + ": " + f.Value)));
        if (AutoAsk != null) return AutoAsk(title);
        if (MainWindow.DialogOwner(this, _main) is not Window owner) return null;
        string[]? result = null;
        var boxes = fields.Select(f => new TextBox { Text = f.Value }).ToList();
        var w = new Window { Title = title, Width = 560, Height = 330, Background = Palette.Window, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var yesB = new Button { Content = yes, Padding = new Thickness(14, 6) }; var noB = new Button { Content = "Cancel", Padding = new Thickness(14, 6) };
        yesB.Click += (_, _) => { result = boxes.Select(b => b.Text ?? "").ToArray(); w.Close(); }; noB.Click += (_, _) => w.Close();
        var p = new StackPanel { Margin = new Thickness(16), Spacing = 6 };
        p.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
        for (int i = 0; i < fields.Length; i++) { p.Children.Add(L(fields[i].Label)); p.Children.Add(boxes[i]); }
        var row = Row(yesB, noB); row.HorizontalAlignment = HorizontalAlignment.Right; row.Margin = new Thickness(0, 10, 0, 0); p.Children.Add(row);
        w.Content = p;
        await w.ShowDialog(owner);
        return result;
    }

    // ------------------------------------------------------------------ inspector
    void OnDraftChanged() { _savedSinceChange = false; Redraw(); RefreshSummary(); UpdateButtons(); RefreshHint(); }

    void AfterHistory(string what)
    {
        if (_draft?.ByKey(_selKey) == null) _selKey = null;
        _savedSinceChange = false; _itemIndex = -1;
        ShowRoom(); Redraw(); RefreshSummary(); UpdateButtons();
        Status(what, Palette.Muted);
    }

    public void Select(SandboxRoom? r)
    {
        _selKey = r?.Key; _itemIndex = r != null && r.Items.Count > 0 ? 0 : -1;
        if (r != null && r.Floor != _floor) _floor = r.Floor;
        ShowRoom(); Redraw(); UpdateButtons(); RefreshHint();
    }

    void ShowRoom()
    {
        var r = Sel; _loading = true;
        try
        {
            _roomTitle.Text = r == null ? (_draft == null ? "No area open" : "No room selected") : $"{r.Id}   ({(r.ReadOnly ? "read-only" : r.Changed || r.BaseHash == "" ? "not on Fedora yet" : "as exported")}{(r.Preserved != null ? ", copied room" : "")})";
            _keyText.Text = r == null ? "" : $"key {r.Key}  at {r.X},{r.Y} floor {r.Floor}";
            _id.Text = r?.Id ?? ""; _short.Text = r?.Short ?? ""; _long.Text = r?.Long ?? "";
            _smell.Text = r?.Smell ?? ""; _listen.Text = r?.Listen ?? ""; _search.Text = r?.Search ?? "";
            _castle.IsChecked = r?.Castle == true;
            _secrets.Text = r == null || _draft == null ? "" : CastleRules.FormatSecrets(r, _draft.Model.Area, _draft.Root);
            _locks.Text = r == null || _draft == null ? "" : CastleRules.FormatLocks(r, _draft.Model.Area, _draft.Root);
            _triggers.Text = r == null ? "" : CastleRules.FormatTriggers(r);
            _light.SelectedIndex = r == null ? -1 : Math.Clamp(r.Light, 0, 3);
            _indoors.IsChecked = r?.Indoors; _noAttack.IsChecked = r?.NoAttack; _noMagic.IsChecked = r?.NoMagic; _noTeleport.IsChecked = r?.NoTeleport;
            _items.ItemsSource = r?.Items.ToList();
            _itemsLabel.Text = $"Examinable items (descriptive details only) ({r?.Items.Count ?? 0})";
            if (r != null && (_itemIndex < 0 || _itemIndex >= r.Items.Count)) _itemIndex = r.Items.Count > 0 ? 0 : -1;
            _items.SelectedIndex = _itemIndex;
            _exits.ItemsSource = r?.Exits.ToList();
            _exitsLabel.Text = $"Exits ({r?.Exits.Count ?? 0})";
            _destRoom.ItemsSource = new[] { "(full path)" }.Concat(_draft?.Model.Rooms.Where(x => x != r).Select(x => x.Id).OrderBy(x => x) ?? Enumerable.Empty<string>()).ToList();
            if (_destRoom.SelectedIndex < 0) _destRoom.SelectedIndex = 0;
            ShowIssuesFor(r);
        }
        finally { _loading = false; }
        ShowItem();
    }

    void ShowIssuesFor(SandboxRoom? r)
    {
        if (r == null || _draft == null) { _roomIssues.Text = ""; return; }
        if (r.ReadOnly) { _roomIssues.Text = "Read-only: " + r.ReadOnlyReason; return; }
        var mine = _draft.Issues().Where(i => i.Key == r.Key && i.Kind != "external").Select(i => i.Text).ToList();
        if (r.Preserved != null)
        {
            var a = PreservedRules.Analyze(r.Preserved.Source);
            var locks = new[] { ("Short", a.ShortLock), ("Long", a.LongLock), ("Exits", a.ExitsLock) }
                .Concat(a.Fatal != null ? Array.Empty<(string, string?)>() : new[] { ("Items", a.Parts["items"].Lock), ("Smell", a.Parts["smell"].Lock), ("Listen", a.Parts["listen"].Lock), ("Search", a.Parts["search"].Lock) })
                .Where(x => x.Item2 != null).Select(x => $"{x.Item1} kept as written: {x.Item2}.");
            mine.Insert(0, $"Copied from {r.Preserved.Origin}. Studio writes only short, long, exits, items, smell, listen and search; everything else is kept exactly as written" +
                (a.Kept.Count > 0 ? " (" + string.Join("; ", a.Kept.Take(6)) + (a.Kept.Count > 6 ? "; ..." : "") + ")" : "") + ".");
            mine.InsertRange(1, locks);
        }
        _roomIssues.Text = mine.Count == 0 ? "" : string.Join("\n", mine);
    }

    void ShowItem()
    {
        var r = Sel; _loading = true;
        try
        {
            var it = r != null && _itemIndex >= 0 && _itemIndex < r.Items.Count ? r.Items[_itemIndex] : null;
            _itemNames.Text = it == null ? "" : string.Join(", ", it.Names); _itemDesc.Text = it?.Description ?? "";
        }
        finally { _loading = false; }
        UpdateButtons();
    }

    void Field(string name, Action<SandboxRoom> set)
    {
        if (_loading || _draft == null || Sel is not { ReadOnly: false } r) return;
        _draft.Edit(r, name, set);
        ShowIssuesFor(r);
    }

    void Prop(Action<SandboxRoom> set)
    {
        if (_loading || _draft == null || Sel is not { ReadOnly: false } r) return;
        _draft.Change(r, set);
    }

    void ItemField(string name, Action<RoomDetail> set)
    {
        if (_loading || _draft == null || Sel is not { ReadOnly: false } r || _itemIndex < 0 || _itemIndex >= r.Items.Count) return;
        var idx = _itemIndex;
        _draft.Edit(r, "item" + idx + name, x => set(x.Items[idx]));
        _loading = true; _items.ItemsSource = r.Items.ToList(); _items.SelectedIndex = idx; _loading = false;
        ShowIssuesFor(r);
    }

    void AddItem()
    {
        if (_draft == null || Sel is not { ReadOnly: false } r) return;
        _draft.Change(r, x => x.Items.Add(new RoomDetail()), "items");
        _itemIndex = r.Items.Count - 1; ShowRoom();
        Status("Item added: type the names (comma separated) and what a player sees.", Palette.Muted);
    }

    void RemoveItem()
    {
        if (_draft == null || Sel is not { ReadOnly: false } r || _itemIndex < 0 || _itemIndex >= r.Items.Count) return;
        var idx = _itemIndex;
        _draft.Change(r, x => x.Items.RemoveAt(idx), "items");
        _itemIndex = Math.Min(idx, r.Items.Count - 1); ShowRoom();
    }

    void Rename()
    {
        if (_draft == null || Sel is not { } r) return;
        var msg = _draft.Rename(r, (_id.Text ?? "").Trim());
        Status(msg == "" ? "Same ID; nothing changed." : msg, msg.StartsWith("Renamed") ? Palette.Ok : Palette.Error);
        ShowRoom();
    }

    string ExitLabel(SandboxExit e)
    {
        if (_draft == null) return $"{e.Direction} -> {e.Destination}";
        var to = _draft.Model.Rooms.FirstOrDefault(x => _draft.PathOf(x) == e.Destination);
        var prefix = $"/{_draft.Root}/{_draft.Model.Area}/";
        if (to == null) return e.Destination.StartsWith(prefix) && !e.Destination[prefix.Length..].Contains('/')
            ? $"{e.Direction} -> {e.Destination[prefix.Length..]}   (NOT A ROOM OF THIS AREA)" : $"{e.Direction} -> {e.Destination}   (outside this area)";
        var me = Sel;
        var back = me != null && to.Exits.Any(x => x.Destination == _draft.PathOf(me));
        return $"{e.Direction} -> {to.Id}{(to.Floor != me?.Floor ? $" (floor {to.Floor})" : "")}{(back ? "" : "   one-way")}";
    }

    void AddExit()
    {
        if (_draft == null || Sel is not { } r) return;
        var dir = _dir.SelectedItem as string == "(custom name)" ? (_custom.Text ?? "").Trim() : _dir.SelectedItem as string ?? "";
        var dest = _destRoom.SelectedIndex > 0 && _draft.Model.Rooms.FirstOrDefault(x => x.Id == (string)_destRoom.SelectedItem!) is { } t ? _draft.PathOf(t) : (_destPath.Text ?? "").Trim();
        if (dest.EndsWith(".c")) dest = dest[..^2];
        var msg = _draft.Connect(r, dir, dest, _exitTwoWay.IsChecked == true);
        Status(msg, msg.Contains("not allowed") || msg.Contains("not a mudlib") || msg.Contains("read-only:") ? Palette.Error : Palette.Ok);
        ShowRoom();
    }

    void RemoveExit()
    {
        if (_draft == null || Sel is not { } r || _exits.SelectedItem is not SandboxExit e) return;
        var x = r.Exits.FirstOrDefault(q => q.Direction == e.Direction);
        if (x == null) return;
        Status(_draft.RemoveExit(r, x), Palette.Ok); ShowRoom();
    }

    public async Task DeleteRoom()
    {
        if (_draft == null || Sel is not { } r) return;
        if (r.ReadOnly) { Status($"{r.Id} is read-only: Studio does not delete it.", Palette.Error); return; }
        var impact = _draft.Impact(r);
        if (!await Confirm("Delete room from the draft", impact.Describe(_draft.Root, _draft.Model.Area), "Delete from Draft")) { Status("Not deleted.", Palette.Muted); return; }
        var msg = _draft.Delete(r, impact);
        _selKey = null; Status(msg, msg.StartsWith("Deleted") ? Palette.Ok : Palette.Error);
        ShowRoom(); UpdateButtons();
    }

    // ------------------------------------------------------------------ review summary
    void RefreshSummary()
    {
        if (_draft == null) { _summary.Text = ""; _summaryBox.Header = "Review summary"; return; }
        var iss = _draft.Issues();
        int C(string k) => iss.Count(i => i.Kind == k);
        _summaryBox.Header = $"Review summary: {_draft.Model.Rooms.Count} room(s); {C("unfinished")} unfinished, {C("invalid")} invalid, {C("reference")} broken reference(s), {C("external")} note(s)";
        var src = _draft.Model.Source;
        var lines = new List<string>
        {
            $"Area /{_draft.Root}/{_draft.Model.Area}/   exported revision: {(_draft.Model.Revision == "" ? "none" : _draft.Model.Revision[..12])}{(_draft.HasUnexported ? "   (draft has changes not on Fedora)" : "")}",
            $"Source: {src.Kind}{(src.Source != "" ? " " + src.Source : "")}{(src.Creator != "" ? "; creator " + src.Creator : "")}{(src.License != "" ? "; license " + src.License : "")}{(src.Permission != "" ? "; permission " + src.Permission : "")}{(src.Attribution != "" ? "; attribution " + src.Attribution : "")}",
        };
        foreach (var g in new[] { ("unfinished", "Unfinished (export waits for these)"), ("invalid", "Invalid"), ("reference", "Broken references"), ("external", "Notes") })
        {
            var items = iss.Where(i => i.Kind == g.Item1).ToList();
            if (items.Count == 0) continue;
            lines.Add(""); lines.Add(g.Item2 + ":"); lines.AddRange(items.Select(i => "  " + i.Text));
        }
        if (_exportReport != "") { lines.Add(""); lines.Add(_exportReport); }
        _summary.Text = string.Join("\n", lines);
        ShowIssuesFor(Sel);
    }

    // ------------------------------------------------------------------ map
    public (int X, int Y) Origin => _origin;

    void Redraw()
    {
        _canvas.Children.Clear();
        _floorText.Text = $"floor {_floor}";
        if (_draft == null) { _canvas.Width = 600; _canvas.Height = 300; return; }
        var m = _draft.Model;
        var rooms = m.Rooms.Where(r => r.Floor == _floor).ToList();
        var all = m.Rooms.ToList();
        int minX = Math.Min(0, all.Select(r => r.X).DefaultIfEmpty(0).Min()) - 2, minY = Math.Min(0, all.Select(r => r.Y).DefaultIfEmpty(0).Min()) - 2;
        int maxX = Math.Max(minX + 11, all.Select(r => r.X).DefaultIfEmpty(0).Max() + 2), maxY = Math.Max(minY + 7, all.Select(r => r.Y).DefaultIfEmpty(0).Max() + 2);
        _origin = (minX, minY);
        _canvas.Width = (maxX - minX + 1) * CellW; _canvas.Height = (maxY - minY + 1) * CellH;
        Point Centre(SandboxRoom r) => new((r.X - minX) * CellW + CellW / 2, (r.Y - minY) * CellH + CellH / 2);
        var issues = _draft.Issues();

        for (int x = minX; x <= maxX; x++)
            for (int y = minY; y <= maxY; y++)
            {
                if (rooms.Any(r => r.X == x && r.Y == y)) continue;
                var cell = new Rectangle { Width = BoxW, Height = BoxH, Stroke = Palette.EmptyCell, StrokeThickness = 1, StrokeDashArray = new AvaloniaList<double> { 3, 3 }, Tag = "empty" };
                Canvas.SetLeft(cell, (x - minX) * CellW + (CellW - BoxW) / 2); Canvas.SetTop(cell, (y - minY) * CellH + (CellH - BoxH) / 2);
                _canvas.Children.Add(cell);
            }

        var drawn = new HashSet<(string, string)>();
        foreach (var r in rooms)
            foreach (var e in r.Exits.Where(e => Planar.Contains(e.Direction)))
            {
                var to = rooms.FirstOrDefault(t => _draft.PathOf(t) == e.Destination);
                if (to == null || drawn.Contains((to.Key, r.Key))) continue;
                var twoWay = to.Exits.Any(b => b.Destination == _draft.PathOf(r));
                drawn.Add((r.Key, to.Key));
                var line = new Line { StartPoint = Centre(r), EndPoint = Centre(to), Stroke = twoWay ? Palette.Link : Palette.Info, StrokeThickness = twoWay ? 3 : 2, Tag = twoWay ? "two-way" : "one-way" };
                if (!twoWay) line.StrokeDashArray = new AvaloniaList<double> { 4, 3 };
                _canvas.Children.Add(line);
                if (!twoWay)
                {
                    var a = Centre(r); var b = Centre(to); var v = b - a; var len = Math.Sqrt(v.X * v.X + v.Y * v.Y); if (len < 1) continue;
                    var u = new Vector(v.X / len, v.Y / len); var tip = b - u * 34; var n = new Vector(-u.Y, u.X);
                    _canvas.Children.Add(new Polygon { Points = new List<Point> { tip, tip - u * 10 + n * 6, tip - u * 10 - n * 6 }, Fill = Palette.Info, Tag = "arrow" });
                }
            }

        foreach (var r in rooms)
        {
            var mine = issues.Where(i => i.Key == r.Key).ToList();
            var other = r.Exits.Where(e => !Planar.Contains(e.Direction) || rooms.All(t => _draft.PathOf(t) != e.Destination))
                               .Select(e => e.Direction switch { "up" => "up", "down" => "down", _ => e.Direction }).ToList();
            var border = r.Key == _selKey ? Palette.Selected : r.Key == _connectFrom ? Palette.Info
                       : mine.Any(i => i.Kind is "invalid" or "reference") ? Palette.Error : mine.Any(i => i.Kind == "unfinished") ? Palette.Warn : Palette.RoomBorder;
            var box = new Border
            {
                Width = BoxW, Height = BoxH, CornerRadius = new CornerRadius(5), Tag = "room:" + r.Key,
                Background = r.ReadOnly ? Palette.RoomReadOnly : r.Changed || r.BaseHash == "" ? Palette.RoomNew : Palette.Room,
                BorderBrush = border, BorderThickness = new Thickness(r.Key == _selKey || r.Key == _connectFrom ? 3 : 2),
                Child = new TextBlock
                {
                    FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 2), Foreground = Palette.Text,
                    Text = r.Id + (mine.Any(i => i.Kind == "unfinished") ? "  (unfinished)" : "") + "\n" + Cut(r.Short, 22) + (other.Count > 0 ? "\n+ " + string.Join(", ", other) : ""),
                },
            };
            Canvas.SetLeft(box, (r.X - minX) * CellW + (CellW - BoxW) / 2); Canvas.SetTop(box, (r.Y - minY) * CellH + (CellH - BoxH) / 2);
            _canvas.Children.Add(box);
        }
    }

    (int X, int Y) CellAt(Point p) => ((int)Math.Floor(p.X / CellW) + _origin.X, (int)Math.Floor(p.Y / CellH) + _origin.Y);

    void CanvasPressed(object? s, PointerPressedEventArgs e)
    {
        var pt = e.GetCurrentPoint(_canvas);
        if (pt.Properties.IsRightButtonPressed || pt.Properties.IsMiddleButtonPressed) { _panFrom = e.GetPosition(_scroll); _panOffset = _scroll.Offset; e.Pointer.Capture(_canvas); return; }
        var (x, y) = CellAt(e.GetPosition(_canvas));
        PressCell(x, y);
        if (_painting || _dragKey != null) e.Pointer.Capture(_canvas);
    }

    void CanvasMoved(object? s, PointerEventArgs e)
    {
        if (_panFrom is { } from) { var d = e.GetPosition(_scroll) - from; _scroll.Offset = new Vector(Math.Max(0, _panOffset.X - d.X), Math.Max(0, _panOffset.Y - d.Y)); return; }
        if (_painting) { var (x, y) = CellAt(e.GetPosition(_canvas)); DragCell(x, y); }
    }

    void CanvasReleased(object? s, PointerReleasedEventArgs e)
    {
        if (_panFrom != null) { _panFrom = null; e.Pointer.Capture(null); return; }
        var (x, y) = CellAt(e.GetPosition(_canvas));
        ReleaseCell(x, y);
        e.Pointer.Capture(null);
    }

    /// <summary>Pointer press on a grid cell (also driven by the self-test).</summary>
    public void PressCell(int x, int y)
    {
        if (_draft == null || _busy) return;
        var r = _draft.At(x, y, _floor);
        switch (_tool)
        {
            case Tool.Paint:
                if (r != null) { Select(r); return; }
                _draft.BeginStroke(); _painting = true;
                var made = _draft.PaintCell(x, y, _floor);
                if (made != null) { _selKey = made.Key; ShowRoom(); }
                return;
            case Tool.Select:
                if (r == null) { Select(null); Status($"Empty cell {x},{y} on floor {_floor}.", Palette.Muted); return; }
                Select(r); _dragKey = r.Key; return;
            case Tool.Connect:
                if (r == null) { _connectFrom = null; Redraw(); return; }
                if (_connectFrom == null || _connectFrom == r.Key) { _connectFrom = _connectFrom == r.Key ? null : r.Key; Select(r); if (_connectFrom != null) Status($"Connect from {r.Id}: click the room to connect to (Floor +/- for the room above or below).", Palette.Info); return; }
                var a = _draft.ByKey(_connectFrom)!; _connectFrom = null;
                var dir = AreaDraft.DirectionBetween(a, r);
                if (dir == null)
                {
                    Select(a); _destRoom.SelectedItem = r.Id;
                    Status($"{r.Id} is not a compass neighbour of {a.Id} (nor straight above or below). Choose a direction or a custom name under Add an exit, then press Add Exit.", Palette.Warn);
                    return;
                }
                var msg = _draft.Connect(a, dir, _draft.PathOf(r), _twoWay.IsChecked == true);
                Select(a);
                Status(msg, msg.Contains("read-only") || msg.Contains("not allowed") ? Palette.Error : Palette.Ok);
                return;
        }
    }

    public void DragCell(int x, int y)
    {
        if (_draft == null || !_painting) return;
        var made = _draft.PaintCell(x, y, _floor);
        if (made != null) { _selKey = made.Key; ShowRoom(); }
    }

    public void ReleaseCell(int x, int y)
    {
        if (_draft == null) return;
        if (_painting)
        {
            _painting = false;
            var added = _draft.EndStroke(_autoJoin.IsChecked == true);
            Status(added > 0 ? $"Rooms created; {added} exit(s) joined because Join painted neighbours is on." : "Rooms created (no exits: connect them with the Connect tool or Add Exit). Click one to describe it.", Palette.Ok);
            ShowRoom(); UpdateButtons(); return;
        }
        if (_dragKey != null)
        {
            var r = _draft.ByKey(_dragKey); _dragKey = null;
            if (r == null || (r.X == x && r.Y == y)) return;
            var msg = _draft.Move(r, x, y, _floor);
            Status(msg, msg.StartsWith("Moved") ? Palette.Ok : Palette.Error);
            ShowRoom();
        }
    }

    // ------------------------------------------------------------------ 1.3.0 menu bar surface (MainWindow.Menu.cs)
    // The menu and its shortcuts press these same buttons, so they run the same code and share their enabled state.
    public Button SaveDraftButton => _saveDraft;
    public Button ExportButton => _export;
    public Button CloseAreaButton => _closeArea;
    public Button CopyExistingButton => _copyExisting;
    public Button OpenDraftButton => _openDraft;
    public Button DeleteRoomButton => _delete;
    public Button ResetViewButton => _resetView;
    public Button ZoomInButton => _zoomIn;
    public Button ZoomOutButton => _zoomOut;
    public Button FloorUpButton => _floorUp;
    public Button FloorDownButton => _floorDown;
    public Button HintsButton => _hideHints;
    public bool HintsHidden => _hintsHidden;
    public bool Busy => _busy;
    public List<string> DraftNames() => _store.List();
    /// <summary>File > Open Draft > name: choose it in the start page's draft list (Open Draft then opens it).</summary>
    public void ChooseDraft(string name) { RefreshDrafts(); _drafts.SelectedItem = name; }
    /// <summary>File > New Area: the start page's Area name box (Close Area runs first when an area is open).</summary>
    public void FocusNewArea() => _startName.Focus();
    public bool NewAreaFocused => _startName.IsFocused;
    public double Zoom => _zoom;
    public int Floor => _floor;
    public Vector ViewOffset => _scroll.Offset;
    public Size ViewSize => _scroll.Viewport;
    public void TestSetView(double zoom, Vector offset) { SetZoom(zoom); _scroll.UpdateLayout(); _scroll.Offset = offset; }

    // review-root status as Fedora last reported it (Help > Connection and Review Root)
    bool? _rootSeen; DateTime _rootSeenAt; string _rootSeenBy = "";
    void SeenRoot(bool exists, string by) { _rootSeen = exists; _rootSeenAt = DateTime.Now; _rootSeenBy = by; }
    public string RootStatus => _rootSeen == null ? "Review root /domains/review: not checked in this session."
        : $"Review root /domains/review: {(_rootSeen == true ? "exists" : "does not exist")} (Fedora, {_rootSeenBy}, {_rootSeenAt:HH:mm:ss}).";
    /// <summary>Read-only check: the same `review.sh load` Open from Fedora uses (it only lists files).</summary>
    public async Task<string> CheckRootNow()
    {
        var area = _draft?.Model.Area is { Length: > 0 } a ? a : "studio_status";
        var r = await _remote().Load(area);
        var m = Parse<SandboxAreaModel>(r);
        if (m == null || r.ExitCode != 0 || m.Root != SandboxRules.ReviewRootRel) return "Review root /domains/review: could not check (" + Why(r) + ").";
        SeenRoot(m.RootExists, "Check Now");
        return RootStatus;
    }

    // ------------------------------------------------------------------ test hooks
    /// <summary>Window self-test only: an in-process Fedora on a disposable lib, a fake suite start and a
    /// throwaway draft folder. Never used by the normal application.</summary>
    public void UseOffline(Func<IReviewRemote> remote, Func<IQueueRunner> runner, string draftFolder)
    { _remote = remote; _testCtl = NewController(runner); _store = new AreaProjectStore(draftFolder); _draft = null; RefreshDrafts(); ShowRoom(); Redraw(); ShowStartOrEditor(); UpdateButtons(); }
    public void TestSetArea(string a) => _areaBox.Text = a;
    public void TestSetName(string n) => _startName.Text = n;
    public string TestId => _areaBox.Text ?? "";
    public string StartDestination => _startDest.Text ?? "";
    public string StartWhy => _startWhy.Text ?? "";
    public bool StartVisible => _startScreen.IsVisible;
    public bool EditorVisible => _editor.IsVisible;
    public Button CreateButton => _new;
    public AreaTestController TestController => _testCtl;
    public Border TestPanel => _testPanel;
    public bool PaintSelected => _tool == Tool.Paint;
    public string TestHead => _testHead.Text ?? "";
    public int TestFailureLines => _testFailures.Children.Count;
    public void TestSetTool(string t) => SetTool(t == "paint" ? Tool.Paint : t == "select" ? Tool.Select : Tool.Connect);
    public void TestSetFloor(int f) { _floor = f; Redraw(); }
    public void TestAutoJoin(bool on) => _autoJoin.IsChecked = on;
    public void TestTwoWay(bool on) => _twoWay.IsChecked = on;
    public string StatusText => _status.Text ?? "";
    public string SummaryText => _summary.Text ?? "";
    public string TestLine => _testLine.Text ?? "";
    public Canvas Map => _canvas;
    public TextBox ShortBox => _short;
    public TextBox LongBox => _long;
    public TextBox SmellBox => _smell;
    public TextBox SecretsBox => _secrets;
    public CheckBox CastleBox => _castle;
    public TextBox ListenBox => _listen;
    public TextBox SearchBox => _search;
    public TextBox ItemNamesBox => _itemNames;
    public TextBox ItemDescBox => _itemDesc;
    public Button AddItemButton => _addItem;
    public Button UndoButton => _undo;
    public Button RedoButton => _redo;
    public IEnumerable<Button> MainButtons => new[] { _new, _openDraft, _saveDraft, _export, _test, _tPaint, _tSelect, _tConnect, _undo, _redo, _floorUp, _zoomIn, _resetView };
    public IEnumerable<Button> AllButtons => this.GetLogicalDescendants().OfType<Button>();
    public bool ProvisionOffered => _provision.IsVisible;
    public Button AddExitButton => _addExit;
    public ComboBox LightBox => _light;
    public string RoomIssuesText => _roomIssues.Text ?? "";
    public void TestSelect(string id) { _selKey = _draft?.Model.Rooms.FirstOrDefault(r => r.Id == id)?.Key; ShowRoom(); UpdateButtons(); }
    public void TestAddExit(string dir, string? roomId, string? path, bool twoWay)
    {
        _dir.SelectedItem = SandboxRules.IsStandard(dir) ? dir : "(custom name)"; if (!SandboxRules.IsStandard(dir)) _custom.Text = dir;
        if (roomId != null) _destRoom.SelectedItem = roomId; else { _destRoom.SelectedIndex = 0; _destPath.Text = path; }
        _exitTwoWay.IsChecked = twoWay; AddExit();
    }
}
