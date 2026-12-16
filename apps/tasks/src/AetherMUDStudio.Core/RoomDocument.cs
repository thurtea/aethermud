namespace AetherMUDStudio.Core;

public enum ParseState
{
    ParsedSuccessfully,
    ParsedPartially,
    NotSupportedYet,
    FailedValidation,
}

public enum ExitKind
{
    Literal,
    CallbackBearing,
}

public sealed record Exit(
    string Direction,
    string Destination,
    ExitKind Kind = ExitKind.Literal,
    string? PreCallback = null,
    string? PostCallback = null,
    string Source = "");

public enum ExitTransitionKind
{
    Add,
    Remove,
}

public sealed record ExitTransition(
    ExitTransitionKind Kind,
    string? Direction,
    string? Destination,
    string Source,
    bool IsLiteral);

public enum SpawnPattern
{
    ResetGuarded,
    ResetLoop,
    ResetConditional,
    Create,
    Other,
}

public sealed record Spawn(string ObjectPath, string? PresentId, SpawnPattern Pattern, string Source);

public sealed record InitAction(string Verb, string Handler, string Source);

public sealed class RoomDocument
{
    public required string SourcePath { get; init; }
    public required string Source { get; init; }
    public required string Inherit { get; init; }
    public string ShortDescription { get; set; } = "";
    public string LongDescription { get; set; } = "";
    public List<Exit> Exits { get; } = [];
    public List<ExitTransition> ExitTransitions { get; } = [];
    public Dictionary<string, string> Properties { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Items { get; } = new(StringComparer.Ordinal);
    public List<Spawn> Spawns { get; } = [];
    public List<InitAction> InitActions { get; } = [];
    public List<string> SourcePreserved { get; } = [];
    public List<string> Notes { get; } = [];
    public ParseState State { get; set; } = ParseState.ParsedSuccessfully;
    public bool CanGenerate => State is ParseState.ParsedSuccessfully or ParseState.ParsedPartially;
    public string OriginalShortDescription { get; private set; } = "";
    public string OriginalLongDescription { get; private set; } = "";
    public IReadOnlyList<Exit> OriginalExits { get; private set; } = [];
    public bool HasStructuredChanges =>
        !StringComparer.Ordinal.Equals(ShortDescription, OriginalShortDescription)
        || !StringComparer.Ordinal.Equals(LongDescription, OriginalLongDescription)
        || !Exits.SequenceEqual(OriginalExits);

    public void CaptureStructuredBaseline()
    {
        OriginalShortDescription = ShortDescription;
        OriginalLongDescription = LongDescription;
        OriginalExits = Exits.ToList();
    }
}

public sealed record ValidationMessage(bool IsError, string Code, string Text);

public sealed record ValidationResult(IReadOnlyList<ValidationMessage> Messages)
{
    public bool Passed => Messages.All(message => !message.IsError);
}
