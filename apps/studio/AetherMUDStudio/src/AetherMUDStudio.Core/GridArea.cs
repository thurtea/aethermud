using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace AetherMUDStudio.Core;

/// <summary>One exit as the grid editor sees it. Grid exits connect adjacent cells; any other
/// exit (up, down, out, named, or to a room outside the area) is carried through unchanged.</summary>
public sealed record GridExit(string Direction, string Destination);

public sealed class GridRoom
{
    public string ObjectPath { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
    public string Short { get; set; } = "";
    public string Long { get; set; } = "";
    public List<GridExit> Exits { get; set; } = [];
    /// <summary>No file in the lib yet (created in the editor, possibly staged already).</summary>
    public bool IsNew { get; set; }
    /// <summary>The loaded text comes from the staging copy, not the lib.</summary>
    public bool Staged { get; set; }
    public bool NameEditable { get; set; } = true;
    public bool DescriptionEditable { get; set; } = true;
    public bool ExitsEditable { get; set; } = true;
    public string State { get; set; } = "";
    public List<string> Notes { get; set; } = [];
}

public sealed class GridArea
{
    public string Area { get; set; } = "";
    public List<GridRoom> Rooms { get; set; } = [];
    public List<string> Messages { get; set; } = [];
}

public sealed record GridOutcome(string ObjectPath, string Outcome, string Detail, string? StagedPath);

public sealed class GridSaveReport
{
    public string Area { get; set; } = "";
    public bool Passed { get; set; }
    public int Staged { get; set; }
    public int Unchanged { get; set; }
    public int Refused { get; set; }
    public List<GridOutcome> Rooms { get; set; } = [];
    public List<string> Messages { get; set; } = [];
}

/// <summary>Grid-map area editing on top of the existing parser, generator and stage store.
/// Reads only from the lib and the staging tree; writes only below the staging root.</summary>
public sealed partial class GridAreaService(StudioWorkspace workspace)
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static readonly IReadOnlyDictionary<string, (int Dx, int Dy)> Offsets = new Dictionary<string, (int, int)>(StringComparer.Ordinal)
    {
        ["north"] = (0, -1), ["south"] = (0, 1), ["east"] = (1, 0), ["west"] = (-1, 0),
        ["northeast"] = (1, -1), ["northwest"] = (-1, -1), ["southeast"] = (1, 1), ["southwest"] = (-1, 1),
    };

    [GeneratedRegex(@"^[A-Za-z0-9_]+(/[A-Za-z0-9_]+)*$")]
    private static partial Regex AreaRx();

    [GeneratedRegex(@"^[a-z][a-z0-9_]{0,40}$")]
    private static partial Regex FileRx();

    /// <summary>Area = a lib-relative directory such as "realms/thurtea/grid". Strict characters only.</summary>
    public string AreaRoot(string area)
    {
        if (!AreaRx().IsMatch(area ?? ""))
            throw new InvalidOperationException("Area must be a lib-relative directory of letters, digits, _ and / (for example realms/thurtea/grid).");
        var root = Path.Combine(workspace.LibRoot, area);
        if (!StudioWorkspace.IsUnder(root, workspace.LibRoot))
            throw new InvalidOperationException($"Refused: {area} is outside the mudlib.");
        return root;
    }

    string StagedAreaRoot(string area) => Path.Combine(workspace.StagingRoot, "lib", area);
    string GridDir => Path.Combine(workspace.StagingRoot, "grid");
    string LayoutPath(string area) => Path.Combine(GridDir, area.Replace('/', '_') + ".layout.json");
    public string CurrentAreaFile => Path.Combine(GridDir, "current-area.txt");

