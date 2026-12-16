using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AetherMUDStudio.Core;

/// <summary>One file returned by the runner's read-only "artifacts" verb (an explicit allowlist).</summary>
public sealed record ArtifactFile(string Name, long Size, string Sha256, bool TruncatedToTail, int RunnerRedactions, string? Content, string? Omitted);

/// <summary>The allowlisted artifacts of one FINISHED run, exactly as the runner reported them.</summary>
public sealed record RunArtifacts(string RunId, string Suite, JsonNode Report, string Verdict,
                                  IReadOnlyList<ArtifactFile> Files, IReadOnlyList<string> Missing, string Note,
                                  IReadOnlyList<string>? DeclaredModes = null)
{
    static readonly Regex RunIdRe = new(@"^suite-\d{8}-\d{6}-[0-9a-f]{6}$");

    /// <summary>Parses the runner's JSON. Returns null and a reason when it is not a usable answer
    /// (an error object, a running run, or malformed data), so no partial export can look complete.</summary>
    public static RunArtifacts? Parse(string json, out string why)
    {
        why = "";
        JsonNode? j;
        try { j = JsonNode.Parse(json); } catch (Exception e) { why = "the runner's answer was not JSON: " + e.Message; return null; }
        if (j is not JsonObject o) { why = "the runner's answer was not a JSON object"; return null; }
        if (o["error"] is { } err) { why = "the runner refused: " + err; return null; }
        var id = o["run_id"]?.ToString() ?? "";
        if (!RunIdRe.IsMatch(id)) { why = "the runner's answer has no valid run id"; return null; }
        if (o["report"] is not JsonObject rep) { why = "the runner's answer has no report"; return null; }
        if ((rep["status"]?.ToString() ?? "") == "running") { why = $"run {id} is still active"; return null; }
        var files = new List<ArtifactFile>();
        foreach (var f in o["files"] as JsonArray ?? new JsonArray())
        {
            if (f is not JsonObject x) continue;
            files.Add(new ArtifactFile(x["name"]?.ToString() ?? "", long.TryParse(x["size"]?.ToString(), out var sz) ? sz : -1,
                x["sha256"]?.ToString() ?? "", x["truncated_to_tail"]?.GetValue<bool>() ?? false,
                int.TryParse(x["runner_redactions"]?.ToString(), out var rr) ? rr : 0, x["content"]?.ToString(), x["omitted"]?.ToString()));
        }
        var missing = (o["missing"] as JsonArray ?? new JsonArray()).Select(x => x?.ToString() ?? "").Where(x => x != "").ToList();
        var declared = (o["declared_modes"] as JsonArray)?.Select(x => x?.ToString() ?? "").Where(x => x != "").ToList();
        return new RunArtifacts(id, o["suite"]?.ToString() ?? "", rep, o["verdict"]?.ToString() ?? "", files, missing, o["note"]?.ToString() ?? "", declared);
    }
}

/// <summary>Narrow redaction of credentials and personal contact data. Paths, file names, line numbers,
/// assertion text and error messages are evidence and are never touched.</summary>
public static class Redactor
{
    // Same rules and order as tools/testsuite/run_suite.py REDACT_RULES: private paths first, replaced by
    // stable placeholders that keep no user name, account or file name.
    const string P = @"[A-Za-z0-9_.\-/]*", T = @"(?:/[A-Za-z0-9_.\-]+)*";
    static readonly (string Rule, Regex Re, string With)[] Rules =
    {
        ("player save path", new Regex(P + "/secure/save/users" + T + "|" + P + "/save/players" + T), "[player-save-path]"),
        ("mail path", new Regex(P + "/secure/save/(?:postal|mail)" + T), "[mail-path]"),
        ("account save path", new Regex(P + "/secure/save/accounts?" + T), "[account-save-path]"),
        ("other save path", new Regex(P + "/secure/save" + T), "[save-path]"),
        ("ssh path", new Regex(P + @"/\.ssh" + T), "[ssh-path]"),
        ("harness fixture password", new Regex(@"\bfx[0-9a-f]{12}\b"), "<password>"),
        ("private key block", new Regex(@"-----BEGIN [A-Z ]*PRIVATE KEY-----[\s\S]*?-----END [A-Z ]*PRIVATE KEY-----"), "<private key removed>"),
        ("ssh public key", new Regex(@"\b(ssh-(?:rsa|ed25519|dss)|ecdsa-sha2-[a-z0-9]+) AAAA[0-9A-Za-z+/=]{20,}"), "$1 <key removed>"),
        ("password assignment", new Regex(@"(?i)\b(password|passwd|passphrase|pwd)(\s*[:=]\s*)(?!<)[^\s'"",;)]+"), "$1$2<password>"),
        ("bearer/api token", new Regex(@"(?i)\b(bearer|token|api[_-]?key)(\s*[:=]?\s+|\s*[:=]\s*)[A-Za-z0-9._\-]{16,}"), "$1$2<token>"),
        ("email address", new Regex(@"\b[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}\b"), "<email>"),
        ("non-loopback IPv4 address", new Regex(@"\b(?!127\.)(?!0\.0\.0\.0\b)(?:25[0-5]|2[0-4]\d|1?\d?\d)(?:\.(?:25[0-5]|2[0-4]\d|1?\d?\d)){3}\b"), "<ip>"),
    };

