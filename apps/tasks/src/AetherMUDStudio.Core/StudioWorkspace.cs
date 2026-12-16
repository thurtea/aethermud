namespace AetherMUDStudio.Core;

public sealed class StudioWorkspace
{
    public string LibRoot { get; }
    public string StagingRoot { get; }
    public string DriverPath { get; }
    public string DriverConfigPath { get; }

    public StudioWorkspace(string libRoot, string stagingRoot, string driverPath, string driverConfigPath)
    {
        LibRoot = Canonicalize(RequireDirectory(libRoot, "mudlib"));
        StagingRoot = Canonicalize(Path.GetFullPath(stagingRoot));
        DriverPath = RequireFile(driverPath, "driver");
        DriverConfigPath = RequireFile(driverConfigPath, "driver configuration");
    }

    /// <summary>
    /// Resolve <paramref name="sourcePath"/> relative to the configured mudlib.
    /// "Read-only mudlib" means allowed source reads are limited to this root;
    /// the editor also never writes into it. Call this before opening source.
    /// Symlink targets are resolved before the containment check.
    /// </summary>
    public string RelativeToLib(string sourcePath)
    {
        var full = Canonicalize(sourcePath);
        if (!IsUnder(full, LibRoot))
            throw new InvalidOperationException($"Refused: {full} is outside the configured read-only mudlib {LibRoot}.");
        var relative = Path.GetRelativePath(LibRoot, full);
        if (Path.IsPathRooted(relative) || relative.StartsWith("..", StringComparison.Ordinal))
            throw new InvalidOperationException($"Refused: {full} is outside the configured read-only mudlib {LibRoot}.");
        return relative;
    }

    public string StagePathFor(string sourcePath)
    {
        var relative = RelativeToLib(sourcePath);
        var stagingLib = Path.Combine(StagingRoot, "lib");
        if (!IsUnder(stagingLib, StagingRoot))
            throw new InvalidOperationException($"Refused: staging lib escapes the staging root: {Canonicalize(stagingLib)}");
        var staged = Canonicalize(Path.Combine(stagingLib, relative));
        if (!IsUnder(staged, stagingLib))
            throw new InvalidOperationException($"Refused: staged path escaped the staging lib: {staged}");
        return staged;
    }

    public static bool IsUnder(string path, string root)
    {
        var full = Path.TrimEndingDirectorySeparator(Canonicalize(path));
        var basePath = Path.TrimEndingDirectorySeparator(Canonicalize(root));
        return full.Equals(basePath, StringComparison.Ordinal)
            || full.StartsWith(basePath + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    /// <summary>
    /// Realpath-style walk. <see cref="Path.GetFullPath"/> does not resolve symlinks,
    /// so containment checks must follow each existing link before applying "..".
    /// Missing final components stay lexical under the last resolved parent.
    /// </summary>
    public static string Canonicalize(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new InvalidOperationException("Refused: empty path.");
        return Canonicalize(path, new HashSet<string>(StringComparer.Ordinal), 0);
    }

    static string Canonicalize(string path, HashSet<string> seen, int depth)
    {
        if (depth > 64)
            throw new InvalidOperationException($"Refused: symlink cycle resolving {path}");

        var absolute = Path.IsPathRooted(path)
            ? path
            : Path.Combine(Directory.GetCurrentDirectory(), path);
        var root = Path.GetPathRoot(absolute);
        if (string.IsNullOrEmpty(root))
            throw new InvalidOperationException($"Refused: could not root path {path}");

        var segments = new List<string>();
        foreach (var part in absolute[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".") continue;
            if (part == "..")
            {
                if (segments.Count > 0) segments.RemoveAt(segments.Count - 1);
                continue;
            }

            segments.Add(part);
            var current = Join(root, segments);
            var link = ReadLink(current);
            if (link is null) continue;
            if (!seen.Add(current))
                throw new InvalidOperationException($"Refused: symlink cycle at {current}");

            var combined = Path.IsPathRooted(link)
                ? link
                : Path.Combine(Path.GetDirectoryName(current) ?? root, link);
            var resolved = Canonicalize(combined, seen, depth + 1);
            var resolvedRoot = Path.GetPathRoot(resolved);
            if (string.IsNullOrEmpty(resolvedRoot))
                throw new InvalidOperationException($"Refused: could not root symlink target {link}");
            root = resolvedRoot;
            segments = resolved.Length <= resolvedRoot.Length
                ? new List<string>()
                : resolved[resolvedRoot.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries).ToList();
        }

        return segments.Count == 0 ? root : Join(root, segments);
    }

    static string Join(string root, IReadOnlyList<string> segments)
    {
        var prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        return prefix + string.Join(Path.DirectorySeparatorChar, segments);
    }

    static string? ReadLink(string path)
    {
        try
        {
            // readlink, not open. Missing paths and ordinary files return null.
            var target = new FileInfo(path).LinkTarget;
            return string.IsNullOrEmpty(target) ? null : target;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            throw new InvalidOperationException($"Refused: cannot resolve {path}", exception);
        }
    }

    static string RequireDirectory(string path, string label)
    {
        var full = Path.GetFullPath(path);
        if (!Directory.Exists(full)) throw new InvalidOperationException($"Configured {label} does not exist: {full}");
        return full;
    }

    static string RequireFile(string path, string label)
    {
        var full = Path.GetFullPath(path);
        if (!File.Exists(full)) throw new InvalidOperationException($"Configured {label} does not exist: {full}");
        return full;
    }
}
