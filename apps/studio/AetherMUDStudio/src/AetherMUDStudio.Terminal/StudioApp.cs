using System.Collections.ObjectModel;
using AetherMUDStudio.Core;
using Terminal.Gui;

namespace AetherMUDStudio.Terminal;

public sealed class StudioApp(StudioWorkspace workspace)
{
    readonly ObservableCollection<string> _roomRows = [];
    readonly ListView _roomList = new() { Width = Dim.Fill(), Height = Dim.Percent(58) };
    readonly TextView _map = new() { Width = Dim.Fill(), Height = Dim.Fill(), ReadOnly = true };
    readonly TextField _short = new() { Width = Dim.Fill() };
    readonly TextView _long = new() { Width = Dim.Fill(), Height = Dim.Percent(45) };
    readonly TextView _exits = new() { Width = Dim.Fill(), Height = Dim.Percent(35) };
    readonly TextView _details = new() { Width = Dim.Fill(), Height = Dim.Fill(), ReadOnly = true };
    readonly TextView _preview = new() { Width = Dim.Fill(), Height = Dim.Fill(), ReadOnly = true };
    readonly Label _status = new() { X = 0, Y = Pos.AnchorEnd(1), Width = Dim.Fill() };
    AreaGraph? _area;
    RoomEntry? _room;

    public void Run()
    {
        Application.Init();
        var window = BuildWindow();
        Application.Run(window);
        window.Dispose();
        Application.Shutdown();
    }

    Window BuildWindow()
    {
        var window = new Window
        {
            Title = $"AetherMUD Studio - {workspace.LibRoot} (read-only source)",
        };
        var menu = new MenuBar(
        [
            new MenuBarItem("_File",
            [
                new MenuItem("_Reload area", "", LoadArea),
                new MenuItem("_Stage changed rooms", "", StageChanged),
                new MenuItem("_Quit", "", () => Application.RequestStop()),
            ]),
            new MenuBarItem("_Validate",
            [
                new MenuItem("_Area validation", "", ValidateArea),
                new MenuItem("_Batch isolated driver load", "Preloads only changed staged rooms in one disposable sandbox.", ValidateStagedSet),
            ]),
            new MenuBarItem("_View",
            [
                new MenuItem("_Refresh graph", "", RefreshArea),
            ]),
        ]);

        var browser = new FrameView { Title = "Splynn room index", X = 0, Y = 1, Width = Dim.Percent(29), Height = Dim.Fill(2) };
        _roomList.SetSource(_roomRows);
        _roomList.SelectedItemChanged += _ => SelectRoom();
        var mapLabel = new Label { X = 0, Y = Pos.Bottom(_roomList), Text = "ASCII room graph: * selected, [P] parsed, [~] partial, [U] unsupported" };
        _map.X = 0;
        _map.Y = Pos.Bottom(mapLabel);
        browser.Add(_roomList, mapLabel, _map);

        var editor = new FrameView { Title = "Structured room draft", X = Pos.Right(browser), Y = 1, Width = Dim.Percent(36), Height = Dim.Fill(2) };
        var shortLabel = new Label { X = 0, Y = 0, Text = "Short" };
        _short.X = 0;
        _short.Y = 1;
        var longLabel = new Label { X = 0, Y = 3, Text = "Long" };
        _long.X = 0;
        _long.Y = 4;
        var exitLabel = new Label { X = 0, Y = Pos.Bottom(_long) + 1, Text = "Literal exits: direction = /absolute/lpc/path" };
        _exits.X = 0;
        _exits.Y = Pos.Bottom(exitLabel) + 1;
        editor.Add(shortLabel, _short, longLabel, _long, exitLabel, _exits);

        var right = new FrameView { Title = "Generated LPC / validation", X = Pos.Right(editor), Y = 1, Width = Dim.Fill(), Height = Dim.Fill(2) };
        _preview.X = 0;
        _preview.Y = 0;
        _preview.Height = Dim.Percent(62);
        var detailsLabel = new Label { X = 0, Y = Pos.Bottom(_preview), Text = "Parse, graph, and validation details" };
        _details.X = 0;
        _details.Y = Pos.Bottom(detailsLabel);
        _details.Height = Dim.Fill();
        right.Add(_preview, detailsLabel, _details);

        var status = new StatusBar(new[]
        {
            new StatusItem(Key.CtrlMask | Key.R, "~^R~ Reload area", LoadArea),
            new StatusItem(Key.CtrlMask | Key.G, "~^G~ Generate / diff", Generate),
            new StatusItem(Key.CtrlMask | Key.S, "~^S~ Stage changed", StageChanged),
            new StatusItem(Key.CtrlMask | Key.V, "~^V~ Validate area", ValidateArea),
            new StatusItem(Key.CtrlMask | Key.Q, "~^Q~ Quit", () => Application.RequestStop()),
        });

        window.Add(menu, browser, editor, right, _status, status);
        LoadArea();
        return window;
    }

