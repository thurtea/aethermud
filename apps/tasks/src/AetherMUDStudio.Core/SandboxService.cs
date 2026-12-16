using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AetherMUDStudio.Core;

/// <summary>Server side (Fedora) of the sandbox area editor. Reads the lib and the staging tree; writes
/// staging files, and lib files ONLY on an explicit owner-triggered publish, ONLY below
/// lib/domains/sandbox/, which this code never takes from the client. Every write path is checked
/// component by component from that root: no "..", no absolute parts, no symlinks anywhere below the root,
/// temp file created exclusively in the same directory, renamed into place, hash verified.</summary>
public sealed class SandboxService
{
    public string LibRoot { get; }
    public string StagingRoot { get; }
    /// <summary>1.1.0: the one approved root of this instance, fixed in server code: domains/sandbox (0.8
    /// publish workflow) or domains/review (Export to Fedora). Never taken from the client.</summary>
    public string RootRel { get; }
    public bool IsReview => RootRel == SandboxRules.ReviewRootRel;
    string[] RootSegs => RootRel.Split('/');
    string[] LibSegs => new[] { "lib" }.Concat(RootSegs).ToArray();
    string[] MetaSegs => new[] { IsReview ? "review" : "sandbox" };
    public string LiveRoot => Path.Combine(new[] { LibRoot }.Concat(RootSegs).ToArray());
    string StagedRoot => Path.Combine(new[] { StagingRoot }.Concat(LibSegs).ToArray());
    public string MetaDir => Path.Combine(StagingRoot, MetaSegs[0]);
    public string CurrentAreaFile => Path.Combine(MetaDir, "current-area.txt");
    public string PublishLog => Path.Combine(MetaDir, "publish.log");
    public string RunsDir => Path.Combine(StagingRoot, "run");
    public const string CheckSuite = "studio-area";
    static readonly Regex RunIdRx = new(@"^suite-\d{8}-\d{6}-[0-9a-f]{6}$");

    public SandboxService(string libRoot, string stagingRoot, string rootRel = SandboxRules.RootRel)
    {
        if (!SandboxRules.ValidRoot(rootRel)) throw new InvalidOperationException($"Refused: '{rootRel}' is not an approved Studio root.");
        RootRel = rootRel;
        LibRoot = StudioWorkspace.Canonicalize(libRoot);
        StagingRoot = StudioWorkspace.Canonicalize(stagingRoot);
        if (!Directory.Exists(LibRoot)) throw new InvalidOperationException($"Refused: the mudlib {LibRoot} does not exist.");
    }

    // ------------------------------------------------------------------ path safety
    /// <summary>True for any symbolic link, including a dangling one (lstat semantics: LinkTarget never follows).</summary>
    public static bool IsLink(string p) => new FileInfo(p).LinkTarget != null;

