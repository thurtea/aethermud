using System.Text.Json;
using System.Text.RegularExpressions;

namespace AetherMUDStudio.Core;

/// <summary>One finding of the review summary. Kind: unfinished | invalid | reference | external.</summary>
public sealed record DraftIssue(string Key, string RoomId, string Kind, string Text)
{
    public bool Blocking => Kind is "unfinished" or "invalid" or "reference";
}

/// <summary>What deleting a room from the local draft would affect. Shown before the owner confirms.</summary>
public sealed record DeleteImpact(SandboxRoom Room, IReadOnlyList<string> Outgoing, IReadOnlyList<(SandboxRoom From, SandboxExit Exit)> Inbound, bool OnFedora)
{
    public string Describe(string root, string area)
    {
        var l = new List<string> { $"Delete room {Room.Id} from this local draft?" };
        l.Add(Outgoing.Count == 0 ? "Its own exits: none." : "Its own exits (removed with it): " + string.Join(", ", Outgoing) + ".");
        l.Add(Inbound.Count == 0 ? "Exits from other rooms of this draft that lead here: none."
            : "Exits from other rooms of this draft that lead here (removed too): " + string.Join(", ", Inbound.Select(i => $"{i.From.Id} {i.Exit.Direction}")) + ".");
        l.Add("Exits written in rooms outside this draft (other areas, hand-written files) are never changed by Studio; any that lead here would point at a missing room.");
        if (OnFedora) l.Add($"The exported file /{root}/{area}/{Room.Id}.c stays on Fedora: Studio never deletes server files.");
        return string.Join("\n", l);
    }
}

/// <summary>1.1.0 grid authoring engine for one area project (the same model the generator and the Fedora
/// service use). Every change is one undo step; text typing in one field coalesces into one step. Moving a
/// room changes only its map position: its Key and its file name (Id) stay. Adjacent rooms are never
/// connected unless the author connects them or chose automatic connections for a painted stroke.</summary>
public sealed class AreaDraft
{
    public SandboxAreaModel Model { get; private set; }
    readonly List<string> _undo = new(), _redo = new();
    string? _typing;
    public const int MaxUndo = 300;
    public event Action? Changed;

    public AreaDraft(SandboxAreaModel model)
    {
        Model = model;
        foreach (var r in Model.Rooms) if (!SandboxRules.ValidKey(r.Key)) r.Key = NewKey();
        foreach (var r in Model.Rooms) PreservedRules.Upgrade(r);        // 1.4.0: older drafts get their copies' items and senses from the source
    }

    public static string NewKey() => "r" + Guid.NewGuid().ToString("N")[..12];
    public string Root => Model.Root;
    public string PathOf(SandboxRoom r) => SandboxRules.ObjectPath(Model.Area, r.Id, Model.Root);
    public SandboxRoom? ByKey(string? key) => key == null ? null : Model.Rooms.FirstOrDefault(r => r.Key == key);
    public SandboxRoom? At(int x, int y, int floor) => Model.Rooms.FirstOrDefault(r => r.X == x && r.Y == y && r.Floor == floor);
    /// <summary>True when the draft has content not yet on Fedora (a new or changed room).</summary>
    public bool HasUnexported => Model.Rooms.Any(r => !r.ReadOnly && (r.Changed || r.BaseHash == ""));

    // ------------------------------------------------------------------ undo / redo
    string Snapshot() => JsonSerializer.Serialize(Model, SandboxRules.Json);
    void Push() { _undo.Add(Snapshot()); if (_undo.Count > MaxUndo) _undo.RemoveAt(0); _redo.Clear(); }
    /// <summary>Records one undo step before a structural change (and ends any typing step).</summary>
    public void Step() { _typing = null; Push(); }
    /// <summary>Records one undo step for typing in a field, once per field until another change.</summary>
    public void Typing(string token) { if (_typing == token) return; Push(); _typing = token; }
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public bool Undo() => Swap(_undo, _redo);
    public bool Redo() => Swap(_redo, _undo);
    bool Swap(List<string> from, List<string> to)
    {
        if (from.Count == 0) return false;
        to.Add(Snapshot());
        var s = from[^1]; from.RemoveAt(from.Count - 1);
        Model = JsonSerializer.Deserialize<SandboxAreaModel>(s, SandboxRules.Json)!;
        _typing = null; Changed?.Invoke();
        return true;
    }

