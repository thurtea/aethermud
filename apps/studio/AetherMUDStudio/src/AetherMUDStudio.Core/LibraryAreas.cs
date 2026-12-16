using System.Text.RegularExpressions;

namespace AetherMUDStudio.Core;

/// <summary>1.8.1: the area folders below lib/domains that hold .c files, with their file counts, as Fedora's
/// read-only tools/studio/library.sh areas (library.py cmd_areas) lists them (same rules: names matching the copy-source pattern only,
/// review and sandbox roots left out, symbolic links never followed or counted). Used by the window self-test's
/// in-process Fedora stand-in; Fedora itself answers through library.sh.</summary>
public static class LibraryAreas
{
    public static readonly Regex Dir = new(@"^domains/[A-Za-z][A-Za-z0-9_]{0,40}(/[A-Za-z0-9_]{1,41}){0,5}$");

    public sealed record Entry(string Folder, int Files);

    public static bool Listed(string dir)
    {
        if (!Dir.IsMatch(dir)) return false;
        var low = dir.ToLowerInvariant() + "/";
        return !low.StartsWith("domains/review/") && !low.StartsWith("domains/sandbox/");
    }

    public static List<Entry> Scan(string libRoot)
    {
        var res = new List<Entry>();
        var domains = Path.Combine(libRoot, "domains");
        if (!Directory.Exists(domains) || new DirectoryInfo(domains).LinkTarget != null) return res;
        void Walk(string abs, string rel)
        {
            int n = 0;
            foreach (var f in Directory.EnumerateFiles(abs))
                if (f.EndsWith(".c", StringComparison.Ordinal) && new FileInfo(f).LinkTarget == null) n++;
            if (n > 0 && Listed(rel)) res.Add(new Entry(rel, n));
            foreach (var d in Directory.EnumerateDirectories(abs))
                if (new DirectoryInfo(d).LinkTarget == null) Walk(d, rel + "/" + Path.GetFileName(d));
        }
        Walk(domains, "domains");
        res.Sort((a, b) => string.CompareOrdinal(a.Folder, b.Folder));
        return res;
    }

    /// <summary>Parses library.sh output; null when it is not the expected shape. Entries whose name does not
    /// match the copy-source pattern are dropped, so nothing unchecked reaches a later command.</summary>
    public static List<Entry>? Parse(string json)
    {
        try
        {
            var arr = System.Text.Json.Nodes.JsonNode.Parse(json)?["areas"]?.AsArray();
            if (arr == null) return null;
            var res = new List<Entry>();
            foreach (var a in arr)
            {
                var d = (string?)a?["dir"]; var n = (int?)a?["files"] ?? 0;
                if (d != null && Listed(d)) res.Add(new Entry(d, n));
            }
            return res;
        }
        catch (Exception) { return null; }
    }
}