    void LoadArea()
    {
        var root = Path.Combine(workspace.LibRoot, "domains", "Praxis", "areas", "splynn");
        _area = new AreaLoader(workspace).Load(root);
        RebuildRows();
        if (_area.Rooms.Count > 0)
        {
            _roomList.SelectedItem = 0;
            SelectRoom();
        }
        SetStatus(Summary(_area) + ". Source lib remains read-only.");
    }

    void RefreshArea()
    {
        if (_area is null) return;
        var selected = _room?.ObjectPath;
        _area = new AreaLoader(workspace).Rebuild(_area);
        RebuildRows();
        var index = selected is null ? 0 : _area.Rooms.ToList().FindIndex(room => room.ObjectPath == selected);
        _room = _area.Rooms.ElementAtOrDefault(Math.Max(index, 0));
        _map.Text = RenderGraph(_area);
    }

    void RebuildRows()
    {
        if (_area is null) return;
        _roomRows.Clear();
        foreach (var room in _area.Rooms)
        {
            var diagnostics = _area.Diagnostics[room.ObjectPath];
            var errors = diagnostics.Count(message => message.IsError);
            var relative = Path.GetRelativePath(_area.AreaRoot, room.Document.SourcePath).Replace(Path.DirectorySeparatorChar, '/');
            _roomRows.Add($"{StateMark(room.Document.State)} {(room.Document.HasStructuredChanges ? "*" : " ")} {relative,-33} exits {room.Document.Exits.Count,2} npcs {room.Document.Spawns.Count,2} items {room.Document.Items.Count,2} err {errors}");
        }
        _map.Text = RenderGraph(_area);
    }

    void SelectRoom()
    {
        if (_area is null) return;
        var index = _roomList.SelectedItem;
        if (index < 0 || index >= _area.Rooms.Count) return;
        _room = _area.Rooms[index];
        var document = _room.Document;
        _short.Text = document.ShortDescription;
        _long.Text = document.LongDescription;
        _exits.Text = string.Join('\n', document.Exits.Select(exit => $"{exit.Direction} = {exit.Destination}"));
        _details.Text = Describe(_room);
        Generate();
        _map.Text = RenderGraph(_area);
    }

    void Generate()
    {
        if (!ApplyDraft()) return;
        try
        {
            var generated = LpcRoomGenerator.Generate(_room!.Document);
            _preview.Text = UnifiedDiff.Create(_room.Document.Source, generated, "source", "generated") + "\n--- GENERATED LPC ---\n" + generated;
            RefreshArea();
            SetStatus("Generated LPC and diff. Source has not been written.");
        }
        catch (Exception exception)
        {
            SetStatus("Generation failed: " + exception.Message);
        }
    }

    void ValidateArea()
    {
        if (!ApplyDraft()) return;
        RefreshArea();
        if (_area is null || _room is null) return;
        _details.Text = Describe(_room) + "\n\nArea validation summary\n" + Summary(_area) + "\n\n" +
            string.Join('\n', _area.Diagnostics[_room.ObjectPath].Select(message =>
                $"{(message.IsError ? "ERROR" : "WARN")} {message.Code}: {message.Text}"));
        SetStatus(_area.Errors == 0 ? "Area validation PASSED." : $"Area validation found {_area.Errors} error(s).");
    }

    void StageChanged()
    {
        if (!ApplyDraft()) return;
        RefreshArea();
        var staged = TryStageChanged();
        if (staged is not null)
            SetStatus(staged.Count == 0 ? "No changed rooms to stage." : $"Staged {staged.Count} changed room(s) under {workspace.StagingRoot}.");
    }

    async void ValidateStagedSet()
    {
        if (!ApplyDraft()) return;
        RefreshArea();
        var staged = TryStageChanged();
        if (staged is null) return;
        if (_area is null) return;
        var stagedSet = new StageStore(workspace).ListStagedRooms(_area.Rooms.Select(room => room.Document));
        if (stagedSet.Count == 0)
        {
            SetStatus("No staged rooms to validate. Edit and stage a supported room first.");
            return;
        }
        try
        {
            SetStatus($"Copying the source lib into a disposable sandbox for {stagedSet.Count} staged room(s)...");
            var result = await new DriverValidator(workspace).ValidateAsync(
                stagedSet.Select(room => new DriverValidationTarget(room.Room, room.Stage.Path)).ToList(),
                TimeSpan.FromSeconds(60), CancellationToken.None);
            _details.Text = "Batch isolated driver validation\n" + result.Summary + "\n" +
                string.Join('\n', result.Rooms.Select((room, index) => $"{(room.Passed ? "PASS" : "FAIL")} {stagedSet[index].Room.SourcePath}: {room.Summary}"));
            SetStatus(result.Passed ? "Batch isolated driver validation PASSED." : "Batch isolated driver validation FAILED. See details.");
        }
        catch (Exception exception)
        {
            SetStatus("Batch driver validation failed: " + exception.Message);
        }
    }

