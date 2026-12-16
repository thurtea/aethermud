using System.Text;
using System.Text.RegularExpressions;

namespace AetherMUDStudio.Core;

public static partial class LpcRoomParser
{
    [GeneratedRegex(@"inherit\s+(?<inherit>[A-Za-z_][A-Za-z0-9_]*|""(?:\\.|[^""])*"")\s*;", RegexOptions.Multiline)]
    private static partial Regex InheritRx();

    [GeneratedRegex(@"clone_object\s*\(\s*""(?<path>(?:\\.|[^""])*)""\s*\)\s*->\s*move\s*\(\s*this_object\s*\(\s*\)\s*\)", RegexOptions.Multiline)]
    private static partial Regex SpawnRx();

    [GeneratedRegex(@"present\s*\(\s*""(?<id>(?:\\.|[^""])*)""\s*,\s*this_object\s*\(\s*\)\s*\)", RegexOptions.Multiline)]
    private static partial Regex PresentRx();

    [GeneratedRegex(@"^\s*#define\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)\s+""(?<value>(?:\\.|[^""])*)""\s*$", RegexOptions.Multiline)]
    private static partial Regex DefineRx();

    [GeneratedRegex(@"""(?<value>(?:\\.|[^""])*)""", RegexOptions.Multiline)]
    private static partial Regex StringRx();

    [GeneratedRegex(@"""(?<key>(?:\\.|[^""])*)""\s*:\s*""(?<value>(?:\\.|[^""])*)""", RegexOptions.Multiline)]
    private static partial Regex StringMappingRx();

