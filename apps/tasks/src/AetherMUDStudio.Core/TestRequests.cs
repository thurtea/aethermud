using System.Text.Json.Nodes;

namespace AetherMUDStudio.Core;

/// <summary>One test request prepared by Claude (runner verb "requests", from runlist.json version 2),
/// with the state the RUNNER computed: ready, waiting (runs after a prerequisite), running, passed,
/// failed, needs_review, blocked or superseded. Studio never decides satisfaction itself.</summary>
public sealed record TestRequest(
    string Id, string Suite, string Title, string Reason, bool Current, string State, string StateDetail, bool RunNow,
    IReadOnlyList<string> Requires, IReadOnlyList<string> WaitingOn, string Prerequisites, string Candidate, string Duration,
    int? EstimateS, string? ActiveRunId, string? SatisfiedByRunId, string SatisfiedHow, string? LatestRunId, string LatestVerdict,
    string Identity, string SupersededBy, JsonNode Raw)
{
    static string S(JsonNode? n, string k) => TestQueue.S(n, k);
    static List<string> L(JsonNode? n) => (n as JsonArray)?.Select(x => x?.ToString() ?? "").Where(x => x != "").ToList() ?? new();

    public static List<TestRequest> ParseAll(string json, out string? error)
    {
        error = null;
        JsonNode? j;
        try { j = JsonNode.Parse(json); } catch (Exception e) { error = "the runner's answer was not JSON: " + e.Message; return new(); }
        if (j is JsonObject o && o["error"] != null) { error = "the runner refused: " + o["error"]; return new(); }
        if (j is not JsonArray arr) { error = "the runner did not return a request list (is the Fedora runner up to date?)"; return new(); }
        var list = new List<TestRequest>();
        foreach (var n in arr)
        {
            if (n is not JsonObject x || S(x, "id") == "" || S(x, "suite") == "") continue;
            list.Add(new TestRequest(S(x, "id"), S(x, "suite"), S(x, "title"), S(x, "reason"), S(x, "current") != "false",
                S(x, "state"), S(x, "state_detail"), S(x, "run_now") == "true", L(x["requires"]), L(x["waiting_on"]),
                S(x, "prerequisites"), S(x, "candidate"), S(x, "duration"),
                int.TryParse(S(x, "estimate_s"), out var e) ? e : null,
                S(x["active_run"], "run_id") is { Length: > 0 } a ? a : null,
                S(x["satisfied_by"], "run_id") is { Length: > 0 } sb ? sb : null, S(x["satisfied_by"], "how"),
                S(x["latest_run"], "run_id") is { Length: > 0 } lr ? lr : null, S(x["latest_run"], "verdict"),
                S(x, "identity"), S(x, "superseded_by"), x));
        }
        return list;
    }

    /// <summary>The state in words, never color alone.</summary>
    public string StateWord => State switch
    {
        "ready" => "READY", "waiting" => "READY AFTER PREREQUISITE", "running" => "RUNNING", "passed" => "PASSED",
        "failed" => "FAILED", "needs_review" => "NEEDS REVIEW", "blocked" => "BLOCKED", "superseded" => "SUPERSEDED",
        _ => State.ToUpperInvariant(),
    };

    public string RunNowText => State switch
    {
        "ready" => "Run now: yes",
        "waiting" => "Run now: yes, after its prerequisite passes",
        "running" => "Run now: already running (Studio attaches to it)",
        "passed" => "Run now: no, already passed on the current code",
        "failed" => "Run now: no, Claude fixes it first",
        "needs_review" => "Run now: no, Claude reviews the last run first",
        "blocked" => "Run now: no, blocked",
        _ => "Run now: no",
    };

    /// <summary>1.0.0 Tasks: short plain name, one sentence on what changed, and whether the request is
    /// in the current owner batch (runlist.json "batch"; older runners: every current request).</summary>
    public string Name => S(Raw, "name") is { Length: > 0 } n ? n : Title;
    public string Summary => S(Raw, "summary") is { Length: > 0 } x ? x : Reason;
    public bool InBatch => Current && S(Raw, "in_batch") != "false";
    /// <summary>"candidate 19/19"-style counts of the latest run on the current code (or the satisfying pass).</summary>
    public string LatestCounts => string.Join(", ", ((Raw["satisfied_by"]?["modes"] ?? Raw["latest_run"]?["modes"]) as JsonArray ?? new JsonArray())
        .Select(m => m?.ToString() ?? "").Where(m => m != ""));

    public string DurationText => EstimateS is { } s ? $"about {Math.Max(1, (s + 30) / 60)} min" : Duration != "" ? Duration : "duration not stated";
    /// <summary>1.5.1: runlist "manual": true. Run All never starts it; Run This still can, after the warning on its card.</summary>
    public bool Manual => S(Raw, "manual") == "true";
    /// <summary>1.5.1: longer than 30 minutes by the runner's estimate.</summary>
    public bool LongRun => (EstimateS ?? 0) > 1800;
}
