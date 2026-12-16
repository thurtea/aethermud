using System.Text;
using System.Text.RegularExpressions;

namespace AetherMUDStudio.Core;

/// <summary>1.5.0 Wizard's Castle data (castle-20261126, /domains/castle/std/castle_room.c). A Studio room marked
/// Castle inherits that file and gets plain data calls: secret ways opened by 'search', locked ways that need a key
/// item, and triggers. Studio writes only literal calls; all behaviour lives in the reviewed castle file.</summary>
public sealed class CastleSecret { public string Thing { get; set; } = ""; public string Dir { get; set; } = ""; public string Dest { get; set; } = ""; public string Text { get; set; } = ""; }
public sealed class CastleLock { public string Dir { get; set; } = ""; public string Dest { get; set; } = ""; public string KeyId { get; set; } = ""; public string Text { get; set; } = ""; }
public sealed class CastleTrigger { public string Verb { get; set; } = ""; public string Arg { get; set; } = ""; public string Text { get; set; } = ""; public string Secret { get; set; } = ""; }

public static partial class CastleRules
{
    public const string File = "/domains/castle/std/castle_room";
    public const string LibFile = "domains/castle/std/castle_room.c";
    public const string Define = "#define CASTLE_ROOM \"" + File + "\"\n";
    public const string Placeholder = "PLACEHOLDER";
    /// <summary>The directions castle_room.c accepts for secret and locked ways (its DIRS).</summary>
    public static readonly string[] Dirs = { "north", "south", "east", "west", "up", "down", "out", "northeast", "northwest", "southeast", "southwest" };
    static readonly HashSet<string> ReservedVerbs = new(StringComparer.Ordinal)
    { "look", "l", "search", "smell", "listen", "say", "get", "take", "drop", "give", "put", "quit", "go", "enter", "n", "s", "e", "w", "u", "d", "ne", "nw", "se", "sw", "kill", "attack", "inventory", "i", "score" };
    [GeneratedRegex("^[a-z]{2,20}$")] private static partial Regex VerbRx();

    public static bool Uses(SandboxRoom r) => r.Castle || r.Secrets.Count > 0 || r.Locks.Count > 0 || r.Triggers.Count > 0;

    static bool Bad(string t) => t.Any(c => (c < 0x20 && c != '\t') || c == 0x7f || c > 127);

