using System.Text.Json;

namespace AetherMUDStudio.Core;

/// <summary>1.1.0 local drafts on the owner's computer: one JSON file per review area project, saved at any
/// time, finished or not. Nothing here talks to Fedora.</summary>
public sealed class AreaProjectStore(string folder)
{
    public string Folder { get; } = folder;
    const string Ext = ".area.json";

    /// <summary>1.2.0: drafts holding copied hand-written rooms use this extension, which Studio 1.1.1 never lists,
    /// so an older Studio cannot open them and export the rooms without their preserved code.</summary>
    const string Ext2 = ".area2.json";

    public static string FileName(string area) => area.Replace('/', '~') + Ext;
    public string PathOf(string area) => File.Exists(Path2(area)) ? Path2(area) : Path.Combine(Folder, FileName(area));
    string Path2(string area) => Path.Combine(Folder, area.Replace('/', '~') + Ext2);

    public void Save(SandboxAreaModel m)
    {
        if (!SandboxRules.ValidArea(m.Area)) throw new InvalidOperationException("The area name is not valid.");
        Directory.CreateDirectory(Folder);
        var file = m.Rooms.Any(r => r.Preserved != null) || File.Exists(Path2(m.Area)) ? Path2(m.Area) : Path.Combine(Folder, FileName(m.Area));
        var tmp = file + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(m, SandboxRules.Json));
        File.Move(tmp, file, true);
    }

    public SandboxAreaModel? Load(string area)
    {
        if (!SandboxRules.ValidArea(area)) return null;
        foreach (var f in new[] { Path2(area), Path.Combine(Folder, FileName(area)) })
        {
            if (!File.Exists(f)) continue;
            try { return JsonSerializer.Deserialize<SandboxAreaModel>(File.ReadAllText(f), SandboxRules.Json); }
            catch { return null; }
        }
        return null;
    }

    public List<string> List()
    {
        if (!Directory.Exists(Folder)) return new();
        return Directory.EnumerateFiles(Folder, "*" + Ext).Select(f => Path.GetFileName(f)[..^Ext.Length])
            .Concat(Directory.EnumerateFiles(Folder, "*" + Ext2).Select(f => Path.GetFileName(f)[..^Ext2.Length]))
            .Select(a => a.Replace('~', '/')).Where(SandboxRules.ValidArea).Distinct().OrderBy(a => a, StringComparer.Ordinal).ToList();
    }

    /// <summary>A safe area ID from a display name: lowercase letters, digits and _, starting with a letter,
    /// at most 41 characters. Empty when the name has no usable characters.</summary>
    public static string SuggestId(string? name)
    {
        var b = new System.Text.StringBuilder();
        foreach (var c in (name ?? "").Trim().ToLowerInvariant())
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9') b.Append(c);
            else if (b.Length > 0 && b[^1] != '_') b.Append('_');
        }
        var id = b.ToString().Trim('_');
        if (id.Length == 0) return "";
        if (!char.IsAsciiLetterLower(id[0])) id = "area_" + id;
        return id.Length > 41 ? id[..41].TrimEnd('_') : id;
    }

    /// <summary>Why Create Area is not available, in words; null when it is.</summary>
    public string? CreateProblem(string? name, string? id)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Type a name for the area.";
        if (name!.Any(c => c < 0x20 || c > 126)) return "The name can use plain letters, digits, spaces and punctuation (no special characters).";
        if (string.IsNullOrWhiteSpace(id)) return "Type an area ID (the folder name).";
        if (!SandboxRules.ValidArea(id)) return "The area ID must start with a lowercase letter and use only lowercase letters, digits and _ (up to 41 characters; town/upper style sub-folders are allowed).";
        if (Load(id!) != null) return $"A draft with the ID {id} already exists on this computer: open it with Open Draft, or choose another ID.";
        return null;
    }

    public static SandboxAreaModel NewReview(string area) => new() { Area = area, Root = SandboxRules.ReviewRootRel, Source = new ProjectSource { Kind = "studio" } };

    /// <summary>1.2.0: explicit copy of an existing hand-written area (as read, read only, by the server) into a NEW
    /// review project. Copied rooms keep their whole source (PreservedRules). Exits between copied rooms whose exits
    /// Studio may write are pointed at the copies and listed; every other exit keeps its original destination.
    /// Rooms Studio cannot read safely stay read-only and are listed. Grid positions follow the compass exits.</summary>
    public static (SandboxAreaModel Project, List<string> Notes) CopyFromSource(SandboxAreaModel copy, string reviewArea)
    {
        if (!SandboxRules.ValidArea(reviewArea)) throw new InvalidOperationException("The new area name is not valid.");
        var notes = new List<string>();
        var p = NewReview(reviewArea);
        p.Source = new ProjectSource { Kind = "copy", Source = copy.Source.Source, Notes = "Copied by AetherMUD Studio from hand-written rooms; the originals were only read." };
        var byOrigin = copy.Rooms.Where(r => r.Preserved != null && !r.ReadOnly).ToDictionary(r => r.Preserved!.Origin, r => r.Id, StringComparer.Ordinal);
        foreach (var r in copy.Rooms)
        {
            r.Key = AreaDraft.NewKey(); r.BaseHash = ""; r.BaseSource = "";
            if (r.ReadOnly || r.Preserved == null) { r.ReadOnly = true; r.State = "read-only"; r.Changed = false; notes.Add($"{r.Id}: read-only ({r.ReadOnlyReason})"); p.Rooms.Add(r); continue; }
            r.State = "new"; r.Changed = true;
            var a = PreservedRules.Analyze(r.Preserved.Source);
            if (a.ExitsLock == null)
                foreach (var e in r.Exits)
                    if (byOrigin.TryGetValue(e.Destination, out var id))
                    {
                        var to = SandboxRules.ObjectPath(reviewArea, id, SandboxRules.ReviewRootRel);
                        notes.Add($"{r.Id} {e.Direction}: {e.Destination} -> {to}"); e.Destination = to;
                    }
            if (a.ExitsLock != null && r.Exits.Any(e => byOrigin.ContainsKey(e.Destination)))
                notes.Add($"{r.Id}: exits kept as written ({a.ExitsLock}); they still lead to the originals.");
            foreach (var why in new[] { ("short", a.ShortLock), ("long", a.LongLock), ("exits", a.ExitsLock) }.Where(x => x.Item2 != null))
                r.Notes.Add($"{why.Item1} kept as written: {why.Item2}.");
            if (a.Kept.Count > 0) r.Notes.Add("Kept exactly as written: " + string.Join("; ", a.Kept));
            r.Notes.Add($"Copied from {r.Preserved.Origin} (sha256 {r.Preserved.OriginHash[..12]}).");
            p.Rooms.Add(r);
        }
        Layout(p, byOrigin.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal));
        return (p, notes);
    }

    static readonly Dictionary<string, (int X, int Y, int F)> Step = new(StringComparer.Ordinal)
    {
        ["north"] = (0, -1, 0), ["south"] = (0, 1, 0), ["east"] = (1, 0, 0), ["west"] = (-1, 0, 0), ["northeast"] = (1, -1, 0),
        ["northwest"] = (-1, -1, 0), ["southeast"] = (1, 1, 0), ["southwest"] = (-1, 1, 0), ["up"] = (0, 0, 1), ["down"] = (0, 0, -1),
    };

    /// <summary>Places rooms by walking compass exits from the room with the most exits; a taken cell moves east.</summary>
    static void Layout(SandboxAreaModel p, Dictionary<string, string> byOrigin)
    {
        var byPath = p.Rooms.ToDictionary(r => SandboxRules.ObjectPath(p.Area, r.Id, p.Root), r => r, StringComparer.Ordinal);
        SandboxRoom? Target(string dest) => byPath.TryGetValue(dest, out var r) ? r : byOrigin.TryGetValue(dest, out var id) ? p.Rooms.FirstOrDefault(x => x.Id == id) : null;
        var placed = new Dictionary<SandboxRoom, (int X, int Y, int F)>();
        var taken = new HashSet<(int, int, int)>();
        foreach (var start in p.Rooms.OrderByDescending(r => r.Exits.Count))
        {
            if (placed.ContainsKey(start)) continue;
            var q = new Queue<(SandboxRoom R, (int X, int Y, int F) At)>();
            q.Enqueue((start, (taken.Count == 0 ? 0 : taken.Max(t => t.Item1) + 3, 0, 0)));
            while (q.Count > 0)
            {
                var (r, at) = q.Dequeue();
                if (placed.ContainsKey(r)) continue;
                while (taken.Contains(at)) at = (at.X + 1, at.Y, at.F);
                placed[r] = at; taken.Add(at);
                foreach (var e in r.Exits)
                    if (Step.TryGetValue(e.Direction, out var d) && Target(e.Destination) is { } n && !placed.ContainsKey(n))
                        q.Enqueue((n, (at.X + d.X, at.Y + d.Y, at.F + d.F)));
            }
        }
        foreach (var (r, at) in placed) { r.X = at.X; r.Y = at.Y; r.Floor = at.F; }
    }

    /// <summary>Explicit copy of a sandbox area (as loaded from Fedora, read only) into a NEW review project.
    /// The sandbox files are not moved, changed or deleted. Studio-generated rooms are copied as new,
    /// unexported rooms; exits into the sandbox area are pointed at the same room IDs in the review area and
    /// listed. Hand-written or edited rooms are not copied (their code could not be reproduced) and are listed.</summary>
    public static (SandboxAreaModel Project, List<string> Notes) CopyFromSandbox(SandboxAreaModel sandbox, string reviewArea)
    {
        if (!SandboxRules.ValidArea(reviewArea)) throw new InvalidOperationException("The new area name is not valid.");
        var notes = new List<string>();
        var p = NewReview(reviewArea);
        p.Source = new ProjectSource { Kind = "sandbox-copy", Source = $"/{SandboxRules.RootRel}/{sandbox.Area}", Notes = "Copied by AetherMUD Studio; the sandbox files were left as they were." };
        var from = $"/{SandboxRules.RootRel}/{sandbox.Area}/";
        foreach (var r in sandbox.Rooms)
        {
            if (r.ReadOnly) { notes.Add($"{r.Id}: not copied ({r.ReadOnlyReason})"); continue; }
            var c = new SandboxRoom
            {
                Key = AreaDraft.NewKey(), Id = r.Id, Short = r.Short, Long = r.Long, Light = r.Light, Indoors = r.Indoors,
                NoAttack = r.NoAttack, NoMagic = r.NoMagic, NoTeleport = r.NoTeleport, X = r.X, Y = r.Y, Floor = r.Floor,
                State = "new", Changed = true,
                Items = r.Items.Select(i => new RoomDetail { Names = i.Names.ToList(), Description = i.Description }).ToList(),
            };
            foreach (var e in r.Exits)
            {
                var dest = e.Destination;
                if (dest.StartsWith(from, StringComparison.Ordinal) && !dest[from.Length..].Contains('/'))
                {
                    dest = SandboxRules.ObjectPath(reviewArea, dest[from.Length..], SandboxRules.ReviewRootRel);
                    notes.Add($"{r.Id} {e.Direction}: {e.Destination} -> {dest}");
                }
                c.Exits.Add(new SandboxExit { Direction = e.Direction, Destination = dest });
            }
            p.Rooms.Add(c);
        }
        return (p, notes);
    }
}
