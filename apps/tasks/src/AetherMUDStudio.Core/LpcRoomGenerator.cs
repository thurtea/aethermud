using System.Text;

namespace AetherMUDStudio.Core;

public static class LpcRoomGenerator
{
    public static string Generate(RoomDocument room)
    {
        if (!room.CanGenerate)
            throw new InvalidOperationException("This room is not safe to generate. Resolve unsupported parsing first.");

        // Only fields that actually changed are rewritten; unchanged calls keep their original
        // source text (macros, callback exits, formatting) byte for byte.
        var replacements = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!StringComparer.Ordinal.Equals(room.ShortDescription, room.OriginalShortDescription))
            replacements["set_short"] = $"set_short({Literal(room.ShortDescription, 8)});";
        if (!StringComparer.Ordinal.Equals(room.LongDescription, room.OriginalLongDescription))
            replacements["set_long"] = $"set_long({Literal(room.LongDescription, 8)});";
        if (!room.Exits.SequenceEqual(room.OriginalExits))
            replacements["set_exits"] = Exits(room.Exits);

        var output = room.Source;
        var spans = new List<(int Start, int End, string Text)>();
        foreach (var (name, replacement) in replacements)
        {
            var calls = LpcRoomParser.Calls(output, name);
            if (calls.Count != 1)
                throw new InvalidOperationException($"Expected exactly one {name}() call in {room.SourcePath}.");
            spans.Add((calls[0].Start, calls[0].End, replacement));
        }

        foreach (var replacement in spans.OrderByDescending(item => item.Start))
            output = output[..replacement.Start] + replacement.Text + output[replacement.End..];
        return output;
    }

    public static string Literal(string value, int indent)
    {
        var prefix = new string(' ', indent);
        var lines = value.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        if (lines.Length == 1) return $"\"{Escape(lines[0])}\"";

        var builder = new StringBuilder("\n");
        for (var index = 0; index < lines.Length; index++)
        {
            builder.Append(prefix).Append('"').Append(Escape(lines[index]));
            if (index < lines.Length - 1) builder.Append(@"\n");
            builder.Append('"');
            if (index < lines.Length - 1) builder.Append('\n');
        }
        builder.Append('\n').Append(new string(' ', Math.Max(0, indent - 4)));
        return builder.ToString();
    }

    public static string Exits(IReadOnlyList<Exit> exits)
    {
        var builder = new StringBuilder("set_exits( ([");
        if (exits.Count == 0) return builder.Append("]) );").ToString();
        builder.Append('\n');
        for (var index = 0; index < exits.Count; index++)
        {
            var exit = exits[index];
            builder.Append("        \"").Append(Escape(exit.Direction)).Append("\" : \"")
                .Append(Escape(exit.Destination)).Append('"');
            if (index < exits.Count - 1) builder.Append(',');
            builder.Append('\n');
        }
        return builder.Append("    ]) );").ToString();
    }

    static string Escape(string value) =>
        value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\t", "\\t").Replace("\n", "\\n");
}