    // ------------------------------------------------------------------ rooms
    public string NextId()
    {
        for (int n = 1; ; n++) { var id = "room_" + n; if (Model.Rooms.All(r => r.Id != id)) return id; }
    }

    SandboxRoom NewRoom(int x, int y, int floor) =>
        new() { Key = NewKey(), Id = NextId(), X = x, Y = y, Floor = floor, State = "new", Changed = true, Light = 2 };

    /// <summary>Creates a room in an empty cell (one undo step). Null when the cell is taken.</summary>
    public SandboxRoom? CreateAt(int x, int y, int floor)
    {
        if (At(x, y, floor) != null) return null;
        Step();
        var r = NewRoom(x, y, floor); Model.Rooms.Add(r); Changed?.Invoke();
        return r;
    }

    // painting: BeginStroke, PaintCell for each cell entered, EndStroke; the whole stroke is one undo step
    List<SandboxRoom>? _stroke;
    public void BeginStroke() { Step(); _stroke = new(); }
    public SandboxRoom? PaintCell(int x, int y, int floor)
    {
        if (_stroke == null || At(x, y, floor) != null) return null;
        var r = NewRoom(x, y, floor); Model.Rooms.Add(r); _stroke.Add(r); Changed?.Invoke();
        return r;
    }
    /// <summary>Ends a stroke. With autoConnect (an explicit author choice), each painted room gets two-way
    /// north/south/east/west exits to the cardinal neighbours on its floor that are editable and have no exit
    /// in that direction yet. Returns the number of exits added.</summary>
    public int EndStroke(bool autoConnect)
    {
        var painted = _stroke ?? new(); _stroke = null;
        if (painted.Count == 0) { if (_undo.Count > 0) _undo.RemoveAt(_undo.Count - 1); return 0; }
        var added = 0;
        if (autoConnect)
            foreach (var r in painted)
                foreach (var (dir, dx, dy) in new[] { ("north", 0, -1), ("south", 0, 1), ("east", 1, 0), ("west", -1, 0) })
                {
                    var n = At(r.X + dx, r.Y + dy, r.Floor);
                    if (n == null || PreservedRules.Lock(n, "exits") != null || r.Exits.Any(e => e.Direction == dir)) continue;
                    var back = SandboxRules.Reverse[dir];
                    if (n.Exits.Any(e => e.Direction == back)) continue;
                    r.Exits.Add(new SandboxExit { Direction = dir, Destination = PathOf(n) });
                    n.Exits.Add(new SandboxExit { Direction = back, Destination = PathOf(r) });
                    r.Changed = n.Changed = true; added += 2;
                }
        Changed?.Invoke();
        return added;
    }

    /// <summary>Moves a room to another cell or floor. Its Key, file name and exits stay exactly as they are.</summary>
    public string Move(SandboxRoom r, int x, int y, int floor)
    {
        if (r.X == x && r.Y == y && r.Floor == floor) return "";
        if (At(x, y, floor) is { } o) return $"Cell {x},{y} on floor {floor} already holds {o.Id}.";
        Step();
        r.X = x; r.Y = y; r.Floor = floor; Changed?.Invoke();
        return $"Moved {r.Id} to {x},{y} on floor {floor}. Its file name and exits are unchanged.";
    }