    public GridArea Load(string area)
    {
        var root = AreaRoot(area);
        var result = new GridArea { Area = area };
        var files = new SortedSet<string>(StringComparer.Ordinal);
        if (Directory.Exists(root))
            foreach (var f in Directory.EnumerateFiles(root, "*.c", SearchOption.TopDirectoryOnly)) files.Add(Path.GetFileName(f));
        else
            result.Messages.Add($"/{area} does not exist in the lib yet: every room here will be new.");
        var stagedRoot = StagedAreaRoot(area);
        if (Directory.Exists(stagedRoot))
            foreach (var f in Directory.EnumerateFiles(stagedRoot, "*.c", SearchOption.TopDirectoryOnly)) files.Add(Path.GetFileName(f));

        foreach (var name in files)
        {
            var (doc, staged, isNew) = Open(Path.Combine(root, name));
            result.Rooms.Add(ToGrid(doc, ObjectPath(doc.SourcePath), staged, isNew));
        }
        Layout(area, result.Rooms);
        return result;
    }

    (RoomDocument Doc, bool Staged, bool IsNew) Open(string libFile)
    {
        _ = workspace.RelativeToLib(libFile);
        var stagedFile = workspace.StagePathFor(libFile);
        var isNew = !File.Exists(libFile);
        if (File.Exists(stagedFile)) return (LpcRoomParser.Parse(stagedFile, libFile), true, isNew);
        return (LpcRoomParser.Parse(libFile), false, isNew);
    }

    static GridRoom ToGrid(RoomDocument doc, string objectPath, bool staged, bool isNew)
    {
        var generatable = doc.CanGenerate && SingleCalls(doc.Source);
        var exitsOk = generatable && doc.State == ParseState.ParsedSuccessfully
            && doc.Exits.All(e => e.Kind == ExitKind.Literal) && doc.ExitTransitions.Count == 0;
        var room = new GridRoom
        {
            ObjectPath = objectPath,
            Short = doc.ShortDescription,
            Long = doc.LongDescription,
            Exits = doc.Exits.Select(e => new GridExit(e.Direction, e.Destination)).ToList(),
            IsNew = isNew,
            Staged = staged,
            NameEditable = generatable && doc.ShortDescription.Length > 0,
            DescriptionEditable = generatable && doc.LongDescription.Length > 0,
            ExitsEditable = exitsOk,
            State = doc.State.ToString(),
            Notes = doc.Notes.Concat(doc.SourcePreserved).ToList(),
        };
        if (!generatable)
            room.Notes.Add("Read-only in the grid editor: this file is not a plain room with exactly one set_short, set_long and set_exits in create().");
        else if (!exitsOk)
            room.Notes.Add("Exits are read-only here: the file has macro, callback or dynamic exits that the editor will not rewrite. Name and description can still be edited.");
        return room;
    }

    static bool SingleCalls(string source) =>
        new[] { "set_short", "set_long", "set_exits" }.All(n => LpcRoomParser.Calls(source, n).Count == 1);

    string ObjectPath(string file) =>
        "/" + Path.ChangeExtension(workspace.RelativeToLib(file), null)!.Replace(Path.DirectorySeparatorChar, '/');

    /// <summary>Saved coordinates first; the rest are placed by walking compass exits from placed rooms.</summary>
    void Layout(string area, List<GridRoom> rooms)
    {
        var saved = ReadLayout(area);
        var taken = new HashSet<(int, int)>();
        var placed = new Dictionary<string, GridRoom>(StringComparer.Ordinal);
        foreach (var r in rooms)
            if (saved.TryGetValue(r.ObjectPath, out var xy) && taken.Add((xy[0], xy[1])))
            { r.X = xy[0]; r.Y = xy[1]; placed[r.ObjectPath] = r; }

        var byPath = rooms.ToDictionary(r => r.ObjectPath, StringComparer.Ordinal);
        var queue = new Queue<GridRoom>(placed.Values);
        while (placed.Count < rooms.Count)
        {
            if (queue.Count == 0)
            {
                var seed = rooms.First(r => !placed.ContainsKey(r.ObjectPath));
                (seed.X, seed.Y) = Free(taken, 0, placed.Count == 0 ? 0 : taken.Max(t => t.Item2) + 2);
                taken.Add((seed.X, seed.Y)); placed[seed.ObjectPath] = seed; queue.Enqueue(seed);
            }
            var cur = queue.Dequeue();
            foreach (var e in cur.Exits)
            {
                if (!Offsets.TryGetValue(e.Direction, out var d)) continue;
                if (!byPath.TryGetValue(Normalize(e.Destination), out var next) || placed.ContainsKey(next.ObjectPath)) continue;
                (next.X, next.Y) = taken.Contains((cur.X + d.Dx, cur.Y + d.Dy)) ? Free(taken, cur.X + d.Dx, cur.Y + d.Dy) : (cur.X + d.Dx, cur.Y + d.Dy);
                taken.Add((next.X, next.Y)); placed[next.ObjectPath] = next; queue.Enqueue(next);
            }
        }
        // Shift so the top-left room is at 0,0 (keeps the canvas compact).
        if (rooms.Count > 0)
        {
            var minX = rooms.Min(r => r.X); var minY = rooms.Min(r => r.Y);
            foreach (var r in rooms) { r.X -= minX; r.Y -= minY; }
        }
    }

