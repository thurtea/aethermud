namespace AetherMUDStudio.Core;

public sealed class RoomValidator(StudioWorkspace workspace)
{
    /// <summary>Object paths (no .c) that count as existing although they are not in the lib yet,
    /// e.g. new rooms staged in the same batch.</summary>
    public IReadOnlySet<string> ExtraObjects { get; init; } = new HashSet<string>(StringComparer.Ordinal);

    static readonly HashSet<string> Directions = new(StringComparer.Ordinal)
    {
        "north", "south", "east", "west", "up", "down", "out",
        "northeast", "northwest", "southeast", "southwest",
    };

    public ValidationResult Validate(RoomDocument room, string? generated = null)
    {
        var messages = new List<ValidationMessage>();
        if (room.State == ParseState.NotSupportedYet)
            messages.Add(Error("PARSE_UNSUPPORTED", "The room uses an unsupported object structure and cannot be generated."));
        if (string.IsNullOrWhiteSpace(room.ShortDescription))
            messages.Add(Error("SHORT_REQUIRED", "set_short() must contain a non-empty literal description."));
        if (string.IsNullOrWhiteSpace(room.LongDescription))
            messages.Add(Error("LONG_REQUIRED", "set_long() must contain a non-empty literal description."));

        var exitNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var exit in room.Exits)
        {
            if (!exitNames.Add(exit.Direction))
                messages.Add(Error("EXIT_DUPLICATE", $"Exit '{exit.Direction}' appears more than once."));
            if (string.IsNullOrWhiteSpace(exit.Direction) || exit.Direction.Any(char.IsWhiteSpace))
                messages.Add(Error("EXIT_DIRECTION", $"Exit direction '{exit.Direction}' is invalid."));
            else if (!Directions.Contains(exit.Direction))
                messages.Add(Warning("EXIT_NAMED", $"'{exit.Direction}' is a named exit. It is allowed but should be reviewed."));
            if (!exit.Destination.StartsWith("/", StringComparison.Ordinal))
                messages.Add(Error("EXIT_PATH", $"Exit '{exit.Direction}' must use an absolute LPC object path."));
            else if (!ObjectExists(exit.Destination))
                messages.Add(Error("EXIT_UNRESOLVED", $"Exit '{exit.Direction}' target does not exist in the source lib: {exit.Destination}."));
        }

        foreach (var spawn in room.Spawns)
        {
            if (!ObjectExists(spawn.ObjectPath))
                messages.Add(Warning("SPAWN_UNRESOLVED", $"Spawn source could not be resolved: {spawn.ObjectPath}."));
        }

        if (generated is not null)
        {
            if (!generated.Contains("inherit ROOM;", StringComparison.Ordinal) &&
                !(generated.Contains("\ninherit CASTLE_ROOM;\n", StringComparison.Ordinal) && generated.Contains(CastleRules.Define, StringComparison.Ordinal)))      // 1.5.0 castle rooms
                messages.Add(Error("GENERATED_INHERIT", "Generated LPC no longer inherits ROOM."));
            if (generated.Contains('\0'))
                messages.Add(Error("GENERATED_NUL", "Generated LPC contains a NUL character."));
            if (generated.Any(c => c > 127))
                messages.Add(Error("GENERATED_ASCII", "Generated LPC contains non-ASCII characters."));
        }

        return new ValidationResult(messages);
    }

    bool ObjectExists(string objectPath)
    {
        if (objectPath.Contains("..", StringComparison.Ordinal)) return false;
        if (ExtraObjects.Contains(objectPath.EndsWith(".c", StringComparison.Ordinal) ? objectPath[..^2] : objectPath)) return true;
        var basePath = Path.Combine(workspace.LibRoot, objectPath.TrimStart('/'));
        return File.Exists(basePath) || File.Exists(basePath + ".c");
    }

    static ValidationMessage Error(string code, string text) => new(true, code, text);
    static ValidationMessage Warning(string code, string text) => new(false, code, text);
}
