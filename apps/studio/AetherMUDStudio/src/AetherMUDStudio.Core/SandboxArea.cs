using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace AetherMUDStudio.Core;

/// <summary>Studio 0.8.0 sandbox area editor: rooms that Studio generates in full under the one approved
/// root, lib/domains/sandbox/. Only files carrying a valid generated-file marker are editable; anything
/// else opens read-only and is never rewritten.</summary>
public sealed class SandboxExit
{
    public string Direction { get; set; } = "";
    /// <summary>Mudlib object path without ".c", e.g. /domains/sandbox/myarea/hall.</summary>
    public string Destination { get; set; } = "";
}

/// <summary>1.1.0: an examinable room detail (set_items): one or more names a player can look at, and the text
/// shown. Only descriptive text; never an object, NPC or loot.</summary>
public sealed class RoomDetail
{
    public List<string> Names { get; set; } = [];
    public string Description { get; set; } = "";
}

/// <summary>1.1.0: where a project came from. Kept for imported projects (a converted map, a copied sandbox
/// area): source, creator, permission or license and attribution travel with the project and are never
/// invented by Studio.</summary>
public sealed class ProjectSource
{
    public string Kind { get; set; } = "studio";          // studio | sandbox-copy | import
    public string Source { get; set; } = "";
    public string Creator { get; set; } = "";
    public string Permission { get; set; } = "";
    public string License { get; set; } = "";
    public string Attribution { get; set; } = "";
    public string Notes { get; set; } = "";
}

public sealed class SandboxRoom
{
    /// <summary>1.1.0: stable internal identity. Moving a room never changes it or the file name (Id).</summary>
    public string Key { get; set; } = "";
    public string Id { get; set; } = "";
    public string Short { get; set; } = "";
    public string Long { get; set; } = "";
    public int Light { get; set; } = 2;
    public bool Indoors { get; set; }
    public bool NoAttack { get; set; }
    public bool NoMagic { get; set; }
    public bool NoTeleport { get; set; }
    public List<SandboxExit> Exits { get; set; } = [];
    public List<RoomDetail> Items { get; set; } = [];
    /// <summary>1.4.0 (E2): text for the explicit 'smell', 'listen' and 'search' commands (the "default" entry);
    /// "" means none. Never shown in the room description.</summary>
    public string Smell { get; set; } = "";
    public string Listen { get; set; } = "";
    public string Search { get; set; } = "";
    /// <summary>1.4.0: 2 when a copied room's items, smell, listen and search were read from its source. A copy saved by
    /// an older client (0) has none of them in the draft: they are treated as unchanged, never as removed.</summary>
    public int PreservedVersion { get; set; }
    /// <summary>1.5.0: a Wizard's Castle room (inherits /domains/castle/std/castle_room) and its data (CastleRules).</summary>
    public bool Castle { get; set; }
    public List<CastleSecret> Secrets { get; set; } = [];
    public List<CastleLock> Locks { get; set; } = [];
    public List<CastleTrigger> Triggers { get; set; } = [];
    /// <summary>Map position. Floor is the vertical level; rooms need not sit on a connected grid.</summary>
    public int X { get; set; }
    public int Y { get; set; }
    public int Floor { get; set; }
    // set by the server on load
    public bool ReadOnly { get; set; }
    public string ReadOnlyReason { get; set; } = "";
    public string State { get; set; } = "new";          // new | live | staged | read-only
    /// <summary>sha256 of the file Studio loaded ("" for a room that has no file yet). Save and publish
    /// refuse when the file on disk no longer has this hash (external edit).</summary>
    public string BaseHash { get; set; } = "";
    public string BaseSource { get; set; } = "";         // "live" | "staged" | ""
    public bool Changed { get; set; }
    public List<string> Notes { get; set; } = [];
    /// <summary>1.2.0: set for an explicit copy of a hand-written room (PreservedRules); null for a room Studio
    /// generates in full. Older clients ignore it; the server refuses to overwrite such a file from a room without it.</summary>
    public PreservedSource? Preserved { get; set; }
}