    /// <summary>Problems with a room's castle data, in words (empty when fine).</summary>
    public static List<string> Problems(SandboxRoom r)
    {
        var p = new List<string>();
        if (!Uses(r)) return p;
        if (r.Preserved != null) { p.Add($"{r.Id}: castle data is only for new rooms, not copies of hand-written rooms."); return p; }
        if (!r.Castle) p.Add($"{r.Id}: secret ways, locked ways and triggers need 'Castle room' ticked.");
        var dirs = new HashSet<string>(r.Exits.Select(e => e.Direction), StringComparer.Ordinal);
        var things = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in r.Secrets)
        {
            if (!SandboxRules.ValidItemName(s.Thing)) p.Add($"{r.Id}: secret way: '{s.Thing}' is not a name a player can search (lowercase words, up to 40 characters).");
            else if (!things.Add(s.Thing)) p.Add($"{r.Id}: two secret ways are found by searching '{s.Thing}'.");
            if (!Dirs.Contains(s.Dir)) p.Add($"{r.Id}: secret way '{s.Thing}': '{s.Dir}' is not a direction the castle accepts ({string.Join(", ", Dirs)}).");
            else if (!dirs.Add(s.Dir)) p.Add($"{r.Id}: the room already has a way {s.Dir}; a secret way needs a free direction.");
            if (!SandboxRules.ValidDestination(s.Dest)) p.Add($"{r.Id}: secret way '{s.Thing}' leads to '{s.Dest}', which is not a room ID of this area or an object path.");
            if (s.Text.Length > 500 || Bad(s.Text)) p.Add($"{r.Id}: secret way '{s.Thing}': the text must be at most 500 plain ASCII characters on one line.");
            if (s.Text.Contains(Placeholder)) p.Add($"{r.Id}: secret way '{s.Thing}' text is placeholder text.");
        }
        foreach (var l in r.Locks)
        {
            if (!Dirs.Contains(l.Dir)) p.Add($"{r.Id}: locked way: '{l.Dir}' is not a direction the castle accepts.");
            else if (!dirs.Add(l.Dir)) p.Add($"{r.Id}: the room already has a way {l.Dir}; a locked way needs a free direction.");
            if (!SandboxRules.ValidDestination(l.Dest)) p.Add($"{r.Id}: locked way {l.Dir} leads to '{l.Dest}', which is not a room ID of this area or an object path.");
            if (!SandboxRules.ValidItemName(l.KeyId)) p.Add($"{r.Id}: locked way {l.Dir}: the key '{l.KeyId}' must be an item id (lowercase words).");
            if (l.Text.Length > 500 || Bad(l.Text)) p.Add($"{r.Id}: locked way {l.Dir}: the text must be at most 500 plain ASCII characters on one line.");
        }
        var trig = new HashSet<string>(StringComparer.Ordinal);
        foreach (var t in r.Triggers)
        {
            if (!VerbRx().IsMatch(t.Verb) || ReservedVerbs.Contains(t.Verb) || SandboxRules.IsStandard(t.Verb) || r.Exits.Any(e => e.Direction == t.Verb))
                p.Add($"{r.Id}: trigger verb '{t.Verb}' must be one lowercase word that is not a direction, an exit or a common command (look, search, get ...).");
            if (t.Arg != "" && !SandboxRules.ValidItemName(t.Arg)) p.Add($"{r.Id}: trigger '{t.Verb} {t.Arg}': the object must be lowercase words.");
            if (!trig.Add(t.Verb + " " + t.Arg)) p.Add($"{r.Id}: two triggers for '{t.Verb} {t.Arg}'.");
            if (string.IsNullOrWhiteSpace(t.Text)) p.Add($"{r.Id}: trigger '{t.Verb} {t.Arg}' has no description.");
            else if (t.Text.Length > 500 || Bad(t.Text)) p.Add($"{r.Id}: trigger '{t.Verb} {t.Arg}': the text must be at most 500 plain ASCII characters on one line.");
            if (t.Text.Contains(Placeholder)) p.Add($"{r.Id}: trigger '{t.Verb} {t.Arg}' text is placeholder text.");
            if (t.Secret != "" && !r.Secrets.Any(s => s.Thing == t.Secret)) p.Add($"{r.Id}: trigger '{t.Verb} {t.Arg}' opens '{t.Secret}', which is not one of this room's secret ways.");
        }
        return p;
    }

    /// <summary>Destinations a castle room's secret and locked ways lead to, as (label, path), for reference checks.</summary>
    public static IEnumerable<(string Label, string Dest)> Ways(SandboxRoom r) =>
        r.Secrets.Select(s => ($"secret way {s.Dir} ({s.Thing})", s.Dest)).Concat(r.Locks.Select(l => ($"locked way {l.Dir}", l.Dest)));

    static string Q(string s) => "\"" + SandboxRules.Escape(s) + "\"";

    /// <summary>The castle data calls, in the fixed order Studio writes them (after set_exits and the senses).</summary>
    public static string Calls(SandboxRoom r)
    {
        var b = new StringBuilder();
        foreach (var s in r.Secrets) b.Append($"    set_secret_exit({Q(s.Thing)}, {Q(s.Dir)}, {Q(s.Dest)}, {Q(s.Text)});\n");
        foreach (var l in r.Locks) b.Append($"    set_locked_exit({Q(l.Dir)}, {Q(l.Dest)}, {Q(l.KeyId)}, {Q(l.Text)});\n");
        foreach (var t in r.Triggers) b.Append($"    set_trigger({Q(t.Verb)}, {Q(t.Arg)}, {Q(t.Text)}, {Q(t.Secret)});\n");
        return b.ToString();
    }

    const string S = @"""((?:[^""\\]|\\.)*)""";
    static readonly Regex SecretRx = new(@"\n    set_secret_exit\(" + S + ", " + S + ", " + S + ", " + S + @"\);(?=\n)");
    static readonly Regex LockRx = new(@"\n    set_locked_exit\(" + S + ", " + S + ", " + S + ", " + S + @"\);(?=\n)");
    static readonly Regex TrigRx = new(@"\n    set_trigger\(" + S + ", " + S + ", " + S + ", " + S + @"\);(?=\n)");

    /// <summary>Reads back exactly what Calls() writes, from a Studio-generated file.</summary>
    public static void Read(string text, SandboxRoom r)
    {
        r.Castle = text.Contains("\ninherit CASTLE_ROOM;\n", StringComparison.Ordinal);
        string U(Match m, int i) => SandboxRules.UnescapeText(m.Groups[i].Value);
        r.Secrets = SecretRx.Matches(text).Select(m => new CastleSecret { Thing = U(m, 1), Dir = U(m, 2), Dest = U(m, 3), Text = U(m, 4) }).ToList();
        r.Locks = LockRx.Matches(text).Select(m => new CastleLock { Dir = U(m, 1), Dest = U(m, 2), KeyId = U(m, 3), Text = U(m, 4) }).ToList();
        r.Triggers = TrigRx.Matches(text).Select(m => new CastleTrigger { Verb = U(m, 1), Arg = U(m, 2), Text = U(m, 3), Secret = U(m, 4) }).ToList();
    }

    // ------------------------------------------------------------------ the inspector's text form
    // One line per entry, fields separated by '|'. A destination may be a room ID of this area or a full path.
    public static string FormatSecrets(SandboxRoom r, string area, string root) => string.Join("\n", r.Secrets.Select(s => $"{s.Thing} | {s.Dir} | {Short(s.Dest, area, root)} | {s.Text}"));
    public static string FormatLocks(SandboxRoom r, string area, string root) => string.Join("\n", r.Locks.Select(l => $"{l.Dir} | {Short(l.Dest, area, root)} | {l.KeyId} | {l.Text}"));
    public static string FormatTriggers(SandboxRoom r) => string.Join("\n", r.Triggers.Select(t => $"{t.Verb} | {t.Arg} | {t.Text} | {t.Secret}"));
    static string Short(string dest, string area, string root) { var pre = $"/{root}/{area}/"; return dest.StartsWith(pre, StringComparison.Ordinal) && !dest[pre.Length..].Contains('/') ? dest[pre.Length..] : dest; }
    static string Full(string d, string area, string root) => d.StartsWith('/') ? d : SandboxRules.ObjectPath(area, d, root);
    static string[] Fields(string line, int n) { var f = line.Split('|', n).Select(x => x.Trim()).ToList(); while (f.Count < n) f.Add(""); return f.ToArray(); }
    static IEnumerable<string> Lines(string? text) => (text ?? "").Replace("\r\n", "\n").Split('\n').Where(l => l.Trim() != "");
    public static List<CastleSecret> ParseSecrets(string? text, string area, string root) =>
        Lines(text).Select(l => Fields(l, 4)).Select(f => new CastleSecret { Thing = f[0].ToLowerInvariant(), Dir = f[1].ToLowerInvariant(), Dest = Full(f[2], area, root), Text = f[3] }).ToList();
    public static List<CastleLock> ParseLocks(string? text, string area, string root) =>
        Lines(text).Select(l => Fields(l, 4)).Select(f => new CastleLock { Dir = f[0].ToLowerInvariant(), Dest = Full(f[1], area, root), KeyId = f[2].ToLowerInvariant(), Text = f[3] }).ToList();
    public static List<CastleTrigger> ParseTriggers(string? text) =>
        Lines(text).Select(l => Fields(l, 4)).Select(f => new CastleTrigger { Verb = f[0].ToLowerInvariant(), Arg = f[1].ToLowerInvariant(), Text = f[2], Secret = f[3].ToLowerInvariant() }).ToList();
}