    /// <summary>Renames a room's file (ID). Only before it was first exported or published; exits of this
    /// draft that led to the old path follow the rename and are listed.</summary>
    public string Rename(SandboxRoom r, string id)
    {
        if (r.ReadOnly) return $"{r.Id} is read-only.";
        if (r.BaseHash != "" || r.State is "live" or "staged") return $"{r.Id} is already on Fedora: its file name cannot change (Studio never deletes or moves server files).";
        if (!SandboxRules.ValidId(id)) return $"Room ID '{id}': use 1 to 41 lowercase letters, digits or _, starting with a letter.";
        if (id == r.Id) return "";
        if (Model.Rooms.Any(o => o.Id == id)) return $"A room named {id} already exists in this area.";
        var from = PathOf(r);
        if (Model.Rooms.FirstOrDefault(o => o != r && o.Exits.Any(e => e.Destination == from) && PreservedRules.Lock(o, "exits") != null) is { } fixedRoom)
            return $"{fixedRoom.Id} has an exit to {r.Id} that is kept as written; rename refused so that exit does not break.";
        Step();
        var oldPath = PathOf(r); r.Id = id; var newPath = PathOf(r);
        var moved = new List<string>();
        foreach (var o in Model.Rooms.Where(o => !o.ReadOnly))
            foreach (var e in o.Exits.Where(e => e.Destination == oldPath)) { e.Destination = newPath; o.Changed = true; moved.Add($"{o.Id} {e.Direction}"); }
        r.Changed = true; Changed?.Invoke();
        return $"Renamed to {id}." + (moved.Count > 0 ? " Exits updated: " + string.Join(", ", moved) + "." : "");
    }

    public void Edit(SandboxRoom r, string field, Action<SandboxRoom> change)
    {
        if (r.ReadOnly || PreservedRules.Lock(r, field) != null) return;
        Typing(r.Key + "/" + field);
        change(r); r.Changed = true; Changed?.Invoke();
    }

    /// <summary>A structural change of one room (items added or removed, a property toggled): one undo step.</summary>
    public void Change(SandboxRoom r, Action<SandboxRoom> change, string field = "props")
    {
        if (r.ReadOnly || PreservedRules.Lock(r, field) != null) return;
        Step(); change(r); r.Changed = true; Changed?.Invoke();
    }

    // ------------------------------------------------------------------ exits
    public string Connect(SandboxRoom from, string dir, string dest, bool twoWay)
    {
        if (from.ReadOnly) return $"{from.Id} is read-only: {from.ReadOnlyReason}";
        if (PreservedRules.Lock(from, "exits") is { } locked) return $"{from.Id}: {locked}";
        if (!SandboxRules.ValidExitName(dir)) return $"Exit name '{dir}' is not allowed.";
        if (!SandboxRules.ValidDestination(dest)) return $"Destination '{dest}' is not a mudlib object path.";
        Step();
        var msg = SandboxRules.Connect(Model, from, dir, dest, twoWay);
        Changed?.Invoke();
        return msg;
    }

    /// <summary>The direction from a to b when b is a compass neighbour on the same floor, or straight above
    /// or below; otherwise null (the author then names the exit).</summary>
    public static string? DirectionBetween(SandboxRoom a, SandboxRoom b)
    {
        int dx = b.X - a.X, dy = b.Y - a.Y, df = b.Floor - a.Floor;
        if (df != 0) return dx == 0 && dy == 0 ? (df > 0 ? "up" : "down") : null;
        return (dx, dy) switch
        {
            (0, -1) => "north", (0, 1) => "south", (1, 0) => "east", (-1, 0) => "west",
            (1, -1) => "northeast", (-1, -1) => "northwest", (1, 1) => "southeast", (-1, 1) => "southwest",
            _ => null,
        };
    }

    public string RemoveExit(SandboxRoom r, SandboxExit e)
    {
        if (r.ReadOnly || !r.Exits.Contains(e)) return "";
        if (PreservedRules.Lock(r, "exits") is { } locked) return $"{r.Id}: {locked}";
        Step(); r.Exits.Remove(e); r.Changed = true; Changed?.Invoke();
        return $"Removed {r.Id}: {e.Direction}. Exits in other rooms that lead here are not changed.";
    }

    // ------------------------------------------------------------------ delete
    public DeleteImpact Impact(SandboxRoom r)
    {
        var path = PathOf(r);
        var inbound = Model.Rooms.Where(o => o != r).SelectMany(o => o.Exits.Where(e => e.Destination == path).Select(e => (o, e))).ToList();
        return new DeleteImpact(r, r.Exits.Select(e => $"{e.Direction} -> {e.Destination}").ToList(), inbound, r.BaseHash != "" || r.State is "live" or "staged");
    }