public sealed class SandboxAreaModel
{
    /// <summary>Area below the sandbox root, e.g. "myarea" or "town/upper" (lib path domains/sandbox/myarea).</summary>
    public string Area { get; set; } = "";
    /// <summary>1.1.1: the area's display name as the owner typed it (the ID above is the folder name).</summary>
    public string Name { get; set; } = "";
    /// <summary>1.1.0: the approved root this project is generated for: domains/sandbox (0.8 editor) or
    /// domains/review (Export to Fedora). Studio writes nowhere else.</summary>
    public string Root { get; set; } = SandboxRules.RootRel;
    public bool RootExists { get; set; }
    public ProjectSource Source { get; set; } = new();
    /// <summary>Revision of the area folder on Fedora after the last export (sha256 of every .c file and its hash).</summary>
    public string Revision { get; set; } = "";
    /// <summary>Hash of the export plan the owner confirmed; the server refuses an export whose plan differs.</summary>
    public string PlanHash { get; set; } = "";
    public List<SandboxRoom> Rooms { get; set; } = [];
    public List<string> Messages { get; set; } = [];
}

public sealed record SandboxOutcome(string File, string Outcome, string Detail);

public sealed class SandboxReport
{
    public string Area { get; set; } = "";
    public bool Passed { get; set; }
    public List<SandboxOutcome> Files { get; set; } = [];
    public List<string> Messages { get; set; } = [];
    public List<string> UpdateCommands { get; set; } = [];
    public string GotoPath { get; set; } = "";
    public string Diff { get; set; } = "";
    // 1.1.0 review export
    public string Destination { get; set; } = "";
    public string PlanHash { get; set; } = "";
    public string Revision { get; set; } = "";
    public bool RootExists { get; set; } = true;
    /// <summary>Room ID to the sha256 of its file on Fedora after the export (the next export's base).</summary>
    public Dictionary<string, string> Bases { get; set; } = new();
    /// <summary>1.4.0: what this Fedora build can write ("e2": smell, listen, search, items on copies). An older
    /// build sends none, and the client then refuses an export that would need them.</summary>
    public List<string> Features { get; set; } = [];
}