    static (int, int) Free(HashSet<(int, int)> taken, int x, int y)
    {
        for (var ring = 0; ring < 100; ring++)
            for (var dx = -ring; dx <= ring; dx++)
                for (var dy = -ring; dy <= ring; dy++)
                    if (!taken.Contains((x + dx, y + dy))) return (x + dx, y + dy);
        return (x, y + 101);
    }

    Dictionary<string, int[]> ReadLayout(string area)
    {
        try
        {
            var p = LayoutPath(area);
            return File.Exists(p)
                ? JsonSerializer.Deserialize<Dictionary<string, int[]>>(File.ReadAllText(p)) ?? new()
                : new();
        }
        catch (JsonException) { return new(); }
    }

    static string Normalize(string path)
    {
        var p = "/" + path.Trim().TrimStart('/').Replace('\\', '/');
        return p.EndsWith(".c", StringComparison.Ordinal) ? p[..^2] : p;
    }

    public const string NewRoomTemplate = """
        /* {0}.c
           Created with the AetherMUD Studio grid editor. */

        #include <std.h>

        inherit ROOM;

        void create() {{
            ::create();
            set_property("light", 2);
            set_property("indoors", 0);
            set_short("");
            set_long("");
            set_exits( ([]) );
        }}

        """;

    /// <summary>Stages every new or changed room of the request. Never writes into the lib.
    /// Unsupported existing LPC is reported and left alone, never overwritten.</summary>
    public GridSaveReport Save(GridArea request)
    {
        var root = AreaRoot(request.Area);
        var prefix = "/" + request.Area + "/";
        var report = new GridSaveReport { Area = request.Area };
        var paths = request.Rooms.Select(r => Normalize(r.ObjectPath)).ToList();
        var dup = paths.GroupBy(p => p, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
        if (dup is not null) { report.Messages.Add($"Refused: {dup.Key} appears twice."); return report; }
        var cells = request.Rooms.GroupBy(r => (r.X, r.Y)).FirstOrDefault(g => g.Count() > 1);
        if (cells is not null) { report.Messages.Add($"Refused: two rooms share grid cell {cells.Key.X},{cells.Key.Y}."); return report; }

        var extra = new HashSet<string>(paths, StringComparer.Ordinal);
        var validator = new RoomValidator(workspace) { ExtraObjects = extra };
        var store = new StageStore(workspace);
        var pending = new List<(GridRoom Req, RoomDocument Doc, string Generated)>();

        foreach (var req in request.Rooms)
        {
            var path = Normalize(req.ObjectPath);
            var name = path.StartsWith(prefix, StringComparison.Ordinal) ? path[prefix.Length..] : "";
            if (!FileRx().IsMatch(name))
            {
                report.Rooms.Add(new(path, "refused", $"Room file must be directly inside /{request.Area} and named with lowercase letters, digits and _.", null));
                continue;
            }
            var libFile = Path.Combine(root, name + ".c");
            RoomDocument doc;
            bool staged, isNew;
            if (File.Exists(libFile) || File.Exists(workspace.StagePathFor(libFile)))
                (doc, staged, isNew) = Open(libFile);
            else
            {
                doc = LpcRoomParser.ParseText(libFile, string.Format(NewRoomTemplate, path));
                staged = false; isNew = true;
            }
            var current = ToGrid(doc, path, staged, isNew);
            var exits = req.Exits.Select(e => new Exit(e.Direction.Trim(), Normalize(e.Destination))).ToList();
            var currentExits = doc.Exits.Select(e => new Exit(e.Direction, Normalize(e.Destination))).ToList();
            var wantShort = req.Short;
            var wantLong = req.Long.Replace("\r\n", "\n");
            var shortChanged = !StringComparer.Ordinal.Equals(wantShort, doc.ShortDescription);
            var longChanged = !StringComparer.Ordinal.Equals(wantLong, doc.LongDescription);
            var exitsChanged = !exits.SequenceEqual(currentExits);

            var refusals = new List<string>();
            if (shortChanged && !current.NameEditable && !isNew) refusals.Add("its name is not a plain literal");
            if (longChanged && !current.DescriptionEditable && !isNew) refusals.Add("its description is not a plain literal");
            if (exitsChanged && !current.ExitsEditable && !isNew) refusals.Add("its exits use macros, callbacks or dynamic code");
            if (refusals.Count > 0)
            {
                report.Rooms.Add(new(path, "refused", "Not written (unsupported LPC, source kept as is): " + string.Join("; ", refusals) + ".", null));
                continue;
            }
            if (!shortChanged && !longChanged && !exitsChanged && !(isNew && !staged))
            {
                report.Rooms.Add(new(path, "unchanged", staged ? "No change (already staged)." : "No change.", staged ? workspace.StagePathFor(libFile) : null));
                continue;
            }

            if (shortChanged) doc.ShortDescription = wantShort;
            if (longChanged) doc.LongDescription = wantLong;
            if (exitsChanged) { doc.Exits.Clear(); doc.Exits.AddRange(exits); }
            string generated;
            try { generated = LpcRoomGenerator.Generate(doc); }
            catch (InvalidOperationException e) { report.Rooms.Add(new(path, "refused", "Not written: " + e.Message, null)); continue; }

            var validation = validator.Validate(doc, generated);
            var errors = validation.Messages.Where(m => m.IsError).Select(m => $"{m.Code}: {m.Text}").ToList();
            if (errors.Count > 0)
            {
                report.Rooms.Add(new(path, "refused", "Not written, check failed: " + string.Join(" ", errors), null));
                continue;
            }
            pending.Add((req, doc, generated));
            foreach (var w in validation.Messages.Where(m => !m.IsError)) report.Messages.Add($"{path}: {w.Code}: {w.Text}");
        }

        foreach (var (req, doc, generated) in pending)
        {
            var stage = store.Save(doc, generated);
            report.Rooms.Add(new(Normalize(req.ObjectPath), "staged", $"Staged ({stage.Hash[..12]}).", stage.Path));
        }

        Directory.CreateDirectory(GridDir);
        var layout = ReadLayout(request.Area);
        foreach (var r in request.Rooms) layout[Normalize(r.ObjectPath)] = [r.X, r.Y];
        File.WriteAllText(LayoutPath(request.Area), JsonSerializer.Serialize(layout, Json));
        File.WriteAllText(CurrentAreaFile, request.Area + "\n");

        report.Staged = report.Rooms.Count(r => r.Outcome == "staged");
        report.Unchanged = report.Rooms.Count(r => r.Outcome == "unchanged");
        report.Refused = report.Rooms.Count(r => r.Outcome == "refused");
        report.Passed = report.Refused == 0 && report.Messages.All(m => !m.StartsWith("Refused", StringComparison.Ordinal));
        return report;
    }

    /// <summary>Every staged room of the area, as driver-validation targets.</summary>
    public IReadOnlyList<DriverValidationTarget> StagedTargets(string area)
    {
        var root = AreaRoot(area);
        var stagedRoot = StagedAreaRoot(area);
        if (!Directory.Exists(stagedRoot)) return [];
        return Directory.EnumerateFiles(stagedRoot, "*.c", SearchOption.TopDirectoryOnly).Order(StringComparer.Ordinal)
            .Select(f => new DriverValidationTarget(LpcRoomParser.Parse(f, Path.Combine(root, Path.GetFileName(f))), f))
            .ToList();
    }
}