    /// <summary>Deletes a room from the local draft after the owner confirmed the impact. Inbound exits from
    /// editable rooms of this draft are removed (they were listed); read-only rooms are never changed, so a
    /// read-only inbound exit refuses the delete. Nothing on Fedora is touched.</summary>
    public string Delete(SandboxRoom r, DeleteImpact confirmed)
    {
        if (r.ReadOnly) return $"{r.Id} is read-only: it is not part of what Studio may change.";
        var now = Impact(r);
        if (now.Inbound.Count != confirmed.Inbound.Count || now.Outgoing.Count != confirmed.Outgoing.Count) return "The room's links changed since you confirmed. Press Delete Room again.";
        if (now.Inbound.FirstOrDefault(i => i.From.ReadOnly) is { From: { } ro }) return $"{ro.Id} is read-only and has an exit here; Studio does not change it, so the room is kept.";
        if (now.Inbound.FirstOrDefault(i => PreservedRules.Lock(i.From, "exits") != null) is { From: { } kept }) return $"{kept.Id} has an exit here that is kept as written; Studio does not change it, so the room is kept.";
        Step();
        foreach (var (from, e) in now.Inbound) { from.Exits.Remove(e); from.Changed = true; }
        Model.Rooms.Remove(r); Changed?.Invoke();
        return $"Deleted {r.Id} from the draft" + (now.Inbound.Count > 0 ? $" and {now.Inbound.Count} exit(s) leading to it" : "") + "." +
               (now.OnFedora ? " Its exported file stays on Fedora." : "");
    }

    // ------------------------------------------------------------------ review summary
    static readonly Regex Unfinished = new(@"(is empty|has no description|has no name|is placeholder text)\.$");

    public List<DraftIssue> Issues()
    {
        var list = new List<DraftIssue>();
        var areaPrefix = $"/{Model.Root}/{Model.Area}/";
        var paths = Model.Rooms.Where(r => SandboxRules.ValidId(r.Id)).Select(PathOf).ToHashSet(StringComparer.Ordinal);
        foreach (var r in Model.Rooms.OrderBy(r => r.Floor).ThenBy(r => r.Y).ThenBy(r => r.X))
        {
            if (r.ReadOnly) { list.Add(new(r.Key, r.Id, "external", $"{r.Id}: read-only, not written by Studio. {r.ReadOnlyReason}")); continue; }
            foreach (var p in r.Preserved != null ? PreservedRules.Problems(Model.Area, r, Model.Root) : SandboxRules.Problems(Model.Area, r, Model.Root))
                list.Add(new(r.Key, r.Id, Unfinished.IsMatch(p) ? "unfinished" : "invalid", p));
            foreach (var e in r.Exits.Concat(CastleRules.Ways(r).Select(w => new SandboxExit { Direction = w.Label, Destination = w.Dest })))
            {
                if (!SandboxRules.ValidDestination(e.Destination)) continue;      // already invalid above
                if (e.Destination.StartsWith(areaPrefix, StringComparison.Ordinal) && e.Destination.Count(c => c == '/') == areaPrefix.Count(c => c == '/'))
                {
                    if (!paths.Contains(e.Destination)) list.Add(new(r.Key, r.Id, "reference", $"{r.Id}: exit '{e.Direction}' leads to {e.Destination[areaPrefix.Length..]}, which is not a room of this area."));
                    else if (Model.Rooms.FirstOrDefault(o => PathOf(o) == e.Destination) is { ReadOnly: true, BaseHash: "" } ro)
                        list.Add(new(r.Key, r.Id, "reference", $"{r.Id}: exit '{e.Direction}' leads to {ro.Id}, a read-only room that is not on Fedora and is never exported, so the exit would not resolve."));
                }
                else list.Add(new(r.Key, r.Id, "external", $"{r.Id}: exit '{e.Direction}' leaves the area to {e.Destination} (export refuses it if no such room exists on Fedora)."));
            }
        }
        return list;
    }
}