/// <summary>1.5.0 Generate Floor from Template: a new local draft for one castle floor (its own area,
/// castle/fNNN; floor 0 is castle/lobby) with a corridor, side rooms and a stair room. Every text is
/// PLACEHOLDER, so the draft counts as unfinished and export waits until the author writes real text.
/// Only the way down is linked (to the floor below, built first); the way up is added once the floor above exists.</summary>
public static class CastleTemplate
{
    public static string AreaOf(int floor) => floor == 0 ? "castle/lobby" : $"castle/f{floor:000}";

    public static string? Problem(int floor, int corridor, int sidePairs, int stairAt)
    {
        if (floor < 0 || floor > 100) return "The floor number must be 0 (lobby) to 100.";
        if (corridor < 3 || corridor > 16) return "The corridor must be 3 to 16 rooms long.";
        if (sidePairs < 0 || sidePairs > corridor - 1) return $"Side room pairs must be 0 to {corridor - 1} (one corridor room is kept for the stair).";
        if (stairAt < 1 || stairAt > corridor) return $"The stair position must be 1 to {corridor} (a corridor room number).";
        var n = corridor + 2 * sidePairs + 1;
        if (n > 40) return $"That would make {n} rooms; keep a floor at 40 rooms or fewer.";
        return null;
    }