    [GeneratedRegex(@"""(?<key>(?:\\.|[^""])*)""\s*:\s*(?<value>-?\d+|0|1|""(?:\\.|[^""])*"")", RegexOptions.Multiline)]
    private static partial Regex PropertyRx();

    public static RoomDocument Parse(string sourcePath) => Parse(sourcePath, null);

    /// <summary>Parse <paramref name="readPath"/> but record it as <paramref name="logicalPath"/>
    /// (the mudlib path it stands for), e.g. a staged copy of a lib room.</summary>
    public static RoomDocument Parse(string readPath, string? logicalPath) =>
        ParseText(logicalPath ?? readPath, File.ReadAllText(readPath));

    public static RoomDocument ParseText(string logicalPath, string source)
    {
        var inherit = InheritRx().Match(source);
        var room = new RoomDocument
        {
            SourcePath = Path.GetFullPath(logicalPath),
            Source = source,
            Inherit = inherit.Success ? inherit.Groups["inherit"].Value : "",
        };

        if (!inherit.Success || !inherit.Groups["inherit"].Value.EndsWith("ROOM", StringComparison.Ordinal))
        {
            room.State = ParseState.NotSupportedYet;
            room.Notes.Add("Only objects that inherit ROOM are supported by the room editor.");
            return room;
        }

        if (!TryFunctionBody(source, "create", out var createBody))
        {
            room.State = ParseState.NotSupportedYet;
            room.Notes.Add("No create() function was found.");
            return room;
        }

        ParseTextCall(room, createBody, "set_short", value => room.ShortDescription = value);
        ParseTextCall(room, createBody, "set_long", value => room.LongDescription = value);
        ParseExits(room, createBody);
        ParseProperties(room, createBody);
        ParseItems(room, createBody);
        ParseSpawns(room, source);
        DetectCustomBehavior(room, source);

        if (room.ShortDescription.Length == 0 || room.LongDescription.Length == 0)
        {
            room.State = ParseState.ParsedPartially;
            room.Notes.Add("Missing or non-literal set_short()/set_long() value.");
        }

        room.CaptureStructuredBaseline();
        return room;
    }

    public static bool TryFunctionBody(string source, string name, out string body)
    {
        var match = Regex.Match(source, $@"\b(?:void|int|string|mixed)\s+{Regex.Escape(name)}\s*\([^)]*\)\s*\{{");
        if (!match.Success) { body = ""; return false; }
        var open = source.IndexOf('{', match.Index + match.Length - 1);
        var close = Matching(source, open, '{', '}');
        if (close < 0) { body = ""; return false; }
        body = source[(open + 1)..close];
        return true;
    }

    public static IReadOnlyList<(int Start, int End, string Arguments)> Calls(string source, string name)
    {
        var calls = new List<(int, int, string)>();
        for (var index = 0; index < source.Length;)
        {
            var found = source.IndexOf(name, index, StringComparison.Ordinal);
            if (found < 0) break;
            if ((found > 0 && IsIdentifierPart(source[found - 1]))
                || (found + name.Length < source.Length && IsIdentifierPart(source[found + name.Length])))
            {
                index = found + name.Length;
                continue;
            }
            var paren = SkipSpace(source, found + name.Length);
            if (paren >= source.Length || source[paren] != '(') { index = found + name.Length; continue; }
            var close = Matching(source, paren, '(', ')');
            if (close < 0) break;
            var end = SkipSpace(source, close + 1);
            if (end < source.Length && source[end] == ';') end++;
            calls.Add((found, end, source[(paren + 1)..close]));
            index = end;
        }
        return calls;
    }

    static void ParseTextCall(RoomDocument room, string createBody, string name, Action<string> assign)
    {
        var calls = Calls(createBody, name);
        if (calls.Count == 0) return;
        if (calls.Count > 1)
        {
            room.State = ParseState.ParsedPartially;
            room.Notes.Add($"{name}() appears more than once.");
            return;
        }
        if (!TryStringExpression(calls[0].Arguments, out var value))
        {
            room.State = ParseState.ParsedPartially;
            room.Notes.Add($"{name}() is not a literal concatenated string.");
            return;
        }
        assign(value);
    }

    static void ParseExits(RoomDocument room, string createBody)
    {
        var calls = Calls(createBody, "set_exits");
        if (calls.Count == 0) return;
        if (calls.Count > 1)
        {
            room.State = ParseState.ParsedPartially;
            room.Notes.Add("set_exits() appears more than once.");
            return;
        }
        var argument = calls[0].Arguments;
        var opening = argument.IndexOf("([", StringComparison.Ordinal);
        if (opening < 0)
        {
            room.State = ParseState.ParsedPartially;
            room.Notes.Add("set_exits() is not a mapping.");
            return;
        }
        var closing = Matching(argument, opening, '(', ')');
        if (closing < 0 || closing < opening + 3)
        {
            room.State = ParseState.ParsedPartially;
            room.Notes.Add("set_exits() mapping is not balanced.");
            return;
        }

        var mapping = argument[(opening + 2)..(closing - 1)];
        foreach (var entry in SplitTopLevel(mapping, ','))
        {
            var separator = FindTopLevel(entry, ':');
            if (separator < 0 || !TryStringExpression(entry[..separator], out var direction))
            {
                room.State = ParseState.ParsedPartially;
                room.SourcePreserved.Add("Unrecognized set_exits mapping entry: " + entry.Trim());
                continue;
            }
            var value = entry[(separator + 1)..].Trim();
            if (TryStringExpression(value, out var destination))
            {
                room.Exits.Add(new Exit(direction, destination, Source: entry.Trim()));
                continue;
            }
            if (value.StartsWith("({", StringComparison.Ordinal) && value.EndsWith("})", StringComparison.Ordinal))
            {
                var parts = SplitArguments(value[2..^2]);
                if (parts.Count > 0 && TryStringExpression(parts[0], out destination))
                {
                    var pre = parts.Count > 1 ? parts[1].Trim() : null;
                    var post = parts.Count > 2 ? parts[2].Trim() : null;
                    room.Exits.Add(new Exit(direction, destination, ExitKind.CallbackBearing, pre, post, entry.Trim()));
                    continue;
                }
            }
            room.State = ParseState.ParsedPartially;
            room.SourcePreserved.Add($"Non-literal exit '{direction}': {value}");
        }
    }

    static void ParseProperties(RoomDocument room, string createBody)
    {
        foreach (var call in Calls(createBody, "set_property"))
        {
            var arguments = SplitArguments(call.Arguments);
            if (arguments.Count != 2 || !TryStringExpression(arguments[0], out var key))
            {
                room.State = ParseState.ParsedPartially;
                room.Notes.Add("A set_property() call is not a supported literal key/value pair.");
                continue;
            }

            var value = arguments[1].Trim();
            if (TryStringExpression(value, out var stringValue))
                room.Properties[key] = stringValue;
            else if (Regex.IsMatch(value, @"^-?\d+$"))
                room.Properties[key] = value;
            else
            {
                room.State = ParseState.ParsedPartially;
                room.Notes.Add($"Property '{key}' has a non-literal value.");
            }
        }
    }

    static void ParseItems(RoomDocument room, string createBody)
    {
        var calls = Calls(createBody, "set_items");
        if (calls.Count == 0) return;
        if (calls.Count > 1)
        {
            room.State = ParseState.ParsedPartially;
            room.Notes.Add("set_items() appears more than once.");
            return;
        }
        var argument = calls[0].Arguments;
        if (!argument.Contains("([", StringComparison.Ordinal))
        {
            room.State = ParseState.ParsedPartially;
            room.Notes.Add("set_items() is not a mapping.");
            return;
        }
        foreach (Match match in StringMappingRx().Matches(argument))
            room.Items[Unescape(match.Groups["key"].Value)] = Unescape(match.Groups["value"].Value);
    }

    static void ParseSpawns(RoomDocument room, string source)
    {
        var defines = DefineRx().Matches(source).Cast<Match>()
            .ToDictionary(match => match.Groups["name"].Value, match => Unescape(match.Groups["value"].Value), StringComparer.Ordinal);
        if (TryFunctionBody(source, "reset", out var resetBody))
            ParseSpawnsIn(room, resetBody, defines, SpawnPattern.Other);
        if (TryFunctionBody(source, "create", out var createBody))
            ParseSpawnsIn(room, createBody, defines, SpawnPattern.Create);
    }

    static void ParseSpawnsIn(RoomDocument room, string body, IReadOnlyDictionary<string, string> defines, SpawnPattern defaultPattern)
    {
        foreach (var call in Calls(body, "clone_object"))
        {
            if (!TryResolvePath(call.Arguments, defines, out var path))
            {
                room.SourcePreserved.Add("Non-literal clone_object expression: " + call.Arguments.Trim());
                continue;
            }
            var before = body[..call.Start];
            var present = PresentRx().Matches(before).Cast<Match>().LastOrDefault();
            var context = before[Math.Max(0, before.Length - 320)..];
            var pattern = defaultPattern == SpawnPattern.Create ? defaultPattern
                : context.LastIndexOf("while(", StringComparison.Ordinal) >= 0 ? SpawnPattern.ResetLoop
                : present is not null ? SpawnPattern.ResetGuarded
                : context.LastIndexOf("if(", StringComparison.Ordinal) >= 0 ? SpawnPattern.ResetConditional
                : SpawnPattern.Other;
            room.Spawns.Add(new Spawn(path,
                present is null ? null : Unescape(present.Groups["id"].Value), pattern, call.Arguments));
        }
    }

    static bool TryResolvePath(string expression, IReadOnlyDictionary<string, string> defines, out string path)
    {
        expression = expression.Trim();
        if (TryStringExpression(expression, out path)) return true;
        if (defines.TryGetValue(expression, out path!)) return true;
        var parts = expression.Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length < 2) { path = ""; return false; }
        var value = new StringBuilder();
        foreach (var part in parts)
        {
            if (TryStringExpression(part, out var literal)) value.Append(literal);
            else if (defines.TryGetValue(part, out var macro)) value.Append(macro);
            else { path = ""; return false; }
        }
        path = value.ToString();
        return true;
    }

    static void DetectCustomBehavior(RoomDocument room, string source)
    {
        foreach (var call in Calls(source, "add_exit"))
        {
            var arguments = SplitArguments(call.Arguments);
            if (arguments.Count >= 2
                && TryStringExpression(arguments[0], out var direction)
                && TryStringExpression(arguments[1], out var destination))
            {
                room.ExitTransitions.Add(new ExitTransition(ExitTransitionKind.Add, direction, destination, call.Arguments, true));
                room.SourcePreserved.Add($"Dynamic add_exit('{direction}') code is preserved.");
            }
            else
                room.SourcePreserved.Add("Non-literal add_exit(): " + call.Arguments.Trim());
        }
        foreach (var call in Calls(source, "remove_exit"))
        {
            if (TryStringExpression(call.Arguments, out var direction))
            {
                room.ExitTransitions.Add(new ExitTransition(ExitTransitionKind.Remove, direction, null, call.Arguments, true));
                room.SourcePreserved.Add($"Dynamic remove_exit('{direction}') code is preserved.");
            }
            else
                room.SourcePreserved.Add("Non-literal remove_exit(): " + call.Arguments.Trim());
        }
        if (TryFunctionBody(source, "init", out var initBody))
        {
            foreach (var call in Calls(initBody, "add_action"))
            {
                var arguments = SplitArguments(call.Arguments);
                if (arguments.Count >= 2
                    && TryStringExpression(arguments[0], out var handler)
                    && TryStringExpression(arguments[1], out var verb))
                    room.InitActions.Add(new InitAction(verb, handler, call.Arguments));
                else
                    room.SourcePreserved.Add("Non-literal add_action(): " + call.Arguments.Trim());
            }
            if (room.InitActions.Count > 0)
            {
                room.Notes.Add($"Parsed {room.InitActions.Count} init() action binding(s); handler bodies are source-preserved.");
                foreach (var action in room.InitActions)
                    room.SourcePreserved.Add($"init() handler '{action.Handler}' for verb '{action.Verb}' is source-preserved.");
            }
            else
                room.SourcePreserved.Add("Custom init() body without a supported add_action() binding.");
        }
    }

    static List<string> SplitTopLevel(string value, char delimiter)
    {
        var result = new List<string>();
        var start = 0;
        var depth = 0;
        var quote = false;
        for (var index = 0; index < value.Length; index++)
        {
            var current = value[index];
            if (quote)
            {
                if (current == '\\') { index++; continue; }
                if (current == '"') quote = false;
                continue;
            }
            if (current == '"') { quote = true; continue; }
            if (current is '(' or '[' or '{') depth++;
            else if (current is ')' or ']' or '}') depth--;
            else if (current == delimiter && depth == 0)
            {
                result.Add(value[start..index].Trim());
                start = index + 1;
            }
        }
        if (value[start..].Trim().Length > 0) result.Add(value[start..].Trim());
        return result;
    }

    static int FindTopLevel(string value, char target)
    {
        var depth = 0;
        var quote = false;
        for (var index = 0; index < value.Length; index++)
        {
            var current = value[index];
            if (quote)
            {
                if (current == '\\') { index++; continue; }
                if (current == '"') quote = false;
                continue;
            }
            if (current == '"') { quote = true; continue; }
            if (current is '(' or '[' or '{') depth++;
            else if (current is ')' or ']' or '}') depth--;
            else if (current == target && depth == 0) return index;
        }
        return -1;
    }

    public static bool TryStringExpression(string expression, out string value)
    {
        var matches = StringRx().Matches(expression);
        if (matches.Count == 0) { value = ""; return false; }
        var remainder = StringRx().Replace(expression, "");
        if (Regex.Replace(remainder, @"\s+", "").Length > 0) { value = ""; return false; }
        var result = new StringBuilder();
        foreach (Match match in matches) result.Append(Unescape(match.Groups["value"].Value));
        value = result.ToString();
        return true;
    }

    public static List<string> SplitArguments(string value)
    {
        var result = new List<string>();
        var start = 0;
        var depth = 0;
        var quote = false;
        for (var index = 0; index < value.Length; index++)
        {
            var current = value[index];
            if (quote)
            {
                if (current == '\\') { index++; continue; }
                if (current == '"') quote = false;
                continue;
            }
            if (current == '"') { quote = true; continue; }
            if (current is '(' or '[' or '{') depth++;
            else if (current is ')' or ']' or '}') depth--;
            else if (current == ',' && depth == 0)
            {
                result.Add(value[start..index].Trim());
                start = index + 1;
            }
        }
        result.Add(value[start..].Trim());
        return result;
    }

    public static string Unescape(string value)
    {
        var result = new StringBuilder();
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] != '\\' || i + 1 == value.Length) { result.Append(value[i]); continue; }
            i++;
            result.Append(value[i] switch { 'n' => '\n', 't' => '\t', 'r' => '\r', _ => value[i] });
        }
        return result.ToString();
    }

    static int Matching(string source, int open, char opening, char closing)
    {
        var depth = 0;
        var quote = false;
        for (var i = open; i < source.Length; i++)
        {
            if (quote)
            {
                if (source[i] == '\\') { i++; continue; }
                if (source[i] == '"') quote = false;
                continue;
            }
            if (source[i] == '"') { quote = true; continue; }
            if (source[i] == opening) depth++;
            else if (source[i] == closing && --depth == 0) return i;
        }
        return -1;
    }

    static int SkipSpace(string source, int index)
    {
        while (index < source.Length && char.IsWhiteSpace(source[index])) index++;
        return index;
    }

    static bool IsIdentifierPart(char c) => char.IsLetterOrDigit(c) || c == '_';
}
