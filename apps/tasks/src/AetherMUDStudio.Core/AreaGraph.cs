namespace AetherMUDStudio.Core;

public enum ExitResolution
{
    InArea,
    OutsideAreaValid,
    Missing,
    Dynamic,
}

public sealed record RoomEntry(string ObjectPath, RoomDocument Document);

public sealed record GraphEdge(RoomEntry Source, string Direction, string Destination, ExitResolution Resolution, bool IsDynamic);

public sealed class AreaGraph
{
    public required string AreaRoot { get; init; }
    public required IReadOnlyList<RoomEntry> Rooms { get; init; }
    public required IReadOnlyList<GraphEdge> Edges { get; init; }
    public required IReadOnlyDictionary<string, IReadOnlyList<ValidationMessage>> Diagnostics { get; init; }

    public int Parsed => Rooms.Count(room => room.Document.State == ParseState.ParsedSuccessfully);
    public int Partial => Rooms.Count(room => room.Document.State == ParseState.ParsedPartially);
    public int Unsupported => Rooms.Count(room => room.Document.State == ParseState.NotSupportedYet);
    public int Failed => Rooms.Count(room => room.Document.State == ParseState.FailedValidation);
    public int Errors => Diagnostics.Values.SelectMany(messages => messages).Count(message => message.IsError);
    public int Staged => Rooms.Count(room => room.Document.HasStructuredChanges);
}

public sealed class AreaLoader(StudioWorkspace workspace)
{
    public AreaGraph Load(string areaRoot)
    {
        var root = Path.GetFullPath(areaRoot);
        if (!StudioWorkspace.IsUnder(root, workspace.LibRoot))
            throw new InvalidOperationException($"Refused: area root must be inside the read-only mudlib: {root}");
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);

        var rooms = new List<RoomEntry>();
        var enumeration = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
        };
        foreach (var file in Directory.EnumerateFiles(root, "*.c", enumeration).OrderBy(path => path, StringComparer.Ordinal))
        {
            RoomDocument document;
            try
            {
                // Same read boundary as --room: refuse symlink escapes before opening contents.
                _ = workspace.RelativeToLib(file);
                document = LpcRoomParser.Parse(file);
            }
            catch (InvalidOperationException exception)
            {
                document = Unreadable(file, exception.Message);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
                document = Unreadable(file, "Could not parse source: " + exception.Message);
            }
            rooms.Add(new RoomEntry(ObjectPath(file), document));
        }

        return Build(root, rooms);
    }

    public AreaGraph Rebuild(AreaGraph area) => Build(area.AreaRoot, area.Rooms);

    AreaGraph Build(string root, IReadOnlyList<RoomEntry> rooms)
    {
        var lookup = rooms.ToDictionary(room => room.ObjectPath, StringComparer.Ordinal);
        var edges = new List<GraphEdge>();
        foreach (var room in rooms)
        {
            foreach (var exit in room.Document.Exits)
                edges.Add(new GraphEdge(room, exit.Direction, exit.Destination, Resolve(exit.Destination, lookup), false));
            foreach (var transition in room.Document.ExitTransitions.Where(transition => transition.Kind == ExitTransitionKind.Add && transition.IsLiteral))
                edges.Add(new GraphEdge(room, transition.Direction!, transition.Destination!, ExitResolution.Dynamic, true));
        }

        var diagnostics = rooms.ToDictionary(room => room.ObjectPath,
            room => room.Document.State == ParseState.NotSupportedYet
                ? new List<ValidationMessage> { Warning("PARSE_UNSUPPORTED", "Non-room LPC object is indexed but excluded from room graph validation.") }
                : new List<ValidationMessage>(new RoomValidator(workspace).Validate(room.Document).Messages),
            StringComparer.Ordinal);
        AddGraphDiagnostics(rooms, edges, lookup, diagnostics);
        return new AreaGraph
        {
            AreaRoot = root,
            Rooms = rooms,
            Edges = edges,
            Diagnostics = diagnostics.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<ValidationMessage>)pair.Value, StringComparer.Ordinal),
        };
    }

    static RoomDocument Unreadable(string file, string note)
    {
        var document = new RoomDocument
        {
            SourcePath = file,
            Source = "",
            Inherit = "",
            State = ParseState.FailedValidation,
        };
        document.Notes.Add(note);
        document.CaptureStructuredBaseline();
        return document;
    }

    string ObjectPath(string file) =>
        "/" + Path.ChangeExtension(Path.GetRelativePath(workspace.LibRoot, file), null)!.Replace(Path.DirectorySeparatorChar, '/');

    ExitResolution Resolve(string destination, IReadOnlyDictionary<string, RoomEntry> rooms)
    {
        var path = Normalize(destination);
        if (rooms.ContainsKey(path)) return ExitResolution.InArea;
        var file = Path.Combine(workspace.LibRoot, path.TrimStart('/'));
        if (!StudioWorkspace.IsUnder(file, workspace.LibRoot))
            return ExitResolution.Missing;
        return File.Exists(file) || File.Exists(file + ".c") ? ExitResolution.OutsideAreaValid : ExitResolution.Missing;
    }

    static string Normalize(string path) => "/" + Path.ChangeExtension(path.TrimStart('/'), null)!.Replace('\\', '/');

    static void AddGraphDiagnostics(
        IReadOnlyList<RoomEntry> rooms,
        IReadOnlyList<GraphEdge> edges,
        IReadOnlyDictionary<string, RoomEntry> lookup,
        IDictionary<string, List<ValidationMessage>> diagnostics)
    {
        foreach (var room in rooms)
        {
            if (room.Document.State == ParseState.NotSupportedYet) continue;
            var literal = edges.Where(edge => edge.Source == room && !edge.IsDynamic).ToList();
            if (literal.Count == 0)
                diagnostics[room.ObjectPath].Add(Error("ROOM_NO_EXITS", "Room has no literal exits."));
            if (string.IsNullOrWhiteSpace(room.Document.LongDescription))
                diagnostics[room.ObjectPath].Add(Error("ROOM_NO_DESCRIPTION", "Room has no parsed long description."));
        }

        foreach (var edge in edges.Where(edge => !edge.IsDynamic))
        {
            if (edge.Resolution == ExitResolution.Missing)
            {
                diagnostics[edge.Source.ObjectPath].Add(Error("EXIT_MISSING", $"{edge.Direction} points to a missing object: {edge.Destination}."));
                continue;
            }
            if (edge.Resolution != ExitResolution.InArea || !lookup.TryGetValue(Normalize(edge.Destination), out var destination))
                continue;
            var reciprocal = edges.Any(candidate => !candidate.IsDynamic
                && candidate.Source == destination
                && Normalize(candidate.Destination) == edge.Source.ObjectPath);
            if (!reciprocal)
                diagnostics[edge.Source.ObjectPath].Add(Warning("EXIT_ONE_WAY",
                    $"{edge.Direction} reaches {destination.ObjectPath}, which has no literal reciprocal exit."));
        }
    }

    static ValidationMessage Error(string code, string text) => new(true, code, text);
    static ValidationMessage Warning(string code, string text) => new(false, code, text);
}