    public static SandboxAreaModel Floor(int floor, int corridor, int sidePairs, int stairAt, string root = SandboxRules.ReviewRootRel)
    {
        var why = Problem(floor, corridor, sidePairs, stairAt);
        if (why != null) throw new ArgumentException(why);
        var area = AreaOf(floor);
        var m = AreaProjectStore.NewReview(area);
        m.Name = floor == 0 ? "Wizard's Castle: lobby" : $"Wizard's Castle: floor {floor}";
        m.RootExists = true;
        string P(string id) => SandboxRules.ObjectPath(area, id, root);
        SandboxRoom Room(string id, int x, int y, string what) => new()
        {
            Key = AreaDraft.NewKey(), Id = id, X = x, Y = y, Castle = true, Indoors = true, Light = 2,
            Short = $"{CastleRules.Placeholder}: {what}, {(floor == 0 ? "lobby" : "floor " + floor)}",
            Long = $"{CastleRules.Placeholder}: describe {what}. Write it in your own words; no NPCs or objects here.",
        };
        void Link(SandboxRoom a, string dir, SandboxRoom b, string back)
        { a.Exits.Add(new SandboxExit { Direction = dir, Destination = P(b.Id) }); b.Exits.Add(new SandboxExit { Direction = back, Destination = P(a.Id) }); }
        var halls = Enumerable.Range(1, corridor).Select(i => Room($"hall_{i:00}", i - 1, 0, $"corridor {i} of {corridor}")).ToList();
        m.Rooms.AddRange(halls);
        for (var i = 1; i < halls.Count; i++) Link(halls[i - 1], "east", halls[i], "west");
        var stair = Room("stair", stairAt - 1, -1, "the stair room");
        m.Rooms.Add(stair); Link(halls[stairAt - 1], "north", stair, "south");
        if (floor > 0) stair.Exits.Add(new SandboxExit { Direction = "down", Destination = SandboxRules.ObjectPath(AreaOf(floor - 1), "stair", root) });
        var free = Enumerable.Range(0, corridor).Where(i => i != stairAt - 1).ToList();
        for (var k = 0; k < sidePairs; k++)
        {
            var i = free[(int)Math.Round(k * (free.Count - 1) / (double)Math.Max(1, sidePairs - 1))];
            if (sidePairs == 1) i = free[free.Count / 2];
            var n = Room($"room_{k + 1:00}n", i, -1, $"side room {k + 1} north");
            var s = Room($"room_{k + 1:00}s", i, 1, $"side room {k + 1} south");
            m.Rooms.Add(n); m.Rooms.Add(s);           // side positions are distinct and never the stair's column
            Link(halls[i], "north", n, "south");
            Link(halls[i], "south", s, "north");
        }
        return m;
    }
}
