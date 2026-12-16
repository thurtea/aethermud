namespace AetherMUDStudio.Core;

/// <summary>What the Fedora channel returned after a one-time code was redeemed.
/// Studio displays this and does not decide the rank.</summary>
public sealed class StaffSession
{
    public required string Character { get; init; }
    public required string Position { get; init; }
    public required string Role { get; init; }
    public required IReadOnlyList<string> Domains { get; init; }
    public required IReadOnlyList<string> Operations { get; init; }
    public required string Token { get; init; }

    public bool AllowsCreation => Role is "admin" or "coding";
    public bool Allows(string op) => Operations.Contains(op);

    public string RankLabel => Role switch
    {
        "admin" => "admin wizard",
        "domain" => "domain wizard",
        "coding" => "coding wizard",
        "rp" => "roleplay wizard",
        "apprentice" => "apprentice",
        _ => Role
    };
}
