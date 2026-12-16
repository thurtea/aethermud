using System.Text.RegularExpressions;

namespace AetherMUDStudio.Core;

/// <summary>studioxp-20261209: the read-only file and help browser's path rules. Studio checks a path before sending
/// it; the server (tools/studio/staff_endpoint.py browse_refused and BROWSE_SCOPE, studiobrowse-20261209) checks again and decides. Refused everywhere:
/// /secure, /log, any folder named save, any .o file (saves use .o), hidden names, "." and "..".</summary>
public static class BrowseRules
{
    static readonly Regex Part = new(@"^[A-Za-z0-9_][A-Za-z0-9_.,+\-]{0,80}$");
    public const string HelpRoot = "doc/help";

    /// <summary>Lib-relative parts of a path ("/std/room.c", "std/room.c" and "" for the root), or null when refused.</summary>
    public static string[]? Parts(string? path, out string why)
    {
        why = "";
        if (path == null || path.Length > 400) { why = "bad path"; return null; }
        var parts = path.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);   // no trimming: a space is a bad path (server rule)
        if (parts.Length > 24) { why = "path too deep"; return null; }
        foreach (var p in parts)
            if (p == "." || p == ".." || !Part.IsMatch(p)) { why = "bad path"; return null; }
        var low = parts.Select(p => p.ToLowerInvariant()).ToArray();
        if (low.Length > 0 && (low[0] == "secure" || low[0] == "log")) { why = "not readable from Studio"; return null; }
        if (low.Any(p => p == "save") || (low.Length > 0 && low[^1].EndsWith(".o", StringComparison.Ordinal)))
        { why = "save data is not readable from Studio"; return null; }
        return parts;
    }

    public static string Join(IEnumerable<string> parts) => string.Join("/", parts);

    /// <summary>The parent of a lib-relative path, never above the root given (the Help tab stays below doc/help).</summary>
    public static string Up(string path, string root)
    {
        var p = path.Trim('/');
        if (p == root.Trim('/') || p.Length == 0) return root.Trim('/');
        var i = p.LastIndexOf('/');
        var up = i < 0 ? "" : p[..i];
        return up.Length < root.Trim('/').Length ? root.Trim('/') : up;
    }

    public static string Child(string path, string name) => path.Trim('/').Length == 0 ? name : path.Trim('/') + "/" + name;

    public static string Size(long n) => n < 1024 ? $"{n} B" : n < 1048576 ? $"{n / 1024.0:0.#} KB" : $"{n / 1048576.0:0.#} MB";
}
