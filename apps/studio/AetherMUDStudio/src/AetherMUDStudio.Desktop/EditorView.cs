using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;

namespace AetherMUDStudio.Desktop;

/// <summary>Studio 2.0.0 (plan step 2 and 3, built 2026-12-11): the LPC editor. Every edit is a draft kept on Fedora
/// (staff.sh draft-save; staging/drafts/&lt;character&gt;/), never the live lib. Check compiles the draft in a throwaway
/// copy of the game; Diff shows it against the live file; Send for review files a write request that an admin approves
/// on the Staff tab and the owner applies on Fedora. Where a rank may write is the server's rule (owner 2026-11-28):
/// domain wizards their own domain, coding wizards their own realm, admins /domains and /realms; nobody /secure, /std,
/// /cmds, /log or save data. Studio never runs update; it shows the command.</summary>
public sealed class EditorView : UserControl
{
    readonly MainWindow _owner;
    public readonly TextBox PathBox = new() { Watermark = "file to edit, e.g. domains/Praxis/room.c", MinWidth = 320 };
    public readonly Button OpenButton = new() { Content = "Open" };
    public readonly Button SaveButton = new() { Content = "Save draft" };
    public readonly Button CheckButton = new() { Content = "Compile check" };
    public readonly Button DiffButton = new() { Content = "Diff" };
    public readonly Button SendButton = new() { Content = "Send for review" };
    public readonly Button DeleteButton = new() { Content = "Delete draft" };
    public readonly TextBox Note = new() { Watermark = "note for the reviewer (optional)", Width = 260 };
    public readonly ListBox Drafts = new();
    public readonly TextBlock Writable = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Palette.Muted, Margin = new Thickness(0, 0, 0, 6) };
    public readonly TextBox Requests = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, FontSize = 12, Height = 160 };
    public readonly TextEditor Editor = new()
    {
        ShowLineNumbers = true, FontSize = 13, WordWrap = false,
        FontFamily = new FontFamily("Cascadia Mono, Consolas, DejaVu Sans Mono, Menlo, monospace"),
        Background = new SolidColorBrush(Color.Parse("#1e1e1e")), Foreground = new SolidColorBrush(Color.Parse("#d4d4d4")),
        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
    };
    public readonly TextBox Output = new()
    {
        IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, FontSize = 12,
        FontFamily = new FontFamily("Cascadia Mono, Consolas, DejaVu Sans Mono, Menlo, monospace"),
    };
    public readonly TextBlock Status = new() { FontSize = 12, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap };
    readonly Border _loginNote;
    readonly Grid _body;
    string _path = "";
    string _savedText = "";
    bool _busy;
    /// <summary>2.0.1: a second Open (or Delete) within the same request confirms discarding unsaved edits.</summary>
    string? _armed;

    public const string LoginText = "Log in on the Staff tab first. The game decides your rank and where you may write.";

    public EditorView(MainWindow owner)
    {
        _owner = owner;
        Editor.SyntaxHighlighting = Lpc.Value;
        _loginNote = new Border { Padding = new Thickness(16), Child = new TextBlock { Text = LoginText, TextWrapping = TextWrapping.Wrap, FontSize = 14 } };
        var bar = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 6) };
        foreach (var c in new Control[] { PathBox, OpenButton, SaveButton, CheckButton, DiffButton, Note, SendButton, DeleteButton })
        { c.Margin = new Thickness(0, 0, 6, 4); bar.Children.Add(c); }

        var left = new DockPanel { Margin = new Thickness(8, 0, 4, 8) };
        var draftsHead = new TextBlock { Text = "My drafts", FontWeight = FontWeight.Bold, Margin = new Thickness(0, 0, 0, 4) };
        var reqHead = new TextBlock { Text = "My requests", FontWeight = FontWeight.Bold, Margin = new Thickness(0, 6, 0, 4) };
        DockPanel.SetDock(draftsHead, Dock.Top); left.Children.Add(draftsHead);
        DockPanel.SetDock(Writable, Dock.Top); left.Children.Add(Writable);
        DockPanel.SetDock(Requests, Dock.Bottom); left.Children.Add(Requests);
        DockPanel.SetDock(reqHead, Dock.Bottom); left.Children.Add(reqHead);
        left.Children.Add(Drafts);

        var center = new Grid { RowDefinitions = new RowDefinitions("*,4,180"), Margin = new Thickness(4, 0, 8, 8) };
        var edBorder = new Border { BorderBrush = Palette.Muted, BorderThickness = new Thickness(1), Child = Editor };
        Grid.SetRow(edBorder, 0); center.Children.Add(edBorder);
        var hsplit = new GridSplitter { Background = Palette.Muted, ResizeDirection = GridResizeDirection.Rows };
        Grid.SetRow(hsplit, 1); center.Children.Add(hsplit);
        var outPanel = new DockPanel();
        DockPanel.SetDock(Status, Dock.Bottom); outPanel.Children.Add(Status); outPanel.Children.Add(Output);
        Grid.SetRow(outPanel, 2); center.Children.Add(outPanel);

        _body = new Grid { ColumnDefinitions = new ColumnDefinitions("280,4,*") };
        Grid.SetColumn(left, 0); _body.Children.Add(left);
        var split = new GridSplitter { Background = Palette.Muted, ResizeDirection = GridResizeDirection.Columns };
        Grid.SetColumn(split, 1); _body.Children.Add(split);
        Grid.SetColumn(center, 2); _body.Children.Add(center);

        var root = new DockPanel();
        var intro = new TextBlock
        {
            Text = "Edit LPC files as drafts on the server. Compile check and Diff never touch the game; Send for review asks an admin, " +
                   "and the owner puts approved files live. Studio shows the update command, it never runs it.",
            Margin = new Thickness(10, 6, 10, 0), FontSize = 12, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap,
        };
        DockPanel.SetDock(intro, Dock.Top); root.Children.Add(intro);
        DockPanel.SetDock(bar, Dock.Top); root.Children.Add(bar);
        DockPanel.SetDock(_loginNote, Dock.Top); root.Children.Add(_loginNote);
        root.Children.Add(_body);
        Content = root;

        OpenButton.Click += async (_, _) => await Open(PathBox.Text ?? "");
        PathBox.KeyDown += async (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) await Open(PathBox.Text ?? ""); };
        SaveButton.Click += async (_, _) => await Save();
        CheckButton.Click += async (_, _) => await Check();
        DiffButton.Click += async (_, _) => await Diff();
        SendButton.Click += async (_, _) => await Send();
        DeleteButton.Click += async (_, _) => await Delete();
        Drafts.DoubleTapped += async (_, _) => { if (Drafts.SelectedItem is string p) await Open(p); };
        Editor.TextChanged += (_, _) => NoteDirty();
        Refresh();
    }

    public bool Dirty => _path.Length > 0 && Editor.Text != _savedText;

    void NoteDirty() => SaveButton.Content = Dirty ? "Save draft *" : "Save draft";

    /// <summary>Called when the staff session changes.</summary>
    public void Refresh()
    {
        var on = _owner.Staff != null;
        _loginNote.IsVisible = !on; _body.IsEnabled = on;
        foreach (var b in new[] { OpenButton, SaveButton, CheckButton, DiffButton, SendButton, DeleteButton }) b.IsEnabled = on;
        if (!on) { Drafts.ItemsSource = null; Requests.Text = ""; Writable.Text = ""; }
    }

    public async Task OnShown() { Refresh(); if (_owner.Staff != null) await Lists(); }

    async Task<JsonNode?> Call(string verb, object payload)
    {
        var s = _owner.Staff;
        if (s == null) { Refresh(); return null; }
        var json = JsonSerializer.Serialize(payload).Replace("\"__TOKEN__\"", JsonSerializer.Serialize(s.Token));
        var r = await _owner.CallStaff(verb, json);
        JsonNode? j = null;
        try { j = JsonNode.Parse(r.Stdout); } catch { }
        if (j == null || j["ok"]?.GetValue<bool>() != true)
        {
            var err = j?["error"]?.GetValue<string>() ?? (r.Message.Length > 0 ? r.Message : "no answer from Fedora");
            Status.Text = "Refused: " + err + ".";
            if (err == "no session") { _owner.Staff = null; _owner.NoteStaff(); }
            return null;
        }
        return j;
    }

    async Task Guard(Func<Task> f)
    {
        if (_busy) { Status.Text = "Wait for the last action to finish."; return; }
        _busy = true;
        try { await f(); } finally { _busy = false; }
    }

    async Task Lists()
    {
        var d = await Call("draft-list", new { token = "__TOKEN__" });
        if (d != null)
        {
            Drafts.ItemsSource = (d["drafts"] as JsonArray ?? new()).Select(x => x?["path"]?.GetValue<string>() ?? "").Where(x => x.Length > 0).ToList();
            var w = (d["writable"] as JsonArray ?? new()).Select(x => "/" + x?.GetValue<string>()).ToList();
            Writable.Text = w.Count == 0 ? "Your rank writes no files from Studio." : "You may write in: " + string.Join(", ", w);
        }
        var q = await Call("file-status", new { token = "__TOKEN__" });
        if (q != null)
        {
            var rows = (q["requests"] as JsonArray ?? new()).Select(x =>
                $"{x?["state"]?.GetValue<string>(),-9} {x?["path"]?.GetValue<string>()}  ({x?["id"]?.GetValue<string>()})").ToList();
            Requests.Text = rows.Count == 0 ? "(none)" : string.Join("\n", rows);
        }
    }

    static string Clean(string p) => p.Trim().TrimStart('/');

    public Task Open(string path) => Guard(async () =>
    {
        path = Clean(path);
        if (path.Length == 0) { Status.Text = "Type a file path first."; return; }
        if (Dirty && path != _path && _armed != "open:" + path)
        {
            _armed = "open:" + path;
            Status.Text = $"/{_path} has unsaved changes. Save draft first, or press Open again to discard them.";
            return;
        }
        _armed = null;
        var j = await Call("draft-load", new { token = "__TOKEN__", path });
        if (j == null) return;
        _path = j["path"]?.GetValue<string>() ?? path;
        _savedText = j["text"]?.GetValue<string>() ?? "";
        Editor.Text = _savedText;
        Editor.ScrollToHome();
        PathBox.Text = "/" + _path;
        var draft = j["draft"]?.GetValue<bool>() == true; var live = j["live"]?.GetValue<bool>() == true;
        Status.Text = draft ? $"/{_path}: your saved draft." : live ? $"/{_path}: the live file (nothing saved yet)." : $"/{_path}: a new file.";
        Output.Text = "";
        NoteDirty();
    });

    async Task<bool> SaveNow()
    {
        if (_path.Length == 0) { Status.Text = "Open a file first."; return false; }
        var text = Editor.Text ?? "";
        var j = await Call("draft-save", new { token = "__TOKEN__", path = _path, text });
        if (j == null) return false;
        _savedText = text;
        NoteDirty();
        Status.Text = $"Draft saved: /{_path} ({j["bytes"]} bytes). The live game is unchanged.";
        return true;
    }

    Task Save() => Guard(async () => { if (await SaveNow()) await Lists(); });

    Task Check() => Guard(async () =>
    {
        if (!_path.EndsWith(".c")) { Status.Text = "Only .c files can be compile-checked."; return; }
        if (Dirty && !await SaveNow()) return;
        Status.Text = "Compiling in a throwaway copy of the game (about a minute)...";
        Output.Text = "";
        var j = await Call("draft-check", new { token = "__TOKEN__", path = _path });
        if (j == null) return;
        var pass = j["pass"]?.GetValue<bool>() == true;
        Output.Text = j["output"]?.GetValue<string>() ?? "";
        Status.Text = pass ? $"PASS: /{_path} compiles." : $"FAIL: /{_path} does not compile; the error is below.";
    });

    Task Diff() => Guard(async () =>
    {
        if (Dirty && !await SaveNow()) return;
        var j = await Call("draft-diff", new { token = "__TOKEN__", path = _path });
        if (j == null) return;
        Output.Text = j["diff"]?.GetValue<string>() ?? "";
        Status.Text = j["new_file"]?.GetValue<bool>() == true ? $"/{_path} is a new file." : $"Diff of /{_path}: live (-) against your draft (+).";
    });

    Task Send() => Guard(async () =>
    {
        if (Dirty && !await SaveNow()) return;
        var j = await Call("file-request", new { token = "__TOKEN__", path = _path, note = Note.Text ?? "" });
        if (j == null) return;
        Note.Text = "";
        Status.Text = $"Sent for review as request {j["id"]}. An admin approves it on the Staff tab; then the owner puts it live " +
                      (_path.EndsWith(".c") ? $"and someone types: update /{_path[..^2]}" : ".");
        await Lists();
    });

    Task Delete() => Guard(async () =>
    {
        if (_path.Length == 0) return;
        if (_armed != "delete:" + _path)
        {
            _armed = "delete:" + _path;
            Status.Text = $"Press Delete draft again to delete your draft of /{_path}. The live file is not touched.";
            return;
        }
        _armed = null;
        var j = await Call("draft-delete", new { token = "__TOKEN__", path = _path });
        if (j == null) return;
        Status.Text = $"Draft of /{_path} deleted. The live file is unchanged.";
        _savedText = ""; Editor.Text = ""; _path = ""; NoteDirty();
        await Lists();
    });

    /// <summary>LPC highlighting: C keywords plus LPC types, modifiers and the (: :) function pointer brackets.</summary>
    public static readonly Lazy<IHighlightingDefinition> Lpc = new(() =>
    {
        const string xshd = """
<SyntaxDefinition name="LPC" extensions=".c;.h" xmlns="http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008">
  <Color name="Comment" foreground="#6A9955" />
  <Color name="String" foreground="#CE9178" />
  <Color name="Keyword" foreground="#569CD6" />
  <Color name="Type" foreground="#4EC9B0" />
  <Color name="Preproc" foreground="#C586C0" />
  <Color name="Number" foreground="#B5CEA8" />
  <Color name="Pointer" foreground="#DCDCAA" />
  <RuleSet>
    <Span color="Comment" begin="/\*" end="\*/" multiline="true" />
    <Span color="Comment" begin="//" />
    <Span color="Preproc" begin="^\s*\#" />
    <Span color="String"><Begin>"</Begin><End>"</End><RuleSet><Span begin="\\" end="." /></RuleSet></Span>
    <Span color="String"><Begin>'</Begin><End>'</End><RuleSet><Span begin="\\" end="." /></RuleSet></Span>
    <Keywords color="Keyword">
      <Word>if</Word><Word>else</Word><Word>for</Word><Word>foreach</Word><Word>while</Word><Word>do</Word><Word>switch</Word>
      <Word>case</Word><Word>default</Word><Word>break</Word><Word>continue</Word><Word>return</Word><Word>inherit</Word>
      <Word>in</Word><Word>catch</Word><Word>sscanf</Word><Word>new</Word><Word>efun</Word>
      <Word>static</Word><Word>private</Word><Word>public</Word><Word>protected</Word><Word>nomask</Word><Word>varargs</Word>
      <Word>nosave</Word>
    </Keywords>
    <Keywords color="Type">
      <Word>int</Word><Word>string</Word><Word>object</Word><Word>mapping</Word><Word>mixed</Word><Word>void</Word><Word>float</Word>
      <Word>function</Word><Word>status</Word><Word>class</Word><Word>buffer</Word>
    </Keywords>
    <Rule color="Pointer">\(:|:\)|\(\[|\]\)|\(\{|\}\)</Rule>
    <Rule color="Number">\b0[xX][0-9a-fA-F]+|\b\d+(\.\d+)?</Rule>
  </RuleSet>
</SyntaxDefinition>
""";
        using var r = XmlReader.Create(new StringReader(xshd));
        return HighlightingLoader.Load(r, HighlightingManager.Instance);
    });
}