    /// <summary>1.0.1: the Host from Connection Settings, set by the desktop app. When it is an IP literal or a
    /// longer name than its friendly label, that exact token is also removed from every derived text (Copy
    /// for Assistant, Review Bundle, saved local copies). Runner evidence on Fedora is never rewritten.</summary>
    public static volatile string? Endpoint;

    public static string Redact(string text, Dictionary<string, int> counts)
    {
        foreach (var (rule, re, with) in Rules)
        {
            var n = 0;
            text = re.Replace(text, m => { n++; return m.Result(with); });
            if (n > 0) counts[rule] = (counts.TryGetValue(rule, out var c) ? c : 0) + n;
        }
        text = EndpointPrivacy.ScrubEndpoint(text, Endpoint, out var k);
        if (k > 0) counts["connection endpoint"] = (counts.TryGetValue("connection endpoint", out var c2) ? c2 : 0) + k;
        return text;
    }

    public static IEnumerable<string> RuleNames => Rules.Select(r => r.Rule).Append("connection endpoint");
}

public sealed record BundleResult(byte[] Zip, string Handoff, string Manifest, IReadOnlyList<string> RunIds);

/// <summary>Builds the attachment-ready review bundle. Deterministic: the same inputs give the same
/// handoff and manifest text. No model output is ever part of it.</summary>
public static class ReviewBundle
{
    public const string ExcludedCategories =
        "Never collected: player and account saves, mail, daemon saves, the game library, the whole test directory, " +
        "connection profiles, SSH keys or known_hosts, and anything outside the runner's allowlist.";

    static readonly Regex SafeName = new(@"^[A-Za-z0-9._\-]+(/[A-Za-z0-9._\-]+)*$");
    static string S(JsonNode? n, string k) => n?[k]?.ToString() ?? "";

    static string ModeLine(JsonNode m, JsonNode report)
    {
        var mode = S(m, "mode");
        var cmp = mode is "unpatched" or "baseline";
        var line = $"{(cmp ? "Comparison" : "Candidate")} mode {mode}: {S(m, "status")}, {S(m, "passed")}/{S(m, "expected")} passed";
        if (cmp)
        {
            var b = (report["baseline"] as JsonArray)?.FirstOrDefault(x => S(x, "mode") == mode);
            var exp = S(b, "expected_pass");
            line += exp == "" ? " (no fixed expectation)" :
                    S(m, "status") is "setup_failure" or "timeout" or "cancelled" ? $" (expected {exp}; NOT comparable: the mode did not finish)" :
                    $" (expected {exp}: {(S(b, "matches") == "true" ? "as expected" : "DIFFERS")})";
        }
        if (S(m, "note") != "") line += $"\n    note: {S(m, "note")}";
        return line;
    }

    static IEnumerable<string> NotRun(RunArtifacts a)
    {
        var ran = (a.Report["modes"] as JsonArray ?? new JsonArray()).Select(m => S(m, "mode")).ToHashSet();
        return (a.DeclaredModes ?? Array.Empty<string>()).Where(m => !ran.Contains(m));
    }

    static string StateWord(string verdict) => verdict switch
    {
        "passed" => "PASSED", "failed" => "CANDIDATE ASSERTION FAILURE", "setup_failure" => "SETUP FAILURE (no gameplay verdict)",
        "timeout" => "TIMEOUT (no gameplay verdict)", "cancelled" => "CANCELLED", "incomplete" => "INCOMPLETE (no verdict)",
        "running" => "IN PROGRESS", _ => verdict.ToUpperInvariant()
    };