    /// <summary>root + validated relative segments, refusing a symlink at the root or at any existing
    /// component below it. The root itself must already exist unless allowMissingRoot.</summary>
    static string Under(string root, IEnumerable<string> segments, bool allowMissingRoot = false)
    {
        if (!Directory.Exists(root) && !allowMissingRoot) throw new InvalidOperationException($"Refused: {root} does not exist.");
        if (Directory.Exists(root) && IsLink(root)) throw new InvalidOperationException($"Refused: {root} is a symbolic link.");
        var path = root;
        foreach (var s in segments)
        {
            if (s.Length == 0 || s == "." || s == ".." || s.Contains('/') || s.Contains('\\') || s.Contains('\0'))
                throw new InvalidOperationException($"Refused: unsafe path segment '{s}'.");
            path = Path.Combine(path, s);
            if (IsLink(path))
                throw new InvalidOperationException($"Refused: {path} is a symbolic link.");
        }
        var full = Path.GetFullPath(path);
        if (!full.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidOperationException($"Refused: {full} is outside {root}.");
        return full;
    }

    static string[] AreaSegments(string area)
    {
        if (!SandboxRules.ValidArea(area)) throw new InvalidOperationException($"Refused: area '{area}' must be 1 to 4 lowercase names (letters, digits, _), for example 'myarea' or 'town/upper'.");
        return area.Split('/');
    }

    string StagedRootFor() { EnsureDirChain(StagingRoot, LibSegs); return StagedRoot; }

    /// <summary>Creates missing directories one at a time below an existing root, checking for links.</summary>
    static void EnsureDirChain(string root, IEnumerable<string> segments)
    {
        if (!Directory.Exists(root) || IsLink(root)) throw new InvalidOperationException($"Refused: {root} is missing or a symbolic link.");
        var path = root;
        foreach (var s in segments)
        {
            path = Under(path, new[] { s });
            if (!Directory.Exists(path)) Directory.CreateDirectory(path);
            if (IsLink(path)) throw new InvalidOperationException($"Refused: {path} is a symbolic link.");
        }
    }

    /// <summary>Exclusive temp file in the target directory, then rename. Re-checks the chain right before
    /// the rename, and the hash after it.</summary>
    static void AtomicWrite(string root, IReadOnlyList<string> segments, string content)
    {
        var target = Under(root, segments);
        var dir = Path.GetDirectoryName(target)!;
        var tmp = Path.Combine(dir, ".studio-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var bytes = new UTF8Encoding(false).GetBytes(content);
                fs.Write(bytes); fs.Flush(true);
            }
            _ = Under(root, segments);           // nothing became a link in the meantime
            File.Move(tmp, target, true);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
        if (SandboxRules.ShaFile(target) != SandboxRules.Sha(content))
            throw new InvalidOperationException($"Write verification failed for {target}.");
    }

    // ------------------------------------------------------------------ metadata (layout, base hashes)
    string MetaFile(string area, string kind) { EnsureDirChain(StagingRoot, MetaSegs); return Path.Combine(MetaDir, area.Replace('/', '_') + "." + kind + ".json"); }
    Dictionary<string, int[]> ReadLayout(string area)
    {
        try { return JsonSerializer.Deserialize<Dictionary<string, int[]>>(File.ReadAllText(MetaFile(area, "layout"))) ?? new(); } catch { return new(); }
    }
    Dictionary<string, string> ReadKeys(string area)
    {
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(MetaFile(area, "keys"))) ?? new(); } catch { return new(); }
    }
    Dictionary<string, string> ReadBase(string area)
    {
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(MetaFile(area, "base"))) ?? new(); } catch { return new(); }
    }
    void WriteJson(string file, object o) { var tmp = file + ".tmp"; File.WriteAllText(tmp, JsonSerializer.Serialize(o, SandboxRules.Json)); File.Move(tmp, file, true); }

    // ------------------------------------------------------------------ load
    public SandboxAreaModel Load(string area)
    {
        var seg = AreaSegments(area);
        var model = new SandboxAreaModel { Area = area, Root = RootRel, RootExists = Directory.Exists(LiveRoot) && !IsLink(LiveRoot) };
        if (!model.RootExists)
            model.Messages.Add(IsReview
                ? $"The review root /{RootRel} does not exist yet. You can still build and save the draft; exporting needs the root (Provision Review Root)."
                : $"The sandbox root /{RootRel} does not exist yet. You can still create and stage rooms; publishing needs the root (Provision Sandbox Root).");
        var ids = new SortedSet<string>(StringComparer.Ordinal);
        string? liveDir = null, stagedDir = null;
        if (model.RootExists) { liveDir = Under(LiveRoot, seg); if (Directory.Exists(liveDir)) foreach (var f in Directory.EnumerateFiles(liveDir, "*.c")) ids.Add(Path.GetFileNameWithoutExtension(f)); }
        if (Directory.Exists(StagedRoot)) { stagedDir = Under(StagedRoot, seg); if (Directory.Exists(stagedDir)) foreach (var f in Directory.EnumerateFiles(stagedDir, "*.c")) ids.Add(Path.GetFileNameWithoutExtension(f)); }
        var layout = ReadLayout(area);
        var keys = ReadKeys(area);
        foreach (var id in ids)
        {
            var logical = Path.Combine(LiveRoot, Path.Combine(seg), id + ".c");
            if (!SandboxRules.ValidId(id))
            {
                model.Rooms.Add(new SandboxRoom { Id = id, ReadOnly = true, State = "read-only", ReadOnlyReason = "The file name is not a valid Studio room ID: shown read-only.", Short = id });
                continue;
            }
            var staged = stagedDir != null ? Path.Combine(stagedDir, id + ".c") : null;
            var live = liveDir != null ? Path.Combine(liveDir, id + ".c") : null;
            var useStaged = staged != null && File.Exists(staged) && !IsLink(staged);
            var file = useStaged ? staged : live;
            if (file == null || IsLink(file) || !File.Exists(file) || (live != null && IsLink(live)))
            { model.Rooms.Add(new SandboxRoom { Id = id, ReadOnly = true, State = "read-only", ReadOnlyReason = "A symbolic link or unreadable file: never read or written by Studio." }); continue; }
            var text = File.ReadAllText(file);
            // A hand edit of the LIVE file wins over an older staged copy: show it read-only, never overwrite it.
            var liveText = live != null && File.Exists(live) ? File.ReadAllText(live) : null;
            var liveBad = liveText != null && !SandboxRules.IsGenerated(liveText, out _);
            if (liveBad) { text = liveText!; file = live!; useStaged = false; }
            SandboxRoom r;
            if (SandboxRules.IsGenerated(text, out var why))
            {
                r = PreservedRules.IsPreservedFile(text) ? PreservedRules.Read(text, id) : SandboxRules.Read(logical, text, id);
                if (!r.ReadOnly) r.State = useStaged ? "staged" : "live";
            }
            else
            {
                var doc = LpcRoomParser.ParseText(logical, text);
                r = new SandboxRoom { Id = id, Short = doc.ShortDescription, Long = doc.LongDescription, ReadOnly = true, ReadOnlyReason = why, State = "read-only",
                    Exits = doc.Exits.Select(e => new SandboxExit { Direction = e.Direction, Destination = e.Destination }).ToList() };
            }
            r.BaseHash = SandboxRules.ShaFile(file); r.BaseSource = useStaged ? "staged" : "live";
            if (layout.TryGetValue(id, out var xy) && xy.Length == 3) { r.X = xy[0]; r.Y = xy[1]; r.Floor = xy[2]; }
            r.Key = keys.TryGetValue(id, out var k) && SandboxRules.ValidKey(k) ? k : "f-" + id;
            model.Rooms.Add(r);
        }
        if (ids.Count == 0) model.Messages.Add($"/{RootRel}/{area} has no rooms yet: every room you add is new.");
        if (IsReview) { try { model.Revision = Revision(area).Revision; } catch (InvalidOperationException e) { model.Messages.Add(e.Message); } }
        return model;
    }

    // ------------------------------------------------------------------ save to staging
    public SandboxReport Save(SandboxAreaModel req)
    {
        var area = req.Area; var seg = AreaSegments(area);
        var rep = new SandboxReport { Area = area, Passed = true };
        if (IsReview) return Refuse(rep, "Refused: review areas are written only by Export to Fedora.");
        var bases = ReadBase(area);
        var layout = ReadLayout(area);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in req.Rooms)
        {
            if (!ids.Add(r.Id)) { rep.Files.Add(new(r.Id, "refused", "Two rooms with this ID.")); rep.Passed = false; continue; }
            if (SandboxRules.ValidId(r.Id)) layout[r.Id] = new[] { r.X, r.Y, r.Floor };
            if (r.ReadOnly) { if (r.Changed) { rep.Files.Add(new(r.Id, "refused", "Read-only room: " + r.ReadOnlyReason)); rep.Passed = false; } continue; }
            if (!(r.Changed || r.State == "new")) continue;
            var problems = SandboxRules.Problems(area, r, RootRel);
            if (problems.Count > 0) { rep.Files.Add(new(r.Id, "refused", string.Join(" ", problems))); rep.Passed = false; continue; }
            var stagedPath = Under(StagedRootFor(), seg.Append(r.Id + ".c"));
            var livePath = Directory.Exists(LiveRoot) ? Under(LiveRoot, seg.Append(r.Id + ".c")) : null;
            var liveExists = livePath != null && File.Exists(livePath);
            var conflict = Conflict(r, stagedPath, livePath);
            if (conflict != null) { rep.Files.Add(new(r.Id, "conflict", conflict)); rep.Passed = false; continue; }
            if (liveExists && !SandboxRules.IsGenerated(File.ReadAllText(livePath!), out var why))
            { rep.Files.Add(new(r.Id, "refused", "The live file is not Studio-generated: " + why)); rep.Passed = false; continue; }
            var text = SandboxRules.Generate(area, r, RootRel);
            EnsureDirChain(StagingRoot, LibSegs.Concat(seg));
            AtomicWrite(StagedRoot, seg.Append(r.Id + ".c").ToList(), text);
            // the live file as it is now: publish refuses if it changes before then
            bases[r.Id] = liveExists ? SandboxRules.ShaFile(livePath!) : "";
            rep.Files.Add(new(r.Id, "staged", $"{SandboxRules.FileRel(area, r.Id, RootRel)} sha256 {SandboxRules.Sha(text)[..12]}"));
        }
        WriteJson(MetaFile(area, "layout"), layout);
        WriteJson(MetaFile(area, "base"), bases);
        AtomicWriteMeta(CurrentAreaFile, area + "\n");
        if (rep.Files.Count == 0) rep.Messages.Add("Nothing to stage: no room changed.");
        return rep;
    }

    void AtomicWriteMeta(string file, string text) { EnsureDirChain(StagingRoot, MetaSegs); var tmp = file + ".tmp"; File.WriteAllText(tmp, text); File.Move(tmp, file, true); }

    /// <summary>The external-edit guard: the file Studio loaded must still be exactly what it loaded.</summary>
    static string? Conflict(SandboxRoom r, string stagedPath, string? livePath)
    {
        var stagedExists = File.Exists(stagedPath); var liveExists = livePath != null && File.Exists(livePath);
        switch (r.BaseSource)
        {
            case "staged":
                if (!stagedExists) return "The staged file disappeared since you loaded the area. Reload.";
                if (SandboxRules.ShaFile(stagedPath) != r.BaseHash) return "The staged file changed since you loaded the area (another Studio window or a hand edit). Reload; nothing was overwritten.";
                return null;
            case "live":
                if (stagedExists) return "A staged version appeared since you loaded the area. Reload; nothing was overwritten.";
                if (!liveExists) return "The live file disappeared since you loaded the area. Reload.";
                if (SandboxRules.ShaFile(livePath!) != r.BaseHash) return "The live file changed since you loaded the area. Reload; nothing was overwritten.";
                return null;
            default:
                if (stagedExists || liveExists) return "A file with this room ID appeared since you loaded the area. Reload; nothing was overwritten.";
                return null;
        }
    }

    // ------------------------------------------------------------------ review
    public SandboxReport Review(string area)
    {
        var seg = AreaSegments(area);
        var rep = new SandboxReport { Area = area, Passed = true };
        var stagedDir = Directory.Exists(StagedRoot) ? Under(StagedRoot, seg) : null;
        var sb = new StringBuilder();
        if (stagedDir == null || !Directory.Exists(stagedDir)) { rep.Messages.Add("Nothing is staged for this area."); return rep; }
        foreach (var f in Directory.EnumerateFiles(stagedDir, "*.c").OrderBy(x => x, StringComparer.Ordinal))
        {
            var id = Path.GetFileNameWithoutExtension(f);
            var live = Directory.Exists(LiveRoot) ? Under(LiveRoot, seg.Append(id + ".c")) : null;
            var st = File.ReadAllText(f);
            if (live == null || !File.Exists(live)) { rep.Files.Add(new(SandboxRules.FileRel(area, id, RootRel), "new", $"{st.Split('\n').Length} lines")); sb.Append(UnifiedDiff.Create("", st, "/dev/null", "/" + SandboxRules.FileRel(area, id, RootRel))).Append('\n'); continue; }
            var lv = File.ReadAllText(live);
            if (lv == st) { rep.Files.Add(new(SandboxRules.FileRel(area, id, RootRel), "unchanged", "staged copy equals the live file")); continue; }
            rep.Files.Add(new(SandboxRules.FileRel(area, id, RootRel), "changed", SandboxRules.IsGenerated(lv, out var why) ? "" : "LIVE FILE IS NOT STUDIO-GENERATED: publish will refuse it. " + why));
            sb.Append(UnifiedDiff.Create(lv, st, "/" + SandboxRules.FileRel(area, id, RootRel) + " (live)", "/" + SandboxRules.FileRel(area, id, RootRel) + " (staged)")).Append('\n');
        }
        rep.Diff = sb.ToString();
        return rep;
    }

    /// <summary>Staged files of an area for the isolated load check: (lib-relative file, staged path).</summary>
    public List<(string Rel, string StagedPath, string LogicalPath)> StagedFiles(string area)
    {
        var seg = AreaSegments(area);
        var list = new List<(string, string, string)>();
        if (!Directory.Exists(StagedRoot)) return list;
        var dir = Under(StagedRoot, seg);
        if (!Directory.Exists(dir)) return list;
        foreach (var f in Directory.EnumerateFiles(dir, "*.c").OrderBy(x => x, StringComparer.Ordinal))
        {
            var id = Path.GetFileNameWithoutExtension(f);
            if (!SandboxRules.ValidId(id) || IsLink(f)) continue;
            list.Add((SandboxRules.FileRel(area, id, RootRel), f, Path.Combine(LiveRoot, Path.Combine(seg), id + ".c")));
        }
        return list;
    }

    // ------------------------------------------------------------------ publish (owner-triggered)
    public SandboxReport Publish(string area, string runId)
    {
        var seg = AreaSegments(area);
        var rep = new SandboxReport { Area = area };
        if (IsReview) return Refuse(rep, "Refused: review areas are exported, tested and approved; they are never published or promoted by this verb.");
        if (!RunIdRx.IsMatch(runId ?? "")) return Refuse(rep, "Refused: not a run id.");
        if (!Directory.Exists(LiveRoot)) return Refuse(rep, $"Refused: the sandbox root /{RootRel} does not exist. Use Provision Sandbox Root first; publish never creates it.");
        if (IsLink(LiveRoot)) return Refuse(rep, $"Refused: /{RootRel} is a symbolic link.");

        // 1. the isolated load check: same area, success, and the exact staged files it loaded
        var runDir = Under(RunsDir, new[] { runId! });
        JsonDocument report;
        try { report = JsonDocument.Parse(File.ReadAllText(Path.Combine(runDir, "report.json"))); }
        catch { return Refuse(rep, $"Refused: run {runId} has no readable report."); }
        var root = report.RootElement;
        string Str(string k) => root.TryGetProperty(k, out var v) ? v.ToString() : "";
        if (Str("suite") != CheckSuite) return Refuse(rep, $"Refused: run {runId} is not a {CheckSuite} check.");
        if (Str("status") != "success") return Refuse(rep, $"Refused: run {runId} did not pass (status {Str("status")}).");
        var outText = File.Exists(Path.Combine(runDir, "check.out")) ? File.ReadAllText(Path.Combine(runDir, "check.out")) : "";
        if (!outText.Split('\n').Any(l => l.Trim() == "AREA " + area)) return Refuse(rep, $"Refused: run {runId} checked a different area.");
        var checkedFiles = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match m in Regex.Matches(outText, @"^OVERLAY studio-sandbox (\S+) ([0-9a-f]{64})\s*$", RegexOptions.Multiline)) checkedFiles[m.Groups[1].Value] = m.Groups[2].Value;
        var staged = StagedFiles(area);
        if (staged.Count == 0) return Refuse(rep, "Refused: nothing is staged for this area.");
        var now = staged.ToDictionary(s => s.Rel, s => SandboxRules.ShaFile(s.StagedPath), StringComparer.Ordinal);
        if (now.Count != checkedFiles.Count || now.Any(kv => !checkedFiles.TryGetValue(kv.Key, out var h) || h != kv.Value))
            return Refuse(rep, $"Refused: the staged files changed since run {runId} checked them. Run the isolated load check again.");

        // 2. external-edit guard and ownership of every live target, all before writing anything
        var bases = ReadBase(area);
        var plan = new List<(string Id, string Text)>();
        foreach (var s in staged)
        {
            var id = Path.GetFileNameWithoutExtension(s.StagedPath);
            var text = File.ReadAllText(s.StagedPath);
            if (!SandboxRules.IsGenerated(text, out var w)) return Refuse(rep, $"Refused: staged {s.Rel} is not a valid Studio file. {w}");
            var live = Under(LiveRoot, seg.Append(id + ".c"));
            var liveHash = File.Exists(live) ? SandboxRules.ShaFile(live) : "";
            if (!bases.TryGetValue(id, out var b)) return Refuse(rep, $"Refused: {s.Rel} has no save record. Save it to staging again.");
            if (liveHash != b) return Refuse(rep, $"Refused: the live {s.Rel} changed since it was staged. Reload the area; nothing was overwritten.");
            if (liveHash != "" && !SandboxRules.IsGenerated(File.ReadAllText(live), out var why)) return Refuse(rep, $"Refused: live {s.Rel} is not Studio-generated. {why}");
            if (liveHash == SandboxRules.Sha(text)) { rep.Files.Add(new(s.Rel, "unchanged", "already live")); continue; }
            plan.Add((id, text));
        }

        // 3. write, inside the root only (subdirectories created below it, never the root itself)
        EnsureDirChain(LiveRoot, seg);
        var log = new StringBuilder();
        foreach (var (id, text) in plan)
        {
            var live = Under(LiveRoot, seg.Append(id + ".c"));
            var old = File.Exists(live) ? SandboxRules.ShaFile(live) : "none";
            AtomicWrite(LiveRoot, seg.Append(id + ".c").ToList(), text);
            rep.Files.Add(new(SandboxRules.FileRel(area, id, RootRel), old == "none" ? "published new" : "published changed", $"sha256 {SandboxRules.Sha(text)[..12]}"));
            log.Append($"{DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ} area={area} run={runId} file={SandboxRules.FileRel(area, id, RootRel)} old={old} new={SandboxRules.Sha(text)}\n");
            bases[id] = SandboxRules.Sha(text);
        }
        WriteJson(MetaFile(area, "base"), bases);
        if (log.Length > 0) { EnsureDirChain(StagingRoot, MetaSegs); File.AppendAllText(PublishLog, log.ToString()); }
        rep.Passed = true;
        rep.UpdateCommands = staged.Select(s => "update /" + s.Rel[..^2]).ToList();
        rep.GotoPath = "/" + staged[0].Rel[..^2];
        rep.Messages.Add(plan.Count == 0 ? "Nothing new to publish: every staged file is already live." :
            $"Published {plan.Count} file(s). In the game, type the update commands (Copy Update Commands), then goto. Studio does not reload or restart anything.");
        return rep;
    }

    static SandboxReport Refuse(SandboxReport r, string why) { r.Passed = false; r.Messages.Add(why); return r; }

    // ------------------------------------------------------------------ provisioning the root (owner-triggered)
    /// <summary>Creates exactly lib/domains/sandbox when the owner confirms that exact path. Nothing else.</summary>
    public SandboxReport ProvisionRoot(string confirmedPath)
    {
        var rep = new SandboxReport();
        if (confirmedPath != "/" + RootRel) return Refuse(rep, $"Refused: confirm exactly /{RootRel}.");
        var domains = Path.Combine(LibRoot, "domains");
        if (!Directory.Exists(domains) || IsLink(domains)) return Refuse(rep, "Refused: lib/domains is missing or a symbolic link.");
        if (Directory.Exists(LiveRoot)) { if (IsLink(LiveRoot)) return Refuse(rep, $"Refused: /{RootRel} is a symbolic link."); rep.Passed = true; rep.Messages.Add($"/{RootRel} already exists. Nothing changed."); return rep; }
        if (File.Exists(LiveRoot)) return Refuse(rep, $"Refused: a file is in the way of /{RootRel}.");
        Directory.CreateDirectory(LiveRoot);
        rep.Passed = true; rep.Messages.Add($"Created /{RootRel} (lib/{RootRel}). Nothing else was created.");
        return rep;
    }

    // ------------------------------------------------------------------ 1.1.0 review export (domains/review only)
    /// <summary>Every regular .c file directly in the area folder of the review root, with its sha256, and the
    /// revision: sha256 over "file sha" lines in ordinal order. A symbolic link anywhere refuses.</summary>
    public (string Revision, SortedDictionary<string, string> Files) Revision(string area)
    {
        if (!IsReview) throw new InvalidOperationException("Refused: revisions are for review areas.");
        var seg = AreaSegments(area);
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (!Directory.Exists(LiveRoot)) return ("", files);
        var dir = Under(LiveRoot, seg);
        if (!Directory.Exists(dir)) return ("", files);
        foreach (var f in Directory.EnumerateFileSystemEntries(dir))
        {
            if (IsLink(f)) throw new InvalidOperationException($"Refused: {Path.GetFileName(f)} in /{RootRel}/{area} is a symbolic link.");
            if (!f.EndsWith(".c", StringComparison.Ordinal) || !File.Exists(f)) continue;
            files[SandboxRules.FileRel(area, Path.GetFileNameWithoutExtension(f), RootRel)] = SandboxRules.ShaFile(f);
        }
        return (RevisionOf(files), files);
    }

    public static string RevisionOf(IEnumerable<KeyValuePair<string, string>> files) =>
        files.Any() ? SandboxRules.Sha(string.Concat(files.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + " " + kv.Value + "\n"))) : "";

    /// <summary>What Export to Fedora would do, decided only from the files on Fedora now and the base hashes the
    /// client last saw. Writes nothing. Conflicts (hand-written, edited outside Studio, changed since the
    /// client's base, an ID that already exists) are refused, never overwritten. Files on Fedora that are not
    /// in the project are listed as kept: Studio never deletes.</summary>
    public SandboxReport Preview(SandboxAreaModel req) => Plan(req, out _);

    SandboxReport Plan(SandboxAreaModel req, out List<(string Id, string Text)> writes)
    {
        writes = new();
        var rep = new SandboxReport { Area = req.Area, Passed = true, Features = { "e2", "castle" } };
        var castleInstalled = File.Exists(Path.Combine(LibRoot, CastleRules.LibFile.Replace('/', Path.DirectorySeparatorChar)));
        if (!IsReview) return Refuse(rep, "Refused: Export to Fedora is for the review root only.");
        var seg = AreaSegments(req.Area);
        var area = req.Area;
        rep.Destination = $"/{RootRel}/{area}/";
        rep.RootExists = Directory.Exists(LiveRoot) && !IsLink(LiveRoot);
        if (Directory.Exists(LiveRoot) && IsLink(LiveRoot)) return Refuse(rep, $"Refused: /{RootRel} is a symbolic link.");
        if (!rep.RootExists) { rep.Passed = false; rep.Messages.Add($"The review root /{RootRel} does not exist. Provision Review Root first (owner-confirmed); export never creates it."); }
        var dir = rep.RootExists ? Under(LiveRoot, seg) : null;
        if (dir != null && File.Exists(dir)) return Refuse(rep, $"Refused: a file is in the way of /{RootRel}/{area}.");
        var lines = new List<string> { "root " + RootRel, "area " + area };
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in req.Rooms.OrderBy(r => r.Id, StringComparer.Ordinal))
        {
            var rel = SandboxRules.ValidId(r.Id) ? SandboxRules.FileRel(area, r.Id, RootRel) : r.Id;
            void Out(string outcome, string detail) { rep.Files.Add(new(rel, outcome, detail)); lines.Add($"{outcome} {rel}"); if (outcome is "refused" or "conflict") rep.Passed = false; }
            if (!ids.Add(r.Id)) { Out("refused", "Two rooms with this ID."); continue; }
            if (r.ReadOnly) { if (r.Changed) Out("refused", "Read-only room: " + r.ReadOnlyReason); else Out("read-only", "Not written: " + r.ReadOnlyReason); continue; }
            var problems = r.Preserved != null ? PreservedRules.Problems(area, r, RootRel) : SandboxRules.Problems(area, r, RootRel);
            if (problems.Count > 0) { Out("refused", string.Join(" ", problems)); continue; }
            if (r.Castle && !castleInstalled) { Out("refused", $"A castle room needs {CastleRules.File}.c on Fedora (castle-20261126, installed by the owner); without it the room would not load."); continue; }
            var unresolved = Unresolved(area, r, req);
            if (unresolved.Count > 0) { Out("refused", "Unresolved exit(s): " + string.Join("; ", unresolved) + ". Each leads to a room that is neither in this export nor on Fedora."); continue; }
            var text = r.Preserved != null ? PreservedRules.Generate(area, r, RootRel) : SandboxRules.Generate(area, r, RootRel);
            var sha = SandboxRules.Sha(text);
            var target = dir == null ? null : Under(LiveRoot, seg.Append(r.Id + ".c"));
            var exists = target != null && File.Exists(target);
            if (target != null && Directory.Exists(target)) { Out("conflict", "A folder has this name."); continue; }
            var cur = exists ? SandboxRules.ShaFile(target!) : "";
            if (exists && !SandboxRules.IsGenerated(File.ReadAllText(target!), out var why)) { Out("conflict", why + " Nothing was overwritten."); continue; }
            if (exists && r.Preserved == null && PreservedRules.IsPreservedFile(File.ReadAllText(target!)))
            { Out("conflict", "This file is a copied hand-written room; this Studio version cannot keep its code. Open it with Studio 1.2.0 or later. Nothing was overwritten."); continue; }
            if (exists && r.BaseHash == "") { Out("conflict", "A file with this room ID already exists on Fedora. Open the area from Fedora, or choose another ID. Nothing was overwritten."); continue; }
            if (exists && cur != r.BaseHash && cur != sha) { Out("conflict", "Changed on Fedora since your last export or open (another window or a hand edit). Open the area from Fedora; nothing was overwritten."); continue; }
            if (exists && cur == sha) { Out("unchanged", "already on Fedora"); lines[^1] += " " + sha; continue; }
            Out(exists ? "changed" : "new", (exists ? "" : r.BaseHash != "" ? "Was removed on Fedora; it will be written again. " : "") + $"sha256 {sha[..12]}");
            lines[^1] += $" {cur} {sha}";
            writes.Add((r.Id, text));
        }
        if (dir != null && Directory.Exists(dir))
            foreach (var f in Directory.EnumerateFileSystemEntries(dir).OrderBy(x => x, StringComparer.Ordinal))
            {
                var id = Path.GetFileNameWithoutExtension(f);
                if (IsLink(f)) { rep.Files.Add(new(Path.GetFileName(f), "conflict", "A symbolic link in the area folder: refused.")); rep.Passed = false; lines.Add("link " + Path.GetFileName(f)); continue; }
                if (!f.EndsWith(".c", StringComparison.Ordinal) || ids.Contains(id)) continue;
                rep.Files.Add(new(SandboxRules.ValidId(id) ? SandboxRules.FileRel(area, id, RootRel) : Path.GetFileName(f), "kept", "On Fedora but not in this project: never deleted."));
                lines.Add("kept " + Path.GetFileName(f) + " " + SandboxRules.ShaFile(f));
            }
        if (writes.Count == 0 && rep.Passed) rep.Messages.Add("Nothing to write: every room is already on Fedora as shown.");
        rep.PlanHash = SandboxRules.Sha(string.Join("\n", lines));
        return rep;
    }

    /// <summary>Exits of a room to be written that would not resolve after the export: not a room of this export
    /// (written or already on Fedora) and no such file in the lib. Checked before anything is written.</summary>
    List<string> Unresolved(string area, SandboxRoom r, SandboxAreaModel req)
    {
        var bad = new List<string>();
        var mine = $"/{RootRel}/{area}/";
        foreach (var e in r.Exits.Concat(CastleRules.Ways(r).Select(w => new SandboxExit { Direction = w.Label, Destination = w.Dest })))
        {
            if (!SandboxRules.ValidDestination(e.Destination)) { bad.Add($"{e.Direction} -> {e.Destination}"); continue; }
            if (e.Destination.StartsWith(mine, StringComparison.Ordinal) && e.Destination.Count(c => c == '/') == mine.Count(c => c == '/')
                && req.Rooms.Any(o => !o.ReadOnly && SandboxRules.ValidId(o.Id) && SandboxRules.ObjectPath(area, o.Id, RootRel) == e.Destination)) continue;
            bool exists;
            try { var f = Under(LibRoot, (e.Destination.TrimStart('/') + ".c").Split('/')); exists = File.Exists(f); }
            catch (InvalidOperationException) { exists = false; }
            if (!exists) bad.Add($"{e.Direction} -> {e.Destination}");
        }
        return bad;
    }

    static readonly Regex CopyDirRx = new(@"^domains/[A-Za-z][A-Za-z0-9_]{0,40}(/[A-Za-z0-9_]{1,41}){0,5}$");

    /// <summary>1.2.0: reads (never writes) the room files directly in one existing area folder of the lib, for an
    /// explicit copy into a new review project. Refuses the review and sandbox roots, traversal and any symbolic link;
    /// the folder must already exist. Each .c file becomes a copied room (whole source kept) or, when Studio cannot
    /// read it safely or it is not a room, a read-only entry with the reason.</summary>
    public SandboxAreaModel CopySource(string relDir)
    {
        if (!IsReview) throw new InvalidOperationException("Refused: copies are made into review projects only.");
        if (relDir == null || !CopyDirRx.IsMatch(relDir)) throw new InvalidOperationException("Refused: give an area folder below domains/, for example domains/LoneStar/areas.");
        var low = relDir.ToLowerInvariant();
        if (low == "domains/review" || low.StartsWith("domains/review/") || low == "domains/sandbox" || low.StartsWith("domains/sandbox/"))
            throw new InvalidOperationException("Refused: copy from a hand-written area, not from the review or sandbox roots.");
        var dir = Under(LibRoot, relDir.Split('/'));
        if (!Directory.Exists(dir)) throw new InvalidOperationException($"Refused: /{relDir} is not a folder in the lib.");
        var model = new SandboxAreaModel { Area = "", Root = SandboxRules.ReviewRootRel, RootExists = Directory.Exists(LiveRoot) && !IsLink(LiveRoot),
            Source = new ProjectSource { Kind = "copy", Source = "/" + relDir } };
        foreach (var f in Directory.EnumerateFileSystemEntries(dir).OrderBy(x => x, StringComparer.Ordinal))
        {
            var name = Path.GetFileName(f);
            if (!name.EndsWith(".c", StringComparison.Ordinal)) continue;
            var id = name[..^2]; var origin = $"/{relDir}/{id}";
            if (IsLink(f) || !File.Exists(f)) { model.Rooms.Add(new SandboxRoom { Id = id, Short = id, ReadOnly = true, State = "read-only", ReadOnlyReason = "A symbolic link or not a file: never read." }); continue; }
            if (new FileInfo(f).Length > 512 * 1024) { model.Rooms.Add(new SandboxRoom { Id = id, Short = id, ReadOnly = true, State = "read-only", ReadOnlyReason = "Larger than 512 KB: not copied." }); continue; }
            var text = File.ReadAllText(f);
            if (!SandboxRules.ValidId(id)) { model.Rooms.Add(new SandboxRoom { Id = id, Short = id, ReadOnly = true, State = "read-only", ReadOnlyReason = "The file name is not a valid Studio room ID: not copied." }); continue; }
            var r = PreservedRules.FromSource(id, text, origin, SandboxRules.ShaFile(f));
            model.Rooms.Add(r);
        }
        if (model.Rooms.Count == 0) model.Messages.Add($"/{relDir} has no .c files.");
        return model;
    }

    /// <summary>Owner-confirmed Export to Fedora. Recomputes the plan and refuses unless it is exactly the
    /// plan the owner confirmed (PlanHash), the root exists and nothing conflicts. Writes only the new and
    /// changed generated rooms, below lib/domains/review/&lt;area&gt;/; deletes nothing; never reloads.</summary>
    public SandboxReport Export(SandboxAreaModel req)
    {
        var rep = Plan(req, out var writes);
        if (!IsReview) return rep;
        if (!rep.RootExists) return rep;
        if (!rep.Passed) { rep.Messages.Insert(0, "Export refused: nothing was written."); return rep; }
        if (string.IsNullOrEmpty(req.PlanHash) || req.PlanHash != rep.PlanHash)
            return Refuse(rep, "Refused: Fedora or the project changed since the summary you confirmed. Press Export to Fedora again to see the current summary; nothing was written.");
        var seg = AreaSegments(req.Area);
        EnsureDirChain(LiveRoot, seg);
        var log = new StringBuilder();
        foreach (var (id, text) in writes)
        {
            var target = Under(LiveRoot, seg.Append(id + ".c"));
            var old = File.Exists(target) ? SandboxRules.ShaFile(target) : "none";
            AtomicWrite(LiveRoot, seg.Append(id + ".c").ToList(), text);
            log.Append($"{DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ} area={req.Area} file={SandboxRules.FileRel(req.Area, id, RootRel)} old={old} new={SandboxRules.Sha(text)}\n");
        }
        foreach (var o in rep.Files.ToList())
            if (o.Outcome is "new" or "changed") rep.Files[rep.Files.IndexOf(o)] = o with { Outcome = "exported " + o.Outcome };
        // base hashes for the next export, layout and stable keys for Open from Fedora
        var layout = ReadLayout(req.Area); var keys = ReadKeys(req.Area);
        foreach (var r in req.Rooms.Where(r => SandboxRules.ValidId(r.Id) && !r.ReadOnly))
        {
            var f = Under(LiveRoot, seg.Append(r.Id + ".c"));
            if (File.Exists(f)) rep.Bases[r.Id] = SandboxRules.ShaFile(f);
            layout[r.Id] = new[] { r.X, r.Y, r.Floor };
            if (SandboxRules.ValidKey(r.Key)) keys[r.Id] = r.Key;
        }
        WriteJson(MetaFile(req.Area, "layout"), layout);
        WriteJson(MetaFile(req.Area, "keys"), keys);
        rep.Revision = Revision(req.Area).Revision;
        log.Append($"{DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ} area={req.Area} revision={rep.Revision} written={writes.Count}\n");
        File.AppendAllText(Path.Combine(MetaDir, "export.log"), log.ToString());
        rep.Messages.Add(writes.Count == 0 ? "Nothing new to write; the area on Fedora already matches." :
            $"Exported {writes.Count} file(s) to /{RootRel}/{req.Area}/. This is not approval and not promotion. Next: Test This Area.");
        return rep;
    }

    // ------------------------------------------------------------------ 1.1.0 exact-revision test registration
    public string RegisteredFile => Path.Combine(MetaDir, "registered.json");

    public sealed class Registration
    {
        public string Area { get; set; } = "";
        public string Revision { get; set; } = "";
        public SortedDictionary<string, string> Files { get; set; } = new(StringComparer.Ordinal);
        public string RegisteredUtc { get; set; } = "";
    }

    /// <summary>Records the exact exported revision that the next studio-review check must load. Refuses if the
    /// files on Fedora are no longer that revision, or while a studio-review check is running.</summary>
    public SandboxReport Register(string area, string revision)
    {
        var rep = new SandboxReport { Area = area };
        if (!IsReview) return Refuse(rep, "Refused: registration is for review areas.");
        if (!Regex.IsMatch(revision ?? "", "^[0-9a-f]{64}$")) return Refuse(rep, "Refused: not a revision.");
        var (now, files) = Revision(area);
        if (files.Count == 0) return Refuse(rep, $"Refused: /{RootRel}/{area} has no rooms on Fedora. Export first.");
        if (now != revision) return Refuse(rep, "Refused: the area on Fedora is not the revision you exported (it changed since). Export again, then test.");
        if (ActiveCheck() is { } run) return Refuse(rep, $"Refused: a {ReviewCheckSuite} check is running ({run}). Wait for it to finish.");
        EnsureDirChain(StagingRoot, MetaSegs);
        WriteJson(RegisteredFile, new Registration { Area = area, Revision = revision!, Files = files, RegisteredUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ") });
        rep.Passed = true; rep.Revision = revision!;
        rep.Messages.Add($"Registered revision {revision![..12]} of /{RootRel}/{area} ({files.Count} file(s)) for the isolated test.");
        return rep;
    }

    public Registration? ReadRegistration()
    {
        try { return JsonSerializer.Deserialize<Registration>(File.ReadAllText(RegisteredFile), SandboxRules.Json); } catch { return null; }
    }

    public const string ReviewCheckSuite = "studio-review";

    /// <summary>The id of a running studio-review run whose worker process is alive, else null.</summary>
    public string? ActiveCheck()
    {
        var runs = Path.Combine(MetaDir, "run");
        if (!Directory.Exists(runs)) return null;
        foreach (var d in Directory.EnumerateDirectories(runs))
        {
            try
            {
                using var j = JsonDocument.Parse(File.ReadAllText(Path.Combine(d, "report.json")));
                var r = j.RootElement;
                if (r.GetProperty("status").GetString() != "running") continue;
                if (!r.TryGetProperty("worker_pid", out var pid) || pid.ValueKind != JsonValueKind.Number) return Path.GetFileName(d);
                var cmd = File.Exists($"/proc/{pid.GetInt32()}/cmdline") ? File.ReadAllText($"/proc/{pid.GetInt32()}/cmdline") : "";
                if (cmd.Contains("_worker") && cmd.Contains(Path.GetFileName(d))) return Path.GetFileName(d);
            }
            catch { }
        }
        return null;
    }
}
