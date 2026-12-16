using System.Text;
using System.Text.RegularExpressions;

namespace AetherMUDStudio.Core;

/// <summary>1.2.0 existing-area editing, batch E1. An explicit COPY of a hand-written room: the whole original
/// source travels with the room. Studio may rewrite only the set_short(), set_long() and set_exits() calls of
/// create(), and only when each is one unconditional literal call; every other byte (reset() and its spawns,
/// set_smell/set_listen, set_items, properties, #defines, comments, custom functions) is kept exactly as
/// written. Anything Studio cannot prove safe is locked with a reason, never flattened or dropped. The original
/// file is only read.</summary>
public sealed class PreservedSource
{
    /// <summary>Object path of the hand-written original the copy was made from (read only).</summary>
    public string Origin { get; set; } = "";
    /// <summary>sha256 of the original file when it was copied.</summary>
    public string OriginHash { get; set; } = "";
    /// <summary>The current source of the copy, without any Studio marker.</summary>
    public string Source { get; set; } = "";
}

public sealed record SourceSpan(int Start, int End, string Indent);

/// <summary>What Studio can safely do with one copied room's source.</summary>
public sealed class PreservedAnalysis
{
    public string? Fatal { get; init; }
    public SourceSpan? ShortSpan { get; set; }
    public string Short { get; set; } = "";
    public string? ShortLock { get; set; }
    public SourceSpan? LongSpan { get; set; }
    public string Long { get; set; } = "";
    public string? LongLock { get; set; }
    public SourceSpan? ExitsSpan { get; set; }
    public List<SandboxExit> Exits { get; set; } = [];
    public string? ExitsLock { get; set; }
    /// <summary>1.4.0 (E2): items, smell, listen and search. Each is editable when its call is one plain literal call in
    /// create() (senses: the "default" entry only), or absent and a new call can be placed after set_long().</summary>
    public Dictionary<string, Part> Parts { get; } = new(StringComparer.Ordinal);
    /// <summary>Where a missing call is inserted: just after the set_long() statement (null: nowhere safe).</summary>
    public int? InsertAt { get; set; }
    public string InsertIndent { get; set; } = "    ";
    public List<RoomDetail> Items { get; set; } = [];
    /// <summary>What is kept exactly as written (shown to the author).</summary>
    public List<string> Kept { get; } = [];
}

/// <summary>One E2 field of a copied room: its current value, where its call is (null when absent) and why it is locked.</summary>
public sealed class Part
{
    public string Value { get; set; } = "";
    public SourceSpan? Span { get; set; }
    public string? Lock { get; set; }
    public bool Absent => Span == null && Lock == null;
}

public static class PreservedRules
{
    /// <summary>E2 fields: field name to the LPC function Studio writes.</summary>
    public static readonly (string Field, string Fn)[] SenseFns = { ("smell", "set_smell"), ("listen", "set_listen"), ("search", "set_search") };
    public const string KindTag = "studio-kind: preserved";
    public const string ItemsPropsLock = "Copied room: its properties (light, indoors, no attack, no magic, no teleport) are kept exactly as written; editing them is a later batch.";
    static readonly string[] ExitFunctions = { "add_exit", "remove_exit", "set_enters", "add_enter", "remove_enter",
        "set_pre_exit_functions", "set_post_exit_functions", "set_invis_exits", "add_invis_exit" };
    static readonly Regex FnHead = new(@"(?<![\w$])(?:(?:static|private|public|protected|nomask|varargs|nosave)\s+)*(?:void|int|string|mixed|object|status|mapping|float|function)\s*\*?\s*(?<name>[A-Za-z_]\w*)\s*\([^;{}()]*\)\s*\{", RegexOptions.Compiled);
    static readonly Regex InheritRoom = new(@"(?<![\w$])inherit\s+ROOM\s*;", RegexOptions.Compiled);
    static readonly Regex InheritRoomPath = new(@"(?<![\w$])inherit\s+""/std/room(?:\.c)?""\s*;", RegexOptions.Compiled);