    public static BundleResult Build(IReadOnlyList<(RunArtifacts Art, string RunnerHandoff)> runs, string appVersion, DateTime utcNow, string? queueReport = null)
    {
        if (runs.Count == 0) throw new ArgumentException("select at least one finished run");
        if (runs.Select(r => r.Art.RunId).Distinct().Count() != runs.Count) throw new ArgumentException("the same run was selected twice");
        var stamp = utcNow.ToString("yyyy-MM-dd HH:mm:ss") + " UTC";
        var redactions = new Dictionary<string, Dictionary<string, int>>();   // entry -> rule -> count

        // ---- deterministic combined handoff
        var h = new StringBuilder();
        var passed = runs.Count(r => r.Art.Verdict == "passed");
        h.AppendLine($"# Review bundle: {runs.Count} run(s)");
        h.AppendLine($"Exported {stamp} by AetherMUD Studio {appVersion}. Facts below come from the runner's saved reports.");
        h.AppendLine($"Overall: {passed} of {runs.Count} passed." + (passed == runs.Count ? "" : " NOT all runs passed."));
        h.AppendLine("Comparison (unpatched/baseline) modes are shown separately and never count as candidate failures.");
        h.AppendLine("SETUP FAILURE, TIMEOUT and IN PROGRESS establish no gameplay verdict.");
        foreach (var (a, _) in runs)
        {
            var r = a.Report;
            h.AppendLine();
            h.AppendLine($"## {a.Suite}: {StateWord(a.Verdict)}   run {a.RunId}");
            h.AppendLine($"Candidate: {S(r, "candidate")}   harness {S(r, "script")} version {S(r, "suite_version")}   started {S(r, "started")}   finished {S(r, "finished")}   elapsed {S(r, "elapsed_s")} s");
            foreach (var m in r["modes"] as JsonArray ?? new JsonArray()) if (m != null) h.AppendLine("  " + ModeLine(m, r));
            foreach (var nr in NotRun(a)) h.AppendLine($"  {(nr is "unpatched" or "baseline" ? "Comparison" : "Candidate")} mode {nr}: NOT RUN (the run ended before this mode started)");
        }
        h.AppendLine();
        h.AppendLine("# Per-run reports (from the runner's handoff verb)");
        var counts = new Dictionary<string, int>();
        foreach (var (a, ho) in runs) { h.AppendLine(); h.AppendLine(Redactor.Redact(ho.TrimEnd(), counts)); }
        var handoff = Redactor.Redact(h.ToString(), counts);       // the summary lines quote report notes too
        if (counts.Count > 0) redactions["handoff.txt"] = counts;
        string? queueText = null;
        if (queueReport != null)
        {
            var qc = new Dictionary<string, int>();
            queueText = Redactor.Redact(queueReport, qc);
            if (qc.Count > 0) redactions["queue-report.txt"] = qc;
        }

        // ---- entries
        var entries = new List<(string Name, string Text)>();
        var manifestRuns = new JsonArray();
        var mf = new StringBuilder();
        mf.AppendLine("AetherMUD review bundle manifest");
        mf.AppendLine($"App: AetherMUD Studio {appVersion}");
        mf.AppendLine($"Exported: {stamp}");
        mf.AppendLine($"Runs: {string.Join(", ", runs.Select(r => r.Art.RunId))}");
        mf.AppendLine(ReviewBundle.ExcludedCategories);
        mf.AppendLine("Redaction rules (narrow; paths, line numbers and error text are kept as evidence): " + string.Join("; ", Redactor.RuleNames) + ".");
        foreach (var (a, _) in runs)
        {
            var r = a.Report;
            mf.AppendLine();
            mf.AppendLine($"== {a.RunId}  suite {a.Suite}  ({S(r, "title")})");
            mf.AppendLine($"Final state: status {S(r, "status")}, verdict {a.Verdict}. Exit status {S(r, "exit_status")}.");
            mf.AppendLine($"Candidate worktree: {S(r, "candidate")}");
            mf.AppendLine($"Harness: {S(r, "script")}  sha256 {S(r, "script_sha256")}  (suite version {S(r, "suite_version")})");
            mf.AppendLine($"Started {S(r, "started")}  finished {S(r, "finished")}  elapsed {S(r, "elapsed_s")} s");
            foreach (var m in r["modes"] as JsonArray ?? new JsonArray())
            {
                if (m == null) continue;
                mf.AppendLine("  " + ModeLine(m, r));
                var ov = m["overlays"] as JsonArray;
                if (ov is { Count: > 0 })
                {
                    mf.AppendLine($"    overlay provenance recorded by this run's harness ({ov.Count} file(s)):");
                    foreach (var o in ov) mf.AppendLine($"      {S(o, "sha256")}  {S(o, "batch")}  {S(o, "file")}");
                }
                else mf.AppendLine(S(m, "mode") is "unpatched" or "baseline" ? "    no overlay recorded (comparison with a live-library copy)" : "    overlay provenance NOT recorded by this run's harness");
            }
            if (r["candidate_hashes"] is JsonObject ch && ch.Count > 0)
            {
                mf.AppendLine("  Runner hashes of the candidate worktree when the run started (NOT proof of what a mode loaded):");
                foreach (var kv in ch) mf.AppendLine($"    {kv.Value}  {kv.Key}");
            }
            foreach (var nr in NotRun(a)) mf.AppendLine($"  Mode {nr}: NOT RUN (declared by the suite; the run ended before it started)");
            mf.AppendLine("  Included:");
            var inc = new JsonArray();
            foreach (var f in a.Files)
            {
                var safe = SafeName.IsMatch(f.Name) && !f.Name.Split('/').Contains("..") ? f.Name : null;
                var entry = safe == null ? null : $"runs/{a.RunId}/{safe}";
                if (f.Omitted != null || f.Content == null || entry == null)
                {
                    var why = f.Omitted ?? (entry == null ? "unsafe file name" : "no content");
                    mf.AppendLine($"    OMITTED {f.Name}: {why} (size {f.Size}, sha256 {f.Sha256})");
                    inc.Add(new JsonObject { ["name"] = f.Name, ["omitted"] = why, ["size"] = f.Size, ["sha256"] = f.Sha256 });
                    continue;
                }
                var c = new Dictionary<string, int>();
                var text = Redactor.Redact(f.Content, c);
                if (f.RunnerRedactions > 0) c["harness fixture password (runner)"] = f.RunnerRedactions;
                if (c.Count > 0) redactions[entry] = c;
                entries.Add((entry, text));
                mf.AppendLine($"    {f.Name}  size {f.Size}  sha256 {f.Sha256}" + (f.TruncatedToTail ? "  TRUNCATED: last part only" : "") +
                              (c.Count > 0 ? "  redacted: " + string.Join(", ", c.Select(kv => $"{kv.Key} x{kv.Value}")) : ""));
                inc.Add(new JsonObject { ["name"] = f.Name, ["entry"] = entry, ["size"] = f.Size, ["sha256"] = f.Sha256,
                    ["truncated_to_tail"] = f.TruncatedToTail, ["redactions"] = new JsonObject(c.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))) });
            }
            mf.AppendLine(a.Missing.Count == 0 ? "  Missing allowlisted artifacts: none" : "  Missing allowlisted artifacts (not on Fedora for this run; nothing was invented in their place):");
            foreach (var x in a.Missing) mf.AppendLine($"    {x}");
            if (a.Note != "") mf.AppendLine($"  Runner note: {a.Note}");
            manifestRuns.Add(new JsonObject
            {
                ["run_id"] = a.RunId, ["suite"] = a.Suite, ["title"] = S(r, "title"), ["status"] = S(r, "status"), ["verdict"] = a.Verdict,
                ["candidate"] = S(r, "candidate"), ["script"] = S(r, "script"), ["script_sha256"] = S(r, "script_sha256"), ["suite_version"] = S(r, "suite_version"),
                ["started"] = S(r, "started"), ["finished"] = S(r, "finished"),
                ["modes"] = new JsonArray((r["modes"] as JsonArray ?? new JsonArray()).Select(m => (JsonNode?)new JsonObject {
                    ["mode"] = S(m, "mode"), ["kind"] = S(m, "mode") is "unpatched" or "baseline" ? "comparison" : "candidate",
                    ["status"] = S(m, "status"), ["passed"] = S(m, "passed"), ["expected"] = S(m, "expected"),
                    ["overlay_provenance_recorded"] = (m?["overlays"] as JsonArray)?.Count > 0 }).ToArray()),
                ["included"] = inc, ["missing"] = new JsonArray(a.Missing.Select(x => (JsonNode?)x).ToArray()),
            });
        }
        mf.AppendLine();
        mf.AppendLine(redactions.Count == 0 ? "Redactions: none were needed." : "Redactions:");
        foreach (var (e, c) in redactions) mf.AppendLine($"  {e}: {string.Join(", ", c.Select(kv => $"{kv.Key} x{kv.Value}"))}");
        var mfc = new Dictionary<string, int>();
        var manifest = Redactor.Redact(mf.ToString(), mfc);
        var manifestJson = new JsonObject
        {
            ["app"] = "AetherMUD Studio", ["app_version"] = appVersion, ["exported_utc"] = utcNow.ToString("o"), ["runs"] = manifestRuns,
            ["excluded"] = ExcludedCategories,
            ["redactions"] = new JsonObject(redactions.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)new JsonObject(kv.Value.Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value)))))),
        }.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        manifestJson = Redactor.Redact(manifestJson, new());   // placeholders hold no quotes: stays valid JSON

        var readme =
            "AetherMUD review bundle\n" +
            $"Exported {stamp} by AetherMUD Studio {appVersion}. Runs: {string.Join(", ", runs.Select(r => r.Art.RunId))}.\n\n" +
            "This ZIP was SAVED LOCALLY. It has not been uploaded anywhere. To share it, attach it yourself to the\n" +
            "assistant conversation in your browser.\n\n" +
            "handoff.txt      deterministic combined handoff (facts from the runner's saved reports)\n" +
            (queueReport != null ? "queue-report.txt the Studio queue's combined handoff (every queued test and its state)\n" : "") +
            "manifest.txt     what is included, missing, truncated, omitted and redacted (manifest.json: the same as data)\n" +
            "runs/<run id>/   allowlisted artifacts of each run: report.json, summary.txt, runner.log, <mode>.out,\n" +
            "                 fixture driver.out, log/runtime, log/crashes, log/errors/, and the worktree's current manifests\n\n" +
            ExcludedCategories + "\n";

        var all = new List<(string, string)> { ("README.txt", readme), ("handoff.txt", handoff), ("manifest.txt", manifest), ("manifest.json", manifestJson) };
        if (queueText != null) all.Add(("queue-report.txt", queueText));
        all.AddRange(entries);
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var fixedTime = new DateTimeOffset(utcNow, TimeSpan.Zero);
            foreach (var (name, text) in all)
            {
                var e = zip.CreateEntry(name, CompressionLevel.Optimal);
                e.LastWriteTime = fixedTime;
                using var w = new StreamWriter(e.Open(), new UTF8Encoding(false));
                w.Write(text.Replace("\r\n", "\n").Replace("\n", "\r\n"));
            }
        }
        return new BundleResult(ms.ToArray(), handoff, manifest, runs.Select(r => r.Art.RunId).ToList());
    }

    /// <summary>Failure excerpts for the optional drafting step: lines the harness itself marks as
    /// results, setup failures or tracebacks. Bounded; deterministic.</summary>
    public static string FailureExcerpts(IEnumerable<RunArtifacts> runs, int maxChars)
    {
        var sb = new StringBuilder();
        foreach (var a in runs)
            foreach (var f in a.Files.Where(f => f.Content != null && f.Name.EndsWith(".out") && !f.Name.Contains('/')))
            {
                var lines = f.Content!.Split('\n');
                var pick = new List<string>();
                for (var i = 0; i < lines.Length; i++)
                {
                    var l = lines[i].TrimEnd();
                    if (l.StartsWith("RESULT FAIL") || l.StartsWith("SETUP FAILURE") || l.StartsWith("SetupFailure") || l.StartsWith("Traceback") || l.StartsWith("  File \""))
                        pick.Add(l.Length > 300 ? l[..300] + " ..." : l);
                }
                if (pick.Count == 0) continue;
                sb.AppendLine($"[{a.RunId} {f.Name}]");
                foreach (var p in pick) sb.AppendLine(p);
            }
        var s = new Dictionary<string, int>();
        var t = Redactor.Redact(sb.ToString(), s);
        return t.Length <= maxChars ? t : t[..maxChars] + "\n[excerpts cut at the input limit]";
    }

    public static string Sha256(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
}
