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

/// <summary>1.8.5: the per-rank command reference the server returns (staff.sh commands, read only). Studio shows only
/// what the server listed: the command folders the game searches for this rank and the tools the game gives it.</summary>
public static class StaffCommandReference
{
    /// <summary>(true, text) for a good answer; (false, the server's reason) otherwise.</summary>
    public static (bool Ok, string Text) Format(string json)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (!r.TryGetProperty("ok", out var ok) || ok.ValueKind != System.Text.Json.JsonValueKind.True)
                return (false, r.TryGetProperty("error", out var e) ? "The server refused: " + e.GetString() : "The server refused.");
            var sb = new System.Text.StringBuilder();
            var tools = r.TryGetProperty("tools", out var t) ? t.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x != "").ToList() : new();
            sb.Append("Tools the game gives this rank: ").Append(tools.Count == 0 ? "none" : string.Join(", ", tools)).Append("\n\n");
            var total = 0;
            foreach (var g in r.GetProperty("groups").EnumerateArray())
            {
                var names = g.GetProperty("commands").EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x != "").ToList();
                total += names.Count;
                sb.Append(g.GetProperty("dir").GetString()).Append(" (").Append(names.Count).Append(")\n  ")
                  .Append(names.Count == 0 ? "(none)" : string.Join(" ", names)).Append("\n\n");
            }
            sb.Append(total).Append(" commands. Source: ").Append(r.TryGetProperty("source", out var s) ? s.GetString() : "the game");
            return (true, sb.ToString());
        }
        catch (Exception ex) { return (false, "Unreadable answer from the server: " + ex.Message); }
    }
}