    // ------------------------------------------------------------------ lexer
    /// <summary>The source with comments, string and character literals and preprocessor lines replaced by spaces
    /// (same length, newlines kept), so searches see only code and offsets stay valid in the original.</summary>
    public static string Mask(string s, List<(int Start, int End)> strings, List<(int Start, int End)> preproc)
    {
        var m = s.ToCharArray(); int i = 0, n = s.Length; var lineStart = true;
        void Blank(int a, int b) { for (var k = a; k < b && k < n; k++) if (m[k] != '\n') m[k] = ' '; }
        while (i < n)
        {
            var c = s[i];
            if (c == '\n') { lineStart = true; i++; continue; }
            if (lineStart && (c == ' ' || c == '\t' || c == '\r')) { i++; continue; }
            if (lineStart && c == '#')
            {
                var j = i;
                while (j < n && s[j] != '\n') j += s[j] == '\\' && j + 1 < n && s[j + 1] == '\n' ? 2 : 1;
                preproc.Add((i, j)); Blank(i, j); i = j; continue;
            }
            lineStart = false;
            if (c == '/' && i + 1 < n && s[i + 1] == '*')
            {
                var j = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                if (j < 0) throw new FormatException("an unterminated /* comment");
                Blank(i, j + 2); i = j + 2; continue;
            }
            if (c == '/' && i + 1 < n && s[i + 1] == '/') { var j = s.IndexOf('\n', i); j = j < 0 ? n : j; Blank(i, j); i = j; continue; }
            if (c == '"')
            {
                var j = i + 1;
                while (j < n && s[j] != '"' && s[j] != '\n') j += s[j] == '\\' ? 2 : 1;
                if (j >= n || s[j] != '"') throw new FormatException("a string that does not end on its line");
                strings.Add((i, j + 1)); Blank(i, j + 1); i = j + 1; continue;
            }
            if (c == '\'')
            {
                var j = i + 1; j += j < n && s[j] == '\\' ? 2 : 1;
                if (j < n && s[j] == '\'') { Blank(i, j + 1); i = j + 1; continue; }
                throw new FormatException("a character literal Studio cannot read");
            }
            if (c == '@' && i + 1 < n && (char.IsLetter(s[i + 1]) || s[i + 1] == '@')) throw new FormatException("an @ text block");
            i++;
        }
        return new string(m);
    }

    static bool Escapes(string inner, out string value)
    {
        var b = new StringBuilder();
        for (var i = 0; i < inner.Length; i++)
        {
            if (inner[i] != '\\') { b.Append(inner[i]); continue; }
            if (++i >= inner.Length) { value = ""; return false; }
            switch (inner[i])
            {
                case 'n': b.Append('\n'); break;
                case 't': b.Append('\t'); break;
                case '"': b.Append('"'); break;
                case '\\': b.Append('\\'); break;
                case '\'': b.Append('\''); break;
                default: value = ""; return false;      // an escape Studio would not write back the same way
            }
        }
        value = b.ToString(); return true;
    }

    /// <summary>Literal string text between a and b: one or more string literals, joined by nothing or +.</summary>
    static bool Literal(string s, string masked, List<(int Start, int End)> strings, int a, int b, out string value)
    {
        value = "";
        for (var k = a; k < b; k++) if (!char.IsWhiteSpace(masked[k]) && masked[k] != '+') return false;
        var parts = strings.Where(t => t.Start >= a && t.End <= b).ToList();
        if (parts.Count == 0 || strings.Any(t => t.Start < b && t.End > a && !(t.Start >= a && t.End <= b))) return false;
        var sb = new StringBuilder();
        foreach (var (st, en) in parts) { if (!Escapes(s[(st + 1)..(en - 1)], out var v)) return false; sb.Append(v); }
        value = sb.ToString(); return true;
    }

    static int Match(string masked, int open, char o, char c)
    {
        var d = 0;
        for (var i = open; i < masked.Length; i++) { if (masked[i] == o) d++; else if (masked[i] == c && --d == 0) return i; }
        return -1;
    }

    static int PrevCode(string masked, int i) { while (--i >= 0 && char.IsWhiteSpace(masked[i])) { } return i; }
    static int NextCode(string masked, int i) { while (i < masked.Length && char.IsWhiteSpace(masked[i])) i++; return i; }
    static List<int> Idents(string masked, string name) =>
        Regex.Matches(masked, $@"(?<![\w$]){Regex.Escape(name)}(?![\w$])").Select(x => x.Index).ToList();

    // ------------------------------------------------------------------ analysis
    static readonly object CacheLock = new();
    static readonly Dictionary<string, PreservedAnalysis> Cache = new(StringComparer.Ordinal);

    /// <summary>Cached: the same source always gives the same analysis.</summary>
    public static PreservedAnalysis Analyze(string source)
    {
        lock (CacheLock) { if (Cache.TryGetValue(source, out var hit)) return hit; }
        var a = AnalyzeNow(source);
        lock (CacheLock) { if (Cache.Count > 256) Cache.Clear(); Cache[source] = a; }
        return a;
    }