    IReadOnlyList<StagedRoom>? TryStageChanged()
    {
        if (_area is null) return [];
        var changed = _area.Rooms.Where(room => room.Document.HasStructuredChanges).ToList();
        var problems = new List<string>();
        foreach (var room in changed)
        {
            var generated = LpcRoomGenerator.Generate(room.Document);
            problems.AddRange(new RoomValidator(workspace).Validate(room.Document, generated).Messages
                .Where(message => message.IsError)
                .Select(message => $"{room.ObjectPath}: {message.Text}"));
            problems.AddRange(_area.Diagnostics[room.ObjectPath].Where(message => message.IsError)
                .Select(message => $"{room.ObjectPath}: {message.Text}"));
        }
        if (problems.Count > 0)
        {
            _details.Text = "Staging refused\n" + string.Join('\n', problems.Distinct(StringComparer.Ordinal));
            SetStatus("Staging refused: changed rooms have validation errors.");
            return null;
        }
        return new StageStore(workspace).SaveChanged(changed.Select(room => room.Document));
    }

    bool ApplyDraft()
    {
        if (_room is null) { SetStatus("Select a room first."); return false; }
        var document = _room.Document;
        document.ShortDescription = _short.Text?.ToString() ?? "";
        document.LongDescription = _long.Text?.ToString() ?? "";
        document.Exits.Clear();
        foreach (var line in (_exits.Text?.ToString() ?? "").Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = line.IndexOf('=');
            if (separator <= 0 || separator == line.Length - 1)
            {
                SetStatus($"Invalid exit row '{line}'. Use direction = /absolute/lpc/path.");
                return false;
            }
            document.Exits.Add(new Exit(line[..separator].Trim(), line[(separator + 1)..].Trim()));
        }
        return true;
    }

    static string Describe(RoomEntry room)
    {
        var document = room.Document;
        var properties = string.Join(", ", document.Properties.Select(pair => pair.Key + "=" + pair.Value));
        var transitions = document.ExitTransitions.Count == 0 ? "none" : string.Join(", ",
            document.ExitTransitions.Select(transition => transition.Kind + " " + (transition.Direction ?? "?") +
                (transition.Destination is null ? "" : " -> " + transition.Destination)));
        var actions = document.InitActions.Count == 0 ? "none" : string.Join(", ",
            document.InitActions.Select(action => action.Verb + " -> " + action.Handler));
        var preserved = document.SourcePreserved.Count == 0 ? "none" : string.Join(" | ", document.SourcePreserved);
        var notes = document.Notes.Count == 0 ? "none" : string.Join(" ", document.Notes);
        return
            $"Parse: {Label(document.State)}\n" +
            $"Source: {document.SourcePath}\n" +
            $"Object: {room.ObjectPath}\n" +
            $"Inheritance: {document.Inherit}\n" +
            $"Properties: {properties}\n" +
            $"NPCs/items: {document.Spawns.Count}/{document.Items.Count}\n" +
            $"Exit transitions: {transitions}\n" +
            $"Init actions: {actions}\n" +
            $"Stage safely: {(document.CanGenerate ? "yes, when changed and validation passes" : "no")}\n" +
            $"Structured: literal exits {document.Exits.Count}, callback exits {document.Exits.Count(exit => exit.Kind == ExitKind.CallbackBearing)}, spawns {document.Spawns.Count}.\n" +
            $"Source-preserved: {preserved}\n" +
            $"Notes: {notes}";
    }

    string RenderGraph(AreaGraph area)
    {
        var selected = _room?.ObjectPath ?? "";
        var lines = new List<string>();
        foreach (var room in area.Rooms)
        {
            var name = Path.GetFileNameWithoutExtension(room.Document.SourcePath);
            var marker = room.ObjectPath == selected ? "*" : " ";
            lines.Add($"{marker}[{StateMark(room.Document.State)}] {name}");
            foreach (var edge in area.Edges.Where(edge => edge.Source == room))
                lines.Add($"  {edge.Direction,-10} -> {Path.GetFileName(edge.Destination)} {EdgeMark(edge)}");
        }
        return string.Join('\n', lines);
    }

    static string EdgeMark(GraphEdge edge) => edge.Resolution switch
    {
        ExitResolution.InArea => "[area]",
        ExitResolution.OutsideAreaValid => "[outside]",
        ExitResolution.Dynamic => "[dynamic]",
        _ => "[missing]",
    };

    static string Summary(AreaGraph area) =>
        $"Rooms {area.Rooms.Count}; parsed {area.Parsed}; partial {area.Partial}; unsupported {area.Unsupported}; failed {area.Failed}; errors {area.Errors}; staged {area.Staged}";

    static char StateMark(ParseState state) => state switch
    {
        ParseState.ParsedSuccessfully => 'P',
        ParseState.ParsedPartially => '~',
        ParseState.NotSupportedYet => 'U',
        _ => 'E',
    };

    static string Label(ParseState state) => state switch
    {
        ParseState.ParsedSuccessfully => "PARSED SUCCESSFULLY",
        ParseState.ParsedPartially => "PARSED PARTIALLY",
        ParseState.NotSupportedYet => "NOT SUPPORTED YET",
        _ => "FAILED VALIDATION",
    };

    void SetStatus(string text) => _status.Text = text.ReplaceLineEndings(" ");
}
