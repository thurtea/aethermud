using System.Text.RegularExpressions;

namespace AetherMUDStudio.Core;

/// <summary>1.8.3: moved unchanged out of ReviewBundle.cs when the Review Bundle was removed; still used for logs, crash reports and copied failure text.</summary>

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