    static PreservedAnalysis AnalyzeNow(string s)
    {
        if (s.StartsWith(SandboxRules.MarkerPrefix, StringComparison.Ordinal)) return new() { Fatal = "it already carries a Studio marker" };
        if (s.Contains('\0')) return new() { Fatal = "it contains a NUL character" };
        var strings = new List<(int, int)>(); var pre = new List<(int Start, int End)>();
        string masked;
        try { masked = Mask(s, strings, pre); }
        catch (FormatException e) { return new() { Fatal = "Studio cannot read it safely (" + e.Message + ")" }; }
        if (!InheritRoom.IsMatch(masked) && !InheritRoomPath.Matches(s).Any(x => masked[x.Index] == 'i'))
            return new() { Fatal = "it does not inherit ROOM" };
        // top-level functions
        var depth = new int[masked.Length + 1]; var paren = new int[masked.Length + 1];
        for (int i = 0, d = 0, p = 0; i < masked.Length; i++)
        {
            depth[i] = d; paren[i] = p;
            if (masked[i] == '{') d++; else if (masked[i] == '}') d--; else if (masked[i] == '(') p++; else if (masked[i] == ')') p--;
            depth[i + 1] = d; paren[i + 1] = p;
        }
        if (depth[masked.Length] != 0 || paren[masked.Length] != 0) return new() { Fatal = "its braces or parentheses do not balance" };
        var fns = new List<(string Name, int Open, int Close)>();
        foreach (Match fm in FnHead.Matches(masked))
        {
            if (depth[fm.Index] != 0) continue;
            var open = fm.Index + fm.Length - 1; var close = Match(masked, open, '{', '}');
            if (close < 0) return new() { Fatal = "a function body does not close" };
            fns.Add((fm.Groups["name"].Value, open, close));
        }
        var creates = fns.Where(f => f.Name == "create").ToList();
        if (creates.Count != 1) return new() { Fatal = creates.Count == 0 ? "it has no create()" : "it has more than one create()" };
        var (_, cOpen, cClose) = creates[0];
        var a = new PreservedAnalysis();

        string? Call(string name, out SourceSpan? span, out (int A, int B) arg)
        {
            span = null; arg = (0, 0);
            if (pre.Any(p => s[p.Start..p.End].Contains(name, StringComparison.Ordinal))) return $"{name}() is used in a #define";
            var at = Idents(masked, name);
            if (at.Count == 0) return $"there is no {name}() call";
            if (at.Count > 1) return $"{name} appears {at.Count} times";
            var x = at[0];
            if (x <= cOpen || x >= cClose) return $"{name}() is not called directly in create()";
            if (depth[x] != depth[cOpen + 1] || paren[x] != paren[cOpen + 1]) return $"{name}() is inside a block or expression in create()";
            var pc = PrevCode(masked, x);
            if (pc < 0 || (masked[pc] != ';' && masked[pc] != '{' && masked[pc] != '}')) return $"{name}() is conditional or part of an expression";
            var po = NextCode(masked, x + name.Length);
            if (po >= masked.Length || masked[po] != '(') return $"{name} is not a call";
            var pcl = Match(masked, po, '(', ')');
            var semi = NextCode(masked, pcl + 1);
            if (pcl < 0 || semi >= masked.Length || masked[semi] != ';') return $"{name}() is not a whole statement";
            var ls = s.LastIndexOf('\n', x) + 1; var ind = new string(s[ls..x].TakeWhile(ch => ch == ' ' || ch == '\t').ToArray());
            span = new SourceSpan(x, pcl + 1, ind); arg = (po + 1, pcl);
            return null;
        }

        a.ShortLock = Call("set_short", out var ss, out var sa);
        if (a.ShortLock == null) { if (Literal(s, masked, strings, sa.A, sa.B, out var v)) { a.Short = v; a.ShortSpan = ss; } else a.ShortLock = "set_short() is not plain literal text"; }
        a.LongLock = Call("set_long", out var ls2, out var la);
        if (a.LongLock == null) { if (Literal(s, masked, strings, la.A, la.B, out var v)) { a.Long = v; a.LongSpan = ls2; } else a.LongLock = "set_long() is not plain literal text"; }

        var other = ExitFunctions.FirstOrDefault(f => Idents(masked, f).Count > 0);
        a.ExitsLock = Call("set_exits", out var es, out var ea);
        if (a.ExitsLock == null)
        {
            var why = ParseExits(s, masked, strings, ea.A, ea.B, a.Exits);
            if (why != null) { a.ExitsLock = why; a.Exits.Clear(); } else a.ExitsSpan = es;
        }
        if (a.ExitsLock == null && other != null) a.ExitsLock = $"exits are also changed by {other}()";
        if (a.ExitsLock == null)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var e in a.Exits)
            {
                if (!SandboxRules.ValidExitName(e.Direction)) { a.ExitsLock = $"the exit name '{e.Direction}' is not one Studio can write"; break; }
                if (!SandboxRules.ValidDestination(e.Destination)) { a.ExitsLock = $"the exit '{e.Direction}' leads to '{e.Destination}', not an object path Studio can write"; break; }
                if (!seen.Add(e.Direction)) { a.ExitsLock = $"the exit '{e.Direction}' is listed twice"; break; }
            }
        }

        // 1.4.0 (E2): where a missing call may go, then items and the three senses
        if (a.LongSpan != null)
        {
            var semi = NextCode(masked, a.LongSpan.End);
            if (semi < masked.Length && masked[semi] == ';') { a.InsertAt = semi + 1; a.InsertIndent = a.LongSpan.Indent; }
        }
        string? Absent(string fn, string? why) => why == $"there is no {fn}() call" ? (a.InsertAt == null ? $"there is no {fn}() call and set_long() is not a plain call Studio can add a line after" : null) : why;
        {
            var part = new Part();
            var why = Call("set_items", out var isp, out var ia);
            var addRm = new[] { "add_item", "remove_item" }.FirstOrDefault(f => Idents(masked, f).Count > 0);
            if (why == null)
            {
                var items = new List<RoomDetail>();
                var bad = ParseItems(s, masked, strings, ia.A, ia.B, items);
                if (bad != null) part.Lock = bad; else { part.Span = isp; a.Items = items; }
            }
            else part.Lock = Absent("set_items", why);
            if (part.Lock == null && addRm != null) { part.Lock = $"items are also changed by {addRm}()"; part.Span = null; a.Items = []; }
            if (part.Lock == null)
            {
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var it in a.Items)
                {
                    if (it.Names.Count == 0 || it.Names.Any(n => !SandboxRules.ValidItemName(n) || !names.Add(n))) { part.Lock = "an item name is one Studio cannot write (or is used twice)"; break; }
                    if (it.Description.Any(ch => (ch < 0x20 && ch != '\n' && ch != '\t') || ch == 0x7f || ch > 127)) { part.Lock = "an item text has characters Studio cannot write"; break; }
                }
                if (part.Lock != null) { part.Span = null; a.Items = []; }
            }
            a.Parts["items"] = part;
        }
        foreach (var (field, fn) in SenseFns)
        {
            var part = new Part();
            var why = Call(fn, out var sp, out var sa2);
            if (why == null)
            {
                var comma = -1;
                for (var k = sa2.A; k < sa2.B; k++) if (masked[k] == ',' && paren[k] == paren[sa2.A] && depth[k] == depth[sa2.A]) { comma = k; break; }
                if (comma < 0 || !Literal(s, masked, strings, sa2.A, comma, out var key) || !Literal(s, masked, strings, comma + 1, sa2.B, out var val))
                    part.Lock = $"{fn}() is not a plain (\"name\", \"text\") call";
                else if (key != "default") part.Lock = $"{fn}() sets \"{key}\", not the default text";
                else { part.Value = val; part.Span = sp; }
            }
            else part.Lock = why.StartsWith($"{fn} appears") ? $"{fn}() is called more than once (several {field} entries)" : Absent(fn, why);
            a.Parts[field] = part;
        }

        // what is kept exactly as written
        foreach (var f in fns.Where(f => f.Name != "create"))
        {
            var body = masked[(f.Open + 1)..f.Close];
            var clones = Idents(body, "clone_object").Count;
            a.Kept.Add($"{f.Name}()" + (clones > 0 ? $" ({clones} clone_object call(s))" : ""));
        }
        var createBody = masked[(cOpen + 1)..cClose];
        var calls = Regex.Matches(createBody, @"(?<![\w$>.])(?<n>[A-Za-z_]\w*)\s*\(").Select(x => x.Groups["n"].Value)
            .Where(x => x is not ("set_short" or "set_long" or "set_exits" or "create" or "if" or "while" or "for" or "switch" or "return"))
            .Where(x => !(x == "set_items" && a.Parts["items"].Lock == null) && !SenseFns.Any(f => f.Fn == x && a.Parts[f.Field].Lock == null)).Distinct().ToList();
        if (calls.Count > 0) a.Kept.Add("in create(): " + string.Join(", ", calls.Select(x => x + "()")));
        foreach (var p in pre) a.Kept.Add(s[p.Start..p.End].Split('\n')[0].Trim());
        return a;
    }

    static string? ParseExits(string s, string masked, List<(int Start, int End)> strings, int a, int b, List<SandboxExit> into)
    {
        var o = NextCode(masked, a);
        if (o + 1 >= b || masked[o] != '(' || masked[o + 1] != '[') return "set_exits() is not a literal mapping";
        var c = PrevCode(masked, b);
        if (c < o + 2 || masked[c] != ')' || masked[c - 1] != ']') return "set_exits() is not a literal mapping";
        var toks = new List<(char Kind, string Text)>();
        var i = o + 2;
        while (i < c - 1)
        {
            var ch = masked[i];
            if (char.IsWhiteSpace(ch))
            {
                var str = strings.FirstOrDefault(t => t.Start == i);
                if (str != default)
                {
                    if (!Escapes(s[(str.Start + 1)..(str.End - 1)], out var v)) return "an exit uses an escape Studio cannot write back";
                    if (toks.Count > 0 && toks[^1].Kind == 'S') toks[^1] = ('S', toks[^1].Text + v); else toks.Add(('S', v));
                    i = str.End; continue;
                }
                i++; continue;
            }
            if (ch == '+') { i++; continue; }
            if (ch == ':' || ch == ',') { toks.Add((ch, "")); i++; continue; }
            return "set_exits() uses code Studio cannot write (a macro, variable, function or callback)";
        }
        for (var k = 0; k < toks.Count;)
        {
            if (k + 2 >= toks.Count || toks[k].Kind != 'S' || toks[k + 1].Kind != ':' || toks[k + 2].Kind != 'S') return "set_exits() is not a list of \"direction\" : \"path\" pairs";
            into.Add(new SandboxExit { Direction = toks[k].Text, Destination = toks[k + 2].Text });
            k += 3;
            if (k < toks.Count) { if (toks[k].Kind != ',') return "set_exits() is not a list of \"direction\" : \"path\" pairs"; k++; }
        }
        return null;
    }

    /// <summary>1.4.0: set_items(([ "name" : "text", ({ "a", "b" }) : "text" ])) with literal strings only.</summary>
    static string? ParseItems(string s, string masked, List<(int Start, int End)> strings, int a, int b, List<RoomDetail> into)
    {
        var o = NextCode(masked, a);
        if (o + 1 >= b || masked[o] != '(' || masked[o + 1] != '[') return "set_items() is not a literal mapping";
        var c = PrevCode(masked, b);
        if (c < o + 2 || masked[c] != ')' || masked[c - 1] != ']') return "set_items() is not a literal mapping";
        var toks = new List<(char Kind, string Text)>();
        var i = o + 2;
        while (i < c - 1)
        {
            var ch = masked[i];
            if (char.IsWhiteSpace(ch))
            {
                var str = strings.FirstOrDefault(t => t.Start == i);
                if (str != default)
                {
                    if (!Escapes(s[(str.Start + 1)..(str.End - 1)], out var v)) return "an item uses an escape Studio cannot write back";
                    if (toks.Count > 0 && toks[^1].Kind == 'S') toks[^1] = ('S', toks[^1].Text + v); else toks.Add(('S', v));
                    i = str.End; continue;
                }
                i++; continue;
            }
            if (ch == '(' && i + 1 < c && masked[i + 1] == '{') { toks.Add(('[', "")); i += 2; continue; }
            if (ch == '}' && i + 1 < c && masked[i + 1] == ')') { toks.Add((']', "")); i += 2; continue; }
            if (ch == '+') { i++; continue; }
            if (ch == ':' || ch == ',') { toks.Add((ch, "")); i++; continue; }
            return "set_items() uses code Studio cannot write (a macro, variable or function)";
        }
        var k = 0;
        while (k < toks.Count)
        {
            var names = new List<string>();
            if (toks[k].Kind == 'S') { names.Add(toks[k].Text); k++; }
            else if (toks[k].Kind == '[')
            {
                k++;
                while (k < toks.Count && toks[k].Kind == 'S') { names.Add(toks[k].Text); k++; if (k < toks.Count && toks[k].Kind == ',') k++; }
                if (k >= toks.Count || toks[k].Kind != ']' || names.Count == 0) return "set_items() has a name list Studio cannot read";
                k++;
            }
            else return "set_items() is not a list of name : text pairs";
            if (k + 1 >= toks.Count || toks[k].Kind != ':' || toks[k + 1].Kind != 'S') return "set_items() is not a list of name : text pairs (an item value is not plain text)";
            into.Add(new RoomDetail { Names = names, Description = toks[k + 1].Text });
            k += 2;
            if (k < toks.Count) { if (toks[k].Kind != ',') return "set_items() is not a list of name : text pairs"; k++; }
        }
        return null;
    }

    static bool SameItems(IReadOnlyList<RoomDetail> x, IReadOnlyList<RoomDetail> y) =>
        x.Count == y.Count && x.Zip(y).All(p => p.First.Names.SequenceEqual(p.Second.Names) && N(p.First.Description) == N(p.Second.Description));

    /// <summary>The E2 values the author asks for. A copy saved by an older client (PreservedVersion &lt; 2) carries none
    /// of them: they are taken from the source, i.e. unchanged; never read as "removed".</summary>
    static (List<RoomDetail> Items, Dictionary<string, string> Senses) Wanted(SandboxRoom r, PreservedAnalysis a)
    {
        if (r.PreservedVersion < 2) return (a.Items, SenseFns.ToDictionary(f => f.Field, f => a.Parts[f.Field].Value));
        return (r.Items, new Dictionary<string, string> { ["smell"] = N(r.Smell ?? ""), ["listen"] = N(r.Listen ?? ""), ["search"] = N(r.Search ?? "") });
    }

    /// <summary>1.4.0: fill a copy's items and senses from its source (drafts of older clients, and new copies).</summary>
    public static void Upgrade(SandboxRoom r)
    {
        if (r.Preserved == null || r.PreservedVersion >= 2) return;
        var a = Analyze(r.Preserved.Source);
        if (a.Fatal != null) return;
        r.Items = a.Items.Select(i => new RoomDetail { Names = i.Names.ToList(), Description = i.Description }).ToList();
        r.Smell = a.Parts["smell"].Value; r.Listen = a.Parts["listen"].Value; r.Search = a.Parts["search"].Value;
        r.PreservedVersion = 2;
    }

    // ------------------------------------------------------------------ editing rules
    static string N(string v) => v.Replace("\r\n", "\n").Replace('\r', '\n');
    public static bool SameExits(IReadOnlyList<SandboxExit> x, IReadOnlyList<SandboxExit> y) =>
        x.Count == y.Count && x.Zip(y).All(p => p.First.Direction == p.Second.Direction && p.First.Destination == p.Second.Destination);

    /// <summary>Why the author may not edit this field of this room now; null when they may.
    /// Fields: short, long, exits, items, props.</summary>
    public static string? Lock(SandboxRoom r, string field)
    {
        if (r.ReadOnly) return r.ReadOnlyReason == "" ? "read-only" : r.ReadOnlyReason;
        if (r.Preserved == null) return null;
        var a = Analyze(r.Preserved.Source);
        if (a.Fatal != null) return "This copy cannot be edited: " + a.Fatal + ".";
        if (field.StartsWith("item", StringComparison.Ordinal)) field = "items";       // item0names, item2desc ...
        return field switch
        {
            "short" => a.ShortLock == null ? null : $"Kept as written: {a.ShortLock}.",
            "long" => a.LongLock == null ? null : $"Kept as written: {a.LongLock}.",
            "exits" => a.ExitsLock == null ? null : $"Kept as written: {a.ExitsLock}.",
            "items" or "smell" or "listen" or "search" => a.Parts[field].Lock == null ? null : $"Kept as written: {a.Parts[field].Lock}.",
            _ => ItemsPropsLock,
        };
    }

    /// <summary>Everything that keeps this copied room from being written, in words. Empty when it can be.</summary>
    public static List<string> Problems(string area, SandboxRoom r, string root)
    {
        var p = new List<string>();
        var a = Analyze(r.Preserved!.Source);
        if (a.Fatal != null) { p.Add($"{r.Id}: this copy cannot be written: {a.Fatal}."); return p; }
        if (!SandboxRules.ValidId(r.Id)) p.Add($"Room ID '{r.Id}': use 1 to 41 lowercase letters, digits or _, starting with a letter.");
        if (!SandboxRules.ValidDestination(r.Preserved.Origin)) p.Add($"{r.Id}: the origin path is not an object path.");
        if (!Regex.IsMatch(r.Preserved.OriginHash, "^[0-9a-f]{64}$")) p.Add($"{r.Id}: the origin hash is missing.");
        p.AddRange(CastleRules.Problems(r));
        if (r.Light != 2 || r.Indoors || r.NoAttack || r.NoMagic || r.NoTeleport)
            p.Add($"{r.Id}: {ItemsPropsLock} The changed properties would not be written, so the export is refused.");
        var (wi, ws) = Wanted(r, a);
        if (!SameItems(wi, a.Items))
        {
            if (a.Parts["items"].Lock != null) p.Add($"{r.Id}: the examinable items cannot be changed: {a.Parts["items"].Lock}.");
            else
            {
                var probe = new SandboxRoom { Id = r.Id, Short = "x", Long = "x", Items = wi };
                p.AddRange(SandboxRules.Problems(area, probe, root).Where(x => x.Contains("item")));
            }
        }
        foreach (var (field, fn) in SenseFns)
        {
            var part = a.Parts[field]; var want = ws[field];
            if (want == part.Value) continue;
            if (part.Lock != null) p.Add($"{r.Id}: the {field} text cannot be changed: {part.Lock}.");
            else if (want == "" && part.Span != null) p.Add($"{r.Id}: the {field} text cannot be emptied: Studio never removes code from a copied room. Change the text instead.");
            else if (want.Length > 2000 || Bad(want)) p.Add($"{r.Id}: the {field} text must be 1 to 2000 plain ASCII characters.");
        }
        static bool Bad(string t) => t.Any(ch => (ch < 0x20 && ch != '\n' && ch != '\t') || ch == 0x7f || ch > 127);
        if (N(r.Short) != a.Short)
        {
            if (a.ShortLock != null) p.Add($"{r.Id}: the short description cannot be changed: {a.ShortLock}.");
            else if (string.IsNullOrWhiteSpace(r.Short) || r.Short.Length > 120 || N(r.Short).Contains('\n') || Bad(r.Short)) p.Add($"{r.Id}: the short description must be one line of 1 to 120 plain ASCII characters.");
        }
        if (N(r.Long) != a.Long)
        {
            if (a.LongLock != null) p.Add($"{r.Id}: the long description cannot be changed: {a.LongLock}.");
            else if (string.IsNullOrWhiteSpace(r.Long) || r.Long.Length > 4000 || Bad(r.Long)) p.Add($"{r.Id}: the long description must be 1 to 4000 plain ASCII characters.");
        }
        if (!SameExits(r.Exits, a.Exits))
        {
            if (a.ExitsLock != null) p.Add($"{r.Id}: the exits cannot be changed: {a.ExitsLock}.");
            else
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var e in r.Exits)
                {
                    if (!SandboxRules.ValidExitName(e.Direction)) p.Add($"{r.Id}: exit name '{e.Direction}' is not allowed (standard directions, or one lowercase word).");
                    else if (!seen.Add(e.Direction)) p.Add($"{r.Id}: two exits named '{e.Direction}'.");
                    if (!SandboxRules.ValidDestination(e.Destination)) p.Add($"{r.Id}: exit '{e.Direction}' destination '{e.Destination}' is not a mudlib object path such as /{root}/{area}/hall.");
                }
            }
        }
        return p;
    }

    // ------------------------------------------------------------------ writing
    static string LongCall(string value, string ind)
    {
        var pieces = new List<string>();
        var lines = value.Split('\n');
        for (var i = 0; i < lines.Length; i++) { var piece = i < lines.Length - 1 ? lines[i] + "\n" : lines[i]; if (piece.Length > 0) pieces.Add(piece); }
        if (pieces.Count <= 1) return "set_long(\"" + SandboxRules.Escape(value) + "\")";
        return "set_long(\n" + string.Join("\n", pieces.Select(x => ind + "    \"" + SandboxRules.Escape(x) + "\"")) + ")";
    }

    static string ItemsCall(IReadOnlyList<RoomDetail> items, string ind) => items.Count == 0 ? "set_items( ([ ]) )" :
        "set_items( ([\n" + string.Join(",\n", items.Select(it =>
            ind + "    " + (it.Names.Count == 1 ? $"\"{SandboxRules.Escape(it.Names[0])}\"" : "({ " + string.Join(", ", it.Names.Select(n => $"\"{SandboxRules.Escape(n)}\"")) + " })") +
            " : \"" + SandboxRules.Escape(N(it.Description)) + "\"")) + $"\n{ind}]) )";

    static string ExitsCall(IReadOnlyList<SandboxExit> exits, string ind) => exits.Count == 0 ? "set_exits( ([ ]) )" :
        "set_exits( ([\n" + string.Join(",\n", exits.Select(e => $"{ind}    \"{SandboxRules.Escape(e.Direction)}\" : \"{SandboxRules.Escape(e.Destination)}\"")) + $"\n{ind}]) )";

    /// <summary>The body of the copy with only the changed calls rewritten. Unchanged fields leave the source
    /// byte for byte; the result is analysed again and must read back exactly what was asked.</summary>
    public static string Body(SandboxRoom r)
    {
        var src = r.Preserved!.Source; var a = Analyze(src);
        if (a.Fatal != null) throw new InvalidOperationException($"{r.Id}: {a.Fatal}.");
        var reps = new List<(int Start, int End, string Text)>();
        if (N(r.Short) != a.Short && a.ShortLock != null || N(r.Long) != a.Long && a.LongLock != null || !SameExits(r.Exits, a.Exits) && a.ExitsLock != null)
            throw new InvalidOperationException($"{r.Id}: a locked field was changed; nothing was generated.");
        if (N(r.Short) != a.Short) reps.Add((a.ShortSpan!.Start, a.ShortSpan.End, "set_short(\"" + SandboxRules.Escape(N(r.Short)) + "\")"));
        if (N(r.Long) != a.Long) reps.Add((a.LongSpan!.Start, a.LongSpan.End, LongCall(N(r.Long), a.LongSpan.Indent)));
        if (!SameExits(r.Exits, a.Exits)) reps.Add((a.ExitsSpan!.Start, a.ExitsSpan.End, ExitsCall(r.Exits, a.ExitsSpan.Indent)));
        var (wi, ws) = Wanted(r, a);
        var inserts = new List<string>();
        if (!SameItems(wi, a.Items))
        {
            var part = a.Parts["items"];
            if (part.Lock != null) throw new InvalidOperationException($"{r.Id}: a locked field was changed; nothing was generated.");
            if (part.Span != null) reps.Add((part.Span.Start, part.Span.End, ItemsCall(wi, part.Span.Indent)));
            else inserts.Add(ItemsCall(wi, a.InsertIndent) + ";");
        }
        foreach (var (field, fn) in SenseFns)
        {
            var part = a.Parts[field]; var want = ws[field];
            if (want == part.Value) continue;
            if (part.Lock != null || want == "" && part.Span != null) throw new InvalidOperationException($"{r.Id}: a locked field was changed; nothing was generated.");
            var call = $"{fn}(\"default\", \"{SandboxRules.Escape(want)}\")";
            if (part.Span != null) reps.Add((part.Span.Start, part.Span.End, call)); else inserts.Add(call + ";");
        }
        if (inserts.Count > 0)
        {
            if (a.InsertAt == null) throw new InvalidOperationException($"{r.Id}: there is no safe place for a new call; nothing was generated.");
            reps.Add((a.InsertAt.Value, a.InsertAt.Value, string.Concat(inserts.Select(x => "\n" + a.InsertIndent + x))));
        }
        var body = src;
        foreach (var (st, en, t) in reps.OrderByDescending(x => x.Start)) body = body[..st] + t + body[en..];
        if (reps.Count == 0) return body;
        var b = Analyze(body);
        if (b.Fatal != null || b.Short != N(r.Short) && a.ShortLock == null || b.Long != N(r.Long) && a.LongLock == null ||
            a.ExitsLock == null && !SameExits(b.Exits, r.Exits) || !SameItems(b.Items, wi) && a.Parts["items"].Lock == null ||
            SenseFns.Any(f => a.Parts[f.Field].Lock == null && b.Parts[f.Field].Value != ws[f.Field]))
            throw new InvalidOperationException($"{r.Id}: the rewritten source did not read back as written; nothing was generated.");
        return body;
    }

    static string Header(string area, string id, string hash, string root, PreservedSource p) =>
        $"{SandboxRules.MarkerPrefix} Edit it in AetherMUD Studio; a hand edit makes Studio\n" +
        $"   open it read-only. studio-room: {SandboxRules.ObjectPath(area, id, root)} studio-hash: {hash}\n" +
        $"   {KindTag} studio-origin: {p.Origin} origin-sha256: {p.OriginHash}\n" +
        "   Copied from a hand-written room: Studio rewrites only set_short, set_long and set_exits;\n" +   // kept byte-identical since 1.2.0 so existing exports stay unchanged (E2 fields are listed in the README)
        "   all other code is kept exactly as written. */\n";

    public static string Generate(string area, SandboxRoom r, string root)
    {
        if (!SandboxRules.ValidRoot(root)) throw new InvalidOperationException($"Refused: '{root}' is not an approved Studio root.");
        var problems = Problems(area, r, root);
        if (problems.Count > 0) throw new InvalidOperationException(string.Join(" ", problems));
        var body = Body(r);
        return Header(area, r.Id, SandboxRules.Sha(body), root, r.Preserved!) + body;
    }

    /// <summary>True for a Studio file written from a copied room (whatever its hash says).</summary>
    public static bool IsPreservedFile(string text)
    {
        if (!text.StartsWith(SandboxRules.MarkerPrefix, StringComparison.Ordinal)) return false;
        var end = text.IndexOf("*/\n", StringComparison.Ordinal);
        return end > 0 && text[..end].Contains(KindTag, StringComparison.Ordinal);
    }

    /// <summary>Reads back an intact Studio file written from a copied room: the body becomes the copy's source.</summary>
    public static SandboxRoom Read(string text, string id)
    {
        var end = text.IndexOf("*/\n", StringComparison.Ordinal);
        var head = text[..end]; var body = text[(end + 3)..];
        var m = Regex.Match(head, @"studio-origin: (\S+) origin-sha256: ([0-9a-f]{64})");
        return FromSource(id, body, m.Success ? m.Groups[1].Value : "", m.Success ? m.Groups[2].Value : "");
    }

    /// <summary>A room for a copy of this source. A source Studio cannot read safely is read-only, with why.</summary>
    public static SandboxRoom FromSource(string id, string source, string origin, string originHash)
    {
        var a = Analyze(source);
        if (a.Fatal != null)
        {
            var doc = LpcRoomParser.ParseText(origin == "" ? id : origin, source);
            return new SandboxRoom { Id = id, Short = doc.ShortDescription, Long = doc.LongDescription, ReadOnly = true, State = "read-only",
                ReadOnlyReason = "Not copied for editing: " + a.Fatal + ". The original is unchanged." };
        }
        var room = new SandboxRoom
        {
            Id = id, Short = a.Short, Long = a.Long, Exits = a.Exits.Select(e => new SandboxExit { Direction = e.Direction, Destination = e.Destination }).ToList(),
            Preserved = new PreservedSource { Origin = origin, OriginHash = originHash, Source = source },
        };
        Upgrade(room);
        return room;
    }
}