public static partial class SandboxRules
{
    public const string RootRel = "domains/sandbox";
    /// <summary>1.1.0 owner decision: the normal Export to Fedora destination.</summary>
    public const string ReviewRootRel = "domains/review";
    public static bool ValidRoot(string? r) => r == RootRel || r == ReviewRootRel;
    [GeneratedRegex(@"^[a-z0-9][a-z0-9\-]{1,40}$")] private static partial Regex KeyRx();
    /// <summary>A stable internal room key (letters, digits, -); never a file name.</summary>
    public static bool ValidKey(string? k) => k != null && KeyRx().IsMatch(k);
    public const string MarkerPrefix = "/* AetherMUD Studio generated room.";
    public static readonly string[] Standard =
        { "north", "south", "east", "west", "northeast", "northwest", "southeast", "southwest", "up", "down", "in", "out" };
    public static readonly IReadOnlyDictionary<string, string> Reverse = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["north"] = "south", ["south"] = "north", ["east"] = "west", ["west"] = "east",
        ["northeast"] = "southwest", ["southwest"] = "northeast", ["northwest"] = "southeast", ["southeast"] = "northwest",
        ["up"] = "down", ["down"] = "up", ["in"] = "out", ["out"] = "in",
    };
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    [GeneratedRegex(@"^[a-z][a-z0-9_]{0,40}$")] private static partial Regex IdRx();
    [GeneratedRegex(@"^[a-z][a-z0-9_]{0,40}(/[a-z][a-z0-9_]{0,40}){0,3}$")] private static partial Regex AreaRx();
    [GeneratedRegex(@"^[a-z][a-z0-9_\-]{0,23}$")] private static partial Regex CustomExitRx();
    [GeneratedRegex(@"^/[A-Za-z][A-Za-z0-9_]{0,40}(/[A-Za-z0-9_][A-Za-z0-9_]{0,40}){1,8}$")] private static partial Regex DestRx();

    public static bool ValidId(string? s) => s != null && IdRx().IsMatch(s);
    public static bool ValidArea(string? s) => s != null && AreaRx().IsMatch(s);
    public static bool IsStandard(string d) => Standard.Contains(d, StringComparer.Ordinal);
    /// <summary>The ten compass and vertical directions plus in and out, or a custom one-word name (lowercase
    /// letters, digits, _ and -): an exit becomes a command, so it cannot contain spaces. Never quotes,
    /// backslashes or control characters.</summary>
    public static bool ValidExitName(string? s) => s != null && (IsStandard(s) || CustomExitRx().IsMatch(s));
    /// <summary>An absolute mudlib object path without ".c": letters, digits and _ per segment, no "..".</summary>
    public static bool ValidDestination(string? s) => s != null && DestRx().IsMatch(s) && !s.Contains("..");
    public static string ObjectPath(string area, string id, string root = RootRel) => $"/{root}/{area}/{id}";
    public static string FileRel(string area, string id, string root = RootRel) => $"{root}/{area}/{id}.c";
    [GeneratedRegex(@"^[a-z0-9][a-z0-9 '\-]{0,39}$")] private static partial Regex ItemNameRx();
    /// <summary>An examinable name: lowercase letters, digits, spaces, apostrophes and hyphens, 1 to 40 characters.</summary>
    public static bool ValidItemName(string? s) => s != null && ItemNameRx().IsMatch(s) && s == s.Trim() && !s.Contains("  ");
    public static string Sha(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    public static string ShaFile(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

    /// <summary>LPC string literal escaping. Control characters other than newline and tab are refused, not
    /// silently dropped.</summary>
    public static string Escape(string value)
    {
        var b = new StringBuilder();
        foreach (var c in value.Replace("\r\n", "\n").Replace('\r', '\n'))
        {
            switch (c)
            {
                case '\\': b.Append(@"\\"); break;
                case '"': b.Append("\\\""); break;
                case '\n': b.Append(@"\n"); break;
                case '\t': b.Append(@"\t"); break;
                default:
                    if (c < 0x20 || c == 0x7f) throw new InvalidOperationException($"Text contains a control character (code {(int)c}).");
                    b.Append(c); break;
            }
        }
        return b.ToString();
    }

    /// <summary>Everything wrong with one room, in words. Empty when it can be generated.</summary>
    public static List<string> Problems(string area, SandboxRoom r, string root = RootRel)
    {
        var p = new List<string>();
        if (!ValidId(r.Id)) p.Add($"Room ID '{r.Id}': use 1 to 41 lowercase letters, digits or _, starting with a letter.");
        if (string.IsNullOrWhiteSpace(r.Short)) p.Add($"{r.Id}: the short description is empty.");
        if (string.IsNullOrWhiteSpace(r.Long)) p.Add($"{r.Id}: the long description is empty.");
        if (r.Short.Length > 120) p.Add($"{r.Id}: the short description is longer than 120 characters.");
        if (r.Long.Length > 4000) p.Add($"{r.Id}: the long description is longer than 4000 characters.");
        if (r.Short.Contains('\n')) p.Add($"{r.Id}: the short description must be one line.");
        foreach (var t in new[] { r.Short, r.Long })
        {
            if (t.Any(c => (c < 0x20 && c != '\n' && c != '\t') || c == 0x7f)) p.Add($"{r.Id}: text contains a control character.");
            if (t.Any(c => c > 127)) p.Add($"{r.Id}: text contains a non-ASCII character (for example a curly quote or a long dash); the driver files are ASCII.");
        }
        if (r.Light < 0 || r.Light > 3) p.Add($"{r.Id}: light must be 0 to 3.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in r.Exits)
        {
            if (!ValidExitName(e.Direction)) p.Add($"{r.Id}: exit name '{e.Direction}' is not allowed (standard directions, or one lowercase word).");
            else if (!seen.Add(e.Direction)) p.Add($"{r.Id}: two exits named '{e.Direction}'.");
            if (!ValidDestination(e.Destination)) p.Add($"{r.Id}: exit '{e.Direction}' destination '{e.Destination}' is not a mudlib object path such as /{root}/{area}/hall.");
        }
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < r.Items.Count; i++)
        {
            var it = r.Items[i];
            var label = it.Names.Count > 0 ? $"'{it.Names[0]}'" : $"#{i + 1}";
            if (it.Names.Count == 0) p.Add($"{r.Id}: examinable item {label} has no name.");
            foreach (var n in it.Names)
            {
                if (!ValidItemName(n)) p.Add($"{r.Id}: item name '{n}' is not allowed (lowercase letters, digits, spaces, ' and -, up to 40 characters).");
                else if (!names.Add(n)) p.Add($"{r.Id}: the item name '{n}' is used twice.");
            }
            if (string.IsNullOrWhiteSpace(it.Description)) p.Add($"{r.Id}: examinable item {label} has no description.");
            if (it.Description.Length > 2000) p.Add($"{r.Id}: examinable item {label} description is longer than 2000 characters.");
            if (it.Description.Any(c => (c < 0x20 && c != '\n' && c != '\t') || c == 0x7f)) p.Add($"{r.Id}: item {label} contains a control character.");
            if (it.Description.Any(c => c > 127)) p.Add($"{r.Id}: item {label} contains a non-ASCII character; the driver files are ASCII.");
        }
        if (r.Items.Count > 40) p.Add($"{r.Id}: more than 40 examinable items.");
        foreach (var (label, t) in new[] { ("short description", r.Short), ("long description", r.Long) })
            if (t.Contains(CastleRules.Placeholder, StringComparison.Ordinal)) p.Add($"{r.Id}: the {label} is placeholder text.");
        p.AddRange(CastleRules.Problems(r));
        foreach (var (label, t) in Senses(r))
        {
            if (t.Length > 2000) p.Add($"{r.Id}: the {label} text is longer than 2000 characters.");
            if (t.Any(c => (c < 0x20 && c != '\n' && c != '\t') || c == 0x7f)) p.Add($"{r.Id}: the {label} text contains a control character.");
            if (t.Any(c => c > 127)) p.Add($"{r.Id}: the {label} text contains a non-ASCII character; the driver files are ASCII.");
        }
        return p;
    }

    public static IEnumerable<(string Label, string Text)> Senses(SandboxRoom r) => new[] { ("smell", r.Smell ?? ""), ("listen", r.Listen ?? ""), ("search", r.Search ?? "") };
    /// <summary>True when a room uses a 1.4.0 (E2) field that an older Fedora build would not write.</summary>
    public static bool UsesCastle(SandboxRoom r) => CastleRules.Uses(r);
    public static string UnescapeText(string s) => Unescape(s);
    public static bool UsesE2(SandboxRoom r) => r.Preserved != null ? r.PreservedVersion >= 2 : Senses(r).Any(x => x.Text != "");

    /// <summary>The whole generated file: marker header (with the hash of the body), then the body.</summary>
    public static string Generate(string area, SandboxRoom r, string root = RootRel)
    {
        if (!ValidRoot(root)) throw new InvalidOperationException($"Refused: '{root}' is not an approved Studio root.");
        var problems = Problems(area, r, root);
        if (problems.Count > 0) throw new InvalidOperationException(string.Join(" ", problems));
        var body = Body(area, r);
        return Header(area, r.Id, Sha(body), root) + body;
    }

    static string Header(string area, string id, string hash, string root) =>
        $"{MarkerPrefix} Edit it in AetherMUD Studio; a hand edit makes Studio\n" +
        $"   open it read-only. studio-room: {ObjectPath(area, id, root)} studio-hash: {hash} */\n";

    static string Body(string area, SandboxRoom r)
    {
        var b = new StringBuilder();
        if (r.Castle) b.Append("#include <std.h>\n").Append(CastleRules.Define).Append("\ninherit CASTLE_ROOM;\n\n");     // 1.5.0
        else b.Append("#include <std.h>\n\ninherit ROOM;\n\n");
        b.Append("void create() {\n    ::create();\n");
        b.Append("    set_property(\"light\", ").Append(r.Light).Append(");\n");
        b.Append("    set_property(\"indoors\", ").Append(r.Indoors ? 1 : 0).Append(");\n");
        if (r.NoAttack) b.Append("    set_property(\"no attack\", 1);\n");
        if (r.NoMagic) b.Append("    set_property(\"no magic\", 1);\n");
        if (r.NoTeleport) b.Append("    set_property(\"no teleport\", 1);\n");
        b.Append("    set_short(\"").Append(Escape(r.Short.Trim())).Append("\");\n");
        b.Append("    set_long(\n");
        var lines = r.Long.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
        for (int i = 0; i < lines.Length; i++)
            b.Append("        \"").Append(Escape(lines[i])).Append(i < lines.Length - 1 ? "\\n\"\n" : "\\n\"\n");
        b.Append("    );\n");
        if (r.Exits.Count == 0) b.Append("    set_exits(([ ]));\n");
        else
        {
            b.Append("    set_exits(([\n");
            for (int i = 0; i < r.Exits.Count; i++)
                b.Append("        \"").Append(Escape(r.Exits[i].Direction)).Append("\" : \"").Append(Escape(r.Exits[i].Destination)).Append('"')
                 .Append(i < r.Exits.Count - 1 ? ",\n" : "\n");
            b.Append("    ]));\n");
        }
        // 1.1.0: examinable details. Always the array-key form, which std/room/items.c expands to every name.
        if (r.Items.Count > 0)
        {
            b.Append("    set_items(([\n");
            for (int i = 0; i < r.Items.Count; i++)
            {
                var it = r.Items[i];
                b.Append("        ({ ").Append(string.Join(", ", it.Names.Select(n => "\"" + Escape(n) + "\""))).Append(" }) :\n");
                b.Append("            \"").Append(Escape(it.Description.Replace("\r\n", "\n").TrimEnd('\n'))).Append("\\n\"")
                 .Append(i < r.Items.Count - 1 ? ",\n" : "\n");
            }
            b.Append("    ]));\n");
        }
        // 1.4.0: only explicit-command senses, each the "default" entry; absent when empty, so older rooms are unchanged
        foreach (var (fn, t) in new[] { ("set_smell", r.Smell ?? ""), ("set_listen", r.Listen ?? ""), ("set_search", r.Search ?? "") })
            if (t != "") b.Append("    ").Append(fn).Append("(\"default\", \"").Append(Escape(t.Replace("\r\n", "\n").TrimEnd('\n'))).Append("\");\n");
        if (r.Castle) b.Append(CastleRules.Calls(r));
        b.Append("}\n\n");
        // CLAUDE.md conventions: NPCs and objects are cloned in reset() with present() guards (none yet in
        // this slice), never in create() or set_long(); no ambient messages, no smell/listen in set_long.
        b.Append("void reset() {\n    ::reset();\n}\n");
        return b.ToString();
    }

    /// <summary>Adds (or replaces) one exit on an editable room. With reverse, also adds the opposite
    /// standard exit on the destination when that room is in this area, editable, and has no exit in that
    /// direction yet. Custom names never get a reverse. Nothing is ever removed from any other room.</summary>
    public static string Connect(SandboxAreaModel m, SandboxRoom from, string dir, string dest, bool reverse)
    {
        if (from.ReadOnly) return $"{from.Id} is read-only: {from.ReadOnlyReason}";
        if (PreservedRules.Lock(from, "exits") is { } locked) return $"{from.Id}: {locked}";
        if (!ValidExitName(dir)) return $"Exit name '{dir}' is not allowed.";
        if (!ValidDestination(dest)) return $"Destination '{dest}' is not a mudlib object path.";
        from.Exits.RemoveAll(e => e.Direction == dir);
        from.Exits.Add(new SandboxExit { Direction = dir, Destination = dest });
        from.Changed = true;
        var msg = $"{from.Id}: {dir} -> {dest}.";
        if (!reverse) return msg + " One-way.";
        if (!Reverse.TryGetValue(dir, out var back)) return msg + " No reverse: custom exit names never get one.";
        var to = m.Rooms.FirstOrDefault(r => ObjectPath(m.Area, r.Id, m.Root) == dest);
        if (to == null) return msg + " No reverse: the destination is not a room of this area.";
        if (to.ReadOnly) return msg + $" No reverse: {to.Id} is read-only.";
        if (PreservedRules.Lock(to, "exits") is { } why) return msg + $" No reverse: {to.Id}'s exits are kept as written ({why})";
        if (to.Exits.Any(e => e.Direction == back)) return msg + $" No reverse: {to.Id} already has a {back} exit (left unchanged).";
        to.Exits.Add(new SandboxExit { Direction = back, Destination = ObjectPath(m.Area, from.Id, m.Root) });
        to.Changed = true;
        return msg + $" Reverse added: {to.Id}: {back} -> {ObjectPath(m.Area, from.Id, m.Root)}.";
    }

    /// <summary>Is this a Studio-generated file whose body still matches its marker hash? Reason says why not.</summary>
    public static bool IsGenerated(string text, out string reason)
    {
        if (!text.StartsWith(MarkerPrefix, StringComparison.Ordinal)) { reason = "Hand-written room (no Studio marker): opened read-only and never rewritten."; return false; }
        var end = text.IndexOf("*/\n", StringComparison.Ordinal);
        var m = Regex.Match(end < 0 ? "" : text[..end], @"studio-hash: ([0-9a-f]{64})");
        if (end < 0 || !m.Success) { reason = "The Studio marker is damaged: opened read-only."; return false; }
        if (Sha(text[(end + 3)..]) != m.Groups[1].Value) { reason = "Edited outside Studio since it was generated: opened read-only so the hand edit is not lost."; return false; }
        reason = ""; return true;
    }

    /// <summary>Reads back a Studio-generated room (the parser handles the format Studio writes).</summary>
    public static SandboxRoom Read(string logicalPath, string text, string id)
    {
        var doc = LpcRoomParser.ParseText(logicalPath, text);
        SandboxRoom? castle = null;
        if (text.Contains("\ninherit CASTLE_ROOM;\n", StringComparison.Ordinal)) { castle = new SandboxRoom(); CastleRules.Read(text, castle); }
        int P(string k) => doc.Properties.TryGetValue(k, out var v) && int.TryParse(v.Trim('"'), out var n) ? n : 0;
        return new SandboxRoom
        {
            Id = id, Short = doc.ShortDescription, Long = doc.LongDescription.TrimEnd('\n'),
            Light = P("light"), Indoors = P("indoors") != 0, NoAttack = P("no attack") != 0, NoMagic = P("no magic") != 0, NoTeleport = P("no teleport") != 0,
            Exits = doc.Exits.Select(e => new SandboxExit { Direction = e.Direction, Destination = e.Destination }).ToList(),
            Items = ReadItems(text),
            Smell = ReadSense(text, "set_smell"), Listen = ReadSense(text, "set_listen"), Search = ReadSense(text, "set_search"),
            Castle = castle?.Castle ?? false, Secrets = castle?.Secrets ?? [], Locks = castle?.Locks ?? [], Triggers = castle?.Triggers ?? [],
        };
    }

    /// <summary>1.4.0: the "default" sense line exactly as Generate writes it ("" when absent).</summary>
    public static string ReadSense(string text, string fn)
    {
        var m = Regex.Match(text, "\n    " + fn + @"\(""default"", ""(?<t>(?:[^""\\]|\\.)*)""\);\n");
        return m.Success ? Unescape(m.Groups["t"].Value) : "";
    }

    [GeneratedRegex(@"\(\{\s*(?<names>""(?:[^""\\]|\\.)*""(?:\s*,\s*""(?:[^""\\]|\\.)*"")*)\s*\}\)\s*:\s*""(?<desc>(?:[^""\\]|\\.)*)""")]
    private static partial Regex ItemRx();
    [GeneratedRegex(@"""(?<s>(?:[^""\\]|\\.)*)""")] private static partial Regex StrRx();

    /// <summary>The examinable items of a Studio-generated file (the exact form Generate writes).</summary>
    public static List<RoomDetail> ReadItems(string text)
    {
        var at = text.IndexOf("    set_items(([\n", StringComparison.Ordinal);
        if (at < 0) return [];
        var end = text.IndexOf("\n    ]));\n", at, StringComparison.Ordinal);
        if (end < 0) return [];
        var block = text[at..end];
        return ItemRx().Matches(block).Select(m => new RoomDetail
        {
            Names = StrRx().Matches(m.Groups["names"].Value).Select(n => Unescape(n.Groups["s"].Value)).ToList(),
            Description = Unescape(m.Groups["desc"].Value) is var d && d.EndsWith('\n') ? d[..^1] : Unescape(m.Groups["desc"].Value),
        }).ToList();
    }

    static string Unescape(string s)
    {
        var b = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] != '\\' || i + 1 >= s.Length) { b.Append(s[i]); continue; }
            var c = s[++i];
            b.Append(c switch { 'n' => '\n', 't' => '\t', _ => c });
        }
        return b.ToString();
    }
}

/// <summary>1.8.5: the in-game lines an export calls for, for "Put in Client input" (never sent by Studio): one
/// 'update /domains/review/&lt;area&gt;/&lt;room&gt;' per file the export wrote (outcome exported new or exported changed; new or changed in a plan), then a 'goto' to the
/// first written room, or to the first room of the area when nothing was written.</summary>
public static class ExportGameLines
{
    public static List<string> For(SandboxReport rep, string area, IEnumerable<string> roomIds)
    {
        // The export rewrites a written file's outcome to "exported new" or "exported changed" (SandboxService.cs:527).
        var written = rep.Files.Where(f => f.Outcome is "new" or "changed" or "exported new" or "exported changed" && f.File.EndsWith(".c", StringComparison.Ordinal)
                                         && !f.File.Contains("..") && f.File.StartsWith("domains/review/", StringComparison.Ordinal))
                               .Select(f => "/" + f.File[..^2]).ToList();
        var lines = written.Select(p => "update " + p).ToList();
        var first = written.FirstOrDefault() ?? roomIds.Where(SandboxRules.ValidId).Select(id => SandboxRules.ObjectPath(area, id, "domains/review")).FirstOrDefault();
        if (first != null) lines.Add("goto " + first);
        return lines;
    }
}
