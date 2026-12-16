using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AetherMUDStudio.Core;

namespace AetherMUDStudio.Desktop;

/// <summary>studioxp-20261209: read-only browser of the game library (Files tab) or of doc/help (Help tab).
/// Every listing and file comes from the server (staff.sh browse) after a Studio staff login; the server refuses
/// /secure, /log, save data and links. Nothing is written, run or updated. Text is shown, never executed.</summary>
public sealed class FilesView : UserControl
{
    readonly MainWindow _owner;
    readonly string _root;
    public string CurrentPath { get; private set; }
    public readonly TextBlock PathLine = new() { FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    public readonly TextBox PathBox = new() { Watermark = "path, e.g. std/room.c", MinWidth = 260 };
    public readonly Button GoButton = new() { Content = "Open" };
    public readonly Button UpButton = new() { Content = "Up" };
    public readonly Button RefreshButton = new() { Content = "Refresh" };
    public readonly TextBox Filter = new() { Watermark = "filter this folder", Width = 200 };
    public readonly ListBox Entries = new();
    public readonly TextBox Viewer = new()
    {
        IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap,
        FontFamily = new FontFamily("Cascadia Mono, Consolas, DejaVu Sans Mono, Menlo, monospace"), FontSize = 13,
    };
    public readonly TextBlock Status = new() { FontSize = 12, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap };
    readonly Border _loginNote;
    readonly Grid _body;
    List<(string Name, bool Dir, long Size)> _all = new();

    public const string LoginText = "Log in on the Staff tab first. The game decides your rank; Studio only reads.";

    public FilesView(MainWindow owner, string root, string intro)
    {
        _owner = owner; _root = root; CurrentPath = root;
        _loginNote = new Border { Padding = new Thickness(16), Child = new TextBlock { Text = LoginText, TextWrapping = TextWrapping.Wrap, FontSize = 14 } };
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(8, 6) };
        bar.Children.Add(UpButton); bar.Children.Add(RefreshButton); bar.Children.Add(PathBox); bar.Children.Add(GoButton); bar.Children.Add(Filter);
        var left = new DockPanel { Margin = new Thickness(8, 0, 4, 8) };
        DockPanel.SetDock(PathLine, Dock.Top); left.Children.Add(PathLine); left.Children.Add(Entries);
        _body = new Grid { ColumnDefinitions = new ColumnDefinitions("320,4,*") };
        Grid.SetColumn(left, 0); _body.Children.Add(left);
        var split = new GridSplitter { Background = Palette.Muted, ResizeDirection = GridResizeDirection.Columns };
        Grid.SetColumn(split, 1); _body.Children.Add(split);
        var right = new DockPanel { Margin = new Thickness(4, 0, 8, 8) };
        DockPanel.SetDock(Status, Dock.Bottom); right.Children.Add(Status); right.Children.Add(Viewer);
        Grid.SetColumn(right, 2); _body.Children.Add(right);
        var root2 = new DockPanel();
        var introBlock = new TextBlock { Text = intro, Margin = new Thickness(10, 6, 10, 0), FontSize = 12, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap };
        DockPanel.SetDock(introBlock, Dock.Top); root2.Children.Add(introBlock);
        DockPanel.SetDock(bar, Dock.Top); root2.Children.Add(bar);
        DockPanel.SetDock(_loginNote, Dock.Top); root2.Children.Add(_loginNote);
        root2.Children.Add(_body);
        Content = root2;

        UpButton.Click += async (_, _) => await Open(BrowseRules.Up(CurrentPath, _root));
        RefreshButton.Click += async (_, _) => await Open(CurrentPath);
        GoButton.Click += async (_, _) => await Open(PathBox.Text ?? "");
        PathBox.KeyDown += async (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) await Open(PathBox.Text ?? ""); };
        Filter.TextChanged += (_, _) => Fill();
        Entries.DoubleTapped += async (_, _) => await OpenSelected();
        Entries.KeyDown += async (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) await OpenSelected(); };
        Refresh();
    }

    /// <summary>Called when the staff session changes or the tab is shown.</summary>
    public void Refresh()
    {
        var on = _owner.Staff != null;
        _loginNote.IsVisible = !on; _body.IsEnabled = on;
        if (!on) { Entries.ItemsSource = null; Viewer.Text = ""; _all.Clear(); Status.Text = ""; PathLine.Text = ""; }
    }

    public async Task OnShown() { Refresh(); if (_owner.Staff != null && _all.Count == 0 && string.IsNullOrEmpty(Viewer.Text)) await Open(CurrentPath); }

    async Task OpenSelected()
    {
        if (Entries.SelectedItem is not string label) return;
        var e = _all.FirstOrDefault(x => Label(x) == label);
        if (e.Name == null) return;
        await Open(BrowseRules.Child(CurrentPath, e.Name));
    }

    static string Label((string Name, bool Dir, long Size) e) => e.Dir ? e.Name + "/" : $"{e.Name}   ({BrowseRules.Size(e.Size)})";

    void Fill()
    {
        var f = (Filter.Text ?? "").Trim();
        Entries.ItemsSource = _all.Where(e => f.Length == 0 || e.Name.Contains(f, StringComparison.OrdinalIgnoreCase)).Select(Label).ToList();
    }

    /// <summary>Lists a folder or shows a file. A path outside the tab's root (Help: doc/help) is refused here.</summary>
    public async Task<bool> Open(string path)
    {
        var s = _owner.Staff;
        if (s == null) { Refresh(); return false; }
        var parts = BrowseRules.Parts(path, out var why);
        if (parts == null) { Status.Text = "Refused: " + why + "."; return false; }
        var rel = BrowseRules.Join(parts);
        var root = _root.Trim('/');
        if (root.Length > 0 && rel != root && !rel.StartsWith(root + "/", StringComparison.Ordinal)) { Status.Text = $"Refused: this tab shows only /{root}."; return false; }
        Status.Text = "Reading /" + rel + " ...";
        var r = await _owner.CallStaff("browse", JsonSerializer.Serialize(new { token = s.Token, path = rel }));
        var j = r.Json();
        if (j == null || j["ok"]?.GetValue<bool>() != true)
        {
            var err = j?["error"]?.GetValue<string>() ?? (r.Message.Length > 0 ? r.Message : "no answer from Fedora");
            Status.Text = "Not shown: " + err + ".";
            if (err == "no session") { _owner.Staff = null; _owner.NoteStaff(); }
            return false;
        }
        if (j["dir"]?.GetValue<bool>() == true)
        {
            CurrentPath = rel;
            _all = (j["entries"] as JsonArray ?? new JsonArray()).Select(e => (
                e?["name"]?.GetValue<string>() ?? "", e?["dir"]?.GetValue<bool>() == true, e?["size"]?.GetValue<long>() ?? 0L)).Where(e => e.Item1.Length > 0).ToList();
            Filter.Text = "";
            Fill();
            PathLine.Text = "/" + rel;
            Status.Text = $"{_all.Count} entries in /{rel}. Read only.";
        }
        else
        {
            Viewer.Text = j["text"]?.GetValue<string>() ?? "";
            Status.Text = $"/{rel}, {BrowseRules.Size(j["size"]?.GetValue<long>() ?? 0)}. Read only: edits are not possible here.";
        }
        PathBox.Text = "/" + rel;
        return true;
    }
}
