using System.Text.RegularExpressions;

namespace AetherMUDStudio.Core;

public enum InspectableKind
{
    Npc,
    Item,
    Unknown,
}

public sealed record DialogueResponse(string Trigger, string Response);

public sealed class LpcObjectInspection
{
    public required string SourcePath { get; init; }
    public required string Inherit { get; init; }
    public required InspectableKind Kind { get; init; }
    public string Name { get; set; } = "";
    public string ShortDescription { get; set; } = "";
    public string LongDescription { get; set; } = "";
    public List<string> Ids { get; } = [];
    public Dictionary<string, string> Fields { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Stats { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Skills { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Properties { get; } = new(StringComparer.Ordinal);
    public List<string> InventoryPaths { get; } = [];
    public List<DialogueResponse> Dialogue { get; } = [];
    public List<InitAction> InitActions { get; } = [];
    public string ResetBehavior { get; set; } = "No reset() function found.";
    public List<string> SourcePreserved { get; } = [];
}

public static class LpcObjectInspector
{
    public static LpcObjectInspection Inspect(string sourcePath)
    {
        var source = File.ReadAllText(sourcePath);
        var inherit = Regex.Match(source, @"inherit\s+(?<inherit>[A-Za-z_][A-Za-z0-9_]*|""(?:\\.|[^""])*"")\s*;");
        var inheritValue = inherit.Success ? inherit.Groups["inherit"].Value : "";
        var inspection = new LpcObjectInspection
        {
            SourcePath = Path.GetFullPath(sourcePath),
            Inherit = inheritValue,
            Kind = Classify(inheritValue),
        };
        if (!LpcRoomParser.TryFunctionBody(source, "create", out var createBody))
        {
            inspection.SourcePreserved.Add("No conventional create() function was found.");
            return inspection;
        }

        inspection.Name = StringCall(createBody, "set_name");
        inspection.ShortDescription = StringCall(createBody, "set_short");
        inspection.LongDescription = StringCall(createBody, "set_long");
        inspection.Ids.AddRange(StringLiterals(FirstCall(createBody, "set_id")));

        ReadFields(inspection, createBody, ["set_level", "set_max_hp", "set_hp", "set_aggressive", "set_moving", "set_gender", "set_race", "set_alignment", "set_body_type", "set_mass", "set_value", "set_wc", "set_ac", "set_type"]);
        ReadKeyValue(inspection.Stats, createBody, "set_stats");
        ReadKeyValue(inspection.Skills, createBody, "set_skills");
        ReadKeyValue(inspection.Properties, createBody, "set_property");
        ReadDialogue(inspection, createBody);
        inspection.InventoryPaths.AddRange(ObjectPaths(createBody).Distinct(StringComparer.Ordinal));

        if (LpcRoomParser.TryFunctionBody(source, "init", out var initBody))
            ReadInitActions(inspection, initBody);
        if (LpcRoomParser.TryFunctionBody(source, "reset", out var resetBody))
            inspection.ResetBehavior = DescribeReset(resetBody);

        foreach (Match method in Regex.Matches(source, @"\b(?:void|int|string|mixed)\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*\("))
        {
            var name = method.Groups["name"].Value;
            if (name is not ("create" or "reset" or "init"))
                inspection.SourcePreserved.Add($"Custom method '{name}()' is source-preserved.");
        }
        return inspection;
    }

    static InspectableKind Classify(string inherit)
    {
        var lower = inherit.ToLowerInvariant();
        if (lower.Contains("npc", StringComparison.Ordinal) || lower.Contains("monster", StringComparison.Ordinal)) return InspectableKind.Npc;
        if (lower.Contains("weapon", StringComparison.Ordinal) || lower.Contains("armour", StringComparison.Ordinal)
            || lower.Contains("armor", StringComparison.Ordinal) || lower.Contains("object", StringComparison.Ordinal)) return InspectableKind.Item;
        return InspectableKind.Unknown;
    }

    static string? FirstCall(string source, string name) =>
        LpcRoomParser.Calls(source, name).Count == 1 ? LpcRoomParser.Calls(source, name)[0].Arguments : null;

    static string StringCall(string source, string name)
    {
        var argument = FirstCall(source, name);
        return argument is not null && LpcRoomParser.TryStringExpression(argument, out var value) ? value : "";
    }

    static void ReadFields(LpcObjectInspection inspection, string source, IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            var call = FirstCall(source, name);
            if (call is not null) inspection.Fields[name[4..]] = call.Trim();
        }
    }

    static void ReadKeyValue(IDictionary<string, string> target, string source, string name)
    {
        foreach (var call in LpcRoomParser.Calls(source, name))
        {
            var arguments = LpcRoomParser.SplitArguments(call.Arguments);
            if (arguments.Count == 2 && LpcRoomParser.TryStringExpression(arguments[0], out var key))
                target[key] = arguments[1].Trim();
        }
    }

    static void ReadDialogue(LpcObjectInspection inspection, string source)
    {
        foreach (var call in LpcRoomParser.Calls(source, "add_response"))
        {
            var arguments = LpcRoomParser.SplitArguments(call.Arguments);
            if (arguments.Count == 2
                && LpcRoomParser.TryStringExpression(arguments[0], out var trigger)
                && LpcRoomParser.TryStringExpression(arguments[1], out var response))
                inspection.Dialogue.Add(new DialogueResponse(trigger, response));
        }
        var fallback = StringCall(source, "set_default_response");
        if (fallback.Length > 0) inspection.Dialogue.Add(new DialogueResponse("default", fallback));
    }

    static void ReadInitActions(LpcObjectInspection inspection, string source)
    {
        foreach (var call in LpcRoomParser.Calls(source, "add_action"))
        {
            var arguments = LpcRoomParser.SplitArguments(call.Arguments);
            if (arguments.Count >= 2
                && LpcRoomParser.TryStringExpression(arguments[0], out var handler)
                && LpcRoomParser.TryStringExpression(arguments[1], out var verb))
                inspection.InitActions.Add(new InitAction(verb, handler, call.Arguments));
            else
                inspection.SourcePreserved.Add("Non-literal init() add_action() call is source-preserved.");
        }
    }

    static string DescribeReset(string body)
    {
        var clones = LpcRoomParser.Calls(body, "clone_object").Count;
        if (clones == 0) return "reset() present, no direct clone_object() calls.";
        if (body.Contains("while(", StringComparison.Ordinal)) return $"reset() loop-spawns {clones} direct object expression(s).";
        if (body.Contains("present(", StringComparison.Ordinal)) return $"reset() uses present() guards around {clones} direct object expression(s).";
        return $"reset() contains {clones} direct object expression(s).";
    }

    static IEnumerable<string> StringLiterals(string? source)
    {
        if (source is null) return [];
        return Regex.Matches(source, @"""(?<value>(?:\\.|[^""])*)""")
            .Select(match => LpcRoomParser.Unescape(match.Groups["value"].Value));
    }

    static IEnumerable<string> ObjectPaths(string source) =>
        StringLiterals(source).Where(value => value.StartsWith("/", StringComparison.Ordinal) && value.Contains('/', StringComparison.Ordinal));
}
