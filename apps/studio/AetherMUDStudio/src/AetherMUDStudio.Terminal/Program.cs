using AetherMUDStudio.Core;

namespace AetherMUDStudio.Terminal;

public sealed record Options(string LibRoot, string StagingRoot, string DriverPath, string DriverConfigPath, string RoomPath, bool Check, bool Stage, bool Driver, bool AreaReport, bool ValidateStagedSet,
    string? GridLoad = null, bool GridSave = false, string? GridCheck = null, string? Sandbox = null,
    string? SbLoad = null, bool SbSave = false, string? SbReview = null, string? SbCheck = null, string[]? SbPublish = null, string? SbProvision = null, string[]? Review = null)
{
    public static Options Parse(string[] args)
    {
        var root = FindAetherRoot();
        var lib = Path.Combine(root, "nightmare3_fluffos_v2", "lib");
        var staging = Path.Combine(root, "AetherMUDStudio", "staging");
        var driver = Path.Combine(root, "nightmare3_fluffos_v2", "bin", "driver");
        var config = Path.Combine(root, "nightmare3_fluffos_v2", "bin", "mudos.cfg");
        var room = Path.Combine(lib, "domains", "Praxis", "areas", "splynn", "splynn_entry.c");
        var check = false;
        var stage = false;
        var validateDriver = false;
        var areaReport = false;
        var validateStagedSet = false;
        string? gridLoad = null, gridCheck = null, sandbox = null;
        var gridSave = false;
        string? sbLoad = null, sbReview = null, sbCheck = null, sbProvision = null; string[]? sbPublish = null; var sbSave = false; string[]? review = null;

        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--lib": lib = Next(args, ref index); break;
                case "--staging": staging = Next(args, ref index); break;
                case "--driver": driver = Next(args, ref index); break;
                case "--config": config = Next(args, ref index); break;
                case "--room": room = Next(args, ref index); break;
                case "--check": check = true; break;
                case "--stage": stage = true; break;
                case "--validate-driver": validateDriver = true; break;
                case "--area-report": areaReport = true; break;
                case "--validate-staged-set": validateStagedSet = true; break;
                case "--grid-load": gridLoad = Next(args, ref index); break;
                case "--grid-save": gridSave = true; break;
                case "--grid-check": gridCheck = Next(args, ref index); break;
                case "--sandbox": sandbox = Next(args, ref index); break;
                // 0.8.0 sandbox area editor (tools/studio/area.sh)
                case "--sandbox-load": sbLoad = Next(args, ref index); break;
                case "--sandbox-save": sbSave = true; break;
                case "--sandbox-review": sbReview = Next(args, ref index); break;
                case "--sandbox-check": sbCheck = Next(args, ref index); break;
                case "--sandbox-publish": sbPublish = new[] { Next(args, ref index), Next(args, ref index) }; break;
                case "--sandbox-provision": sbProvision = Next(args, ref index); break;
                // 1.1.0 review export (tools/studio/review.sh): the root domains/review is fixed here, never an argument
                case "--review-load": review = new[] { "load", Next(args, ref index) }; break;
                case "--review-preview": review = new[] { "preview" }; break;
                case "--review-export": review = new[] { "export" }; break;
                case "--review-revision": review = new[] { "revision", Next(args, ref index) }; break;
                case "--review-register": review = new[] { "register", Next(args, ref index), Next(args, ref index) }; break;
                case "--review-check": review = new[] { "check", Next(args, ref index), Next(args, ref index) }; break;
                case "--review-provision": review = new[] { "provision", Next(args, ref index) }; break;
                // 1.2.0: read-only copy of an existing area folder for a new review project
                case "--review-copy-source": review = new[] { "copy-source", Next(args, ref index) }; break;
                case "--help" or "-h":
                    Console.WriteLine(Usage);
                    Environment.Exit(0);
                    break;
                default: throw new ArgumentException($"Unknown argument: {args[index]}");
            }
        }

        return new Options(lib, staging, driver, config, room, check, stage, validateDriver, areaReport, validateStagedSet,
            gridLoad, gridSave, gridCheck, sandbox, sbLoad, sbSave, sbReview, sbCheck, sbPublish, sbProvision, review);
    }

    static string Next(string[] args, ref int index) =>
        ++index < args.Length ? args[index] : throw new ArgumentException($"{args[index - 1]} requires a value.");

    static string FindAetherRoot()
    {
        for (var directory = new DirectoryInfo(Environment.CurrentDirectory); directory is not null; directory = directory.Parent)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "nightmare3_fluffos_v2"))
                && File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
                return directory.FullName;
        }
        throw new InvalidOperationException("Run from the AetherMUD workspace or pass --lib, --staging, --driver, and --config.");
    }

    public const string Usage = """
        AetherMUD Studio

        Usage: AetherMUDStudio.Terminal [--room <room.c>] [--lib <lib>] [--staging <dir>]
                                      [--driver <driver>] [--config <mudos.cfg>]
                                      [--check] [--stage] [--validate-driver] [--area-report] [--validate-staged-set]

          --check             Parse, generate, and statically validate without writing.
          --stage             Save the generated room only below the staging root.
          --validate-driver   Copy the source lib to a disposable sandbox and preload the staged room.
          --area-report       Load the entire Splynn area and print graph and parse diagnostics.
          --validate-staged-set  Preload every already-staged Splynn room in one isolated driver sandbox.
          --grid-load <area>  Print the grid editor JSON for a lib-relative area directory.
          --grid-save         Read grid editor JSON on stdin; stage new/changed rooms; print the report JSON.
          --grid-check <area> Static check + isolated driver load of the area's staged rooms
                              (RESULT/SUMMARY lines; run it through tools/testsuite/run_suite.py).
          --sandbox <dir>     Parent directory for the --grid-check driver sandbox.

        The editor never writes to the configured source lib or uses its live driver configuration.
        --room, area load, and staging all require paths under the configured --lib root.
        """;
}

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        try
        {
            var options = Options.Parse(args);
            var workspace = new StudioWorkspace(options.LibRoot, options.StagingRoot, options.DriverPath, options.DriverConfigPath);
            var sb = new SandboxService(options.LibRoot, options.StagingRoot);
            string J(object o) => System.Text.Json.JsonSerializer.Serialize(o, SandboxRules.Json);
            if (options.SbLoad is not null) { Console.WriteLine(J(sb.Load(options.SbLoad))); return 0; }
            if (options.SbSave)
            {
                var input = Console.In.ReadToEnd();
                if (input.Length > 2_000_000) throw new InvalidOperationException("Refused: request larger than 2 MB.");
                var req = System.Text.Json.JsonSerializer.Deserialize<SandboxAreaModel>(input, SandboxRules.Json) ?? throw new InvalidOperationException("Empty request.");
                var r = sb.Save(req); Console.WriteLine(J(r)); return r.Passed ? 0 : 3;
            }
            if (options.SbReview is not null) { Console.WriteLine(J(sb.Review(options.SbReview))); return 0; }
            if (options.SbPublish is not null) { var r = sb.Publish(options.SbPublish[0], options.SbPublish[1]); Console.WriteLine(J(r)); return r.Passed ? 0 : 3; }
            if (options.SbProvision is not null) { var r = sb.ProvisionRoot(options.SbProvision); Console.WriteLine(J(r)); return r.Passed ? 0 : 3; }
            if (options.SbCheck is not null) return await SandboxCheck(workspace, sb, options.SbCheck, options.Sandbox);
            if (options.Review is not null) return await ReviewVerb(workspace, options);
            if (options.GridLoad is not null)
                return GridLoad(workspace, options.GridLoad);
            if (options.GridSave)
                return GridSave(workspace);
            if (options.GridCheck is not null)
                return await GridCheck(workspace, options.GridCheck, options.Sandbox);
            if (options.AreaReport)
                return RunAreaReport(workspace);
            if (options.ValidateStagedSet)
                return await ValidateStagedSet(workspace);
            if (options.Check || options.Stage || options.Driver)
                return await RunHeadless(options, workspace);
            new StudioApp(workspace).Run();
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 2;
        }
    }

    static async Task<int> RunHeadless(Options options, StudioWorkspace workspace)
    {
        // Enforce the configured mudlib read boundary before any file contents are opened.
        _ = workspace.RelativeToLib(options.RoomPath);
        var room = LpcRoomParser.Parse(options.RoomPath);
        Console.WriteLine($"Room: {room.SourcePath}");
        Console.WriteLine($"Parse: {room.State}");
        foreach (var note in room.Notes) Console.WriteLine($"Note: {note}");
        if (!room.CanGenerate) return 2;

        var generated = LpcRoomGenerator.Generate(room);
        var validation = new RoomValidator(workspace).Validate(room, generated);
        foreach (var message in validation.Messages)
            Console.WriteLine($"{(message.IsError ? "ERROR" : "WARN")} {message.Code}: {message.Text}");
        if (!validation.Passed) return 2;
        Console.WriteLine("Static validation: PASSED");

        string? staged = null;
        if (options.Stage || options.Driver)
        {
            staged = new StageStore(workspace).Save(room, generated).Path;
            Console.WriteLine($"Staged: {staged}");
        }
        if (options.Driver)
        {
            var result = await new DriverValidator(workspace).ValidateAsync(room, staged!, TimeSpan.FromSeconds(60), CancellationToken.None);
            Console.WriteLine(result.Summary);
            return result.Passed ? 0 : 2;
        }
        return 0;
    }

    static int RunAreaReport(StudioWorkspace workspace)
    {
        var root = Path.Combine(workspace.LibRoot, "domains", "Praxis", "areas", "splynn");
        var area = new AreaLoader(workspace).Load(root);
        Console.WriteLine($"Splynn area: {area.Rooms.Count} rooms; parsed {area.Parsed}; partial {area.Partial}; unsupported {area.Unsupported}; failed {area.Failed}; errors {area.Errors}.");
        foreach (var room in area.Rooms)
        {
            var diagnostics = area.Diagnostics[room.ObjectPath];
            Console.WriteLine($"{room.ObjectPath}: {room.Document.State}; exits {room.Document.Exits.Count}; callback {room.Document.Exits.Count(exit => exit.Kind == ExitKind.CallbackBearing)}; transitions {room.Document.ExitTransitions.Count}; init-actions {room.Document.InitActions.Count}; npcs {room.Document.Spawns.Count}; items {room.Document.Items.Count}; preserved {room.Document.SourcePreserved.Count}; issues {diagnostics.Count}; stage {(room.Document.CanGenerate ? "eligible when changed" : "not supported")}.");
            foreach (var diagnostic in diagnostics)
                Console.WriteLine($"  {(diagnostic.IsError ? "ERROR" : "WARN")} {diagnostic.Code}: {diagnostic.Text}");
        }
        return area.Errors == 0 ? 0 : 2;
    }

    static async Task<int> ValidateStagedSet(StudioWorkspace workspace)
    {
        var root = Path.Combine(workspace.LibRoot, "domains", "Praxis", "areas", "splynn");
        var area = new AreaLoader(workspace).Load(root);
        var staged = new StageStore(workspace).ListStagedRooms(area.Rooms.Select(room => room.Document));
        if (staged.Count == 0)
        {
            Console.Error.WriteLine("No staged Splynn rooms found.");
            return 2;
        }
        var result = await new DriverValidator(workspace).ValidateAsync(
            staged.Select(room => new DriverValidationTarget(room.Room, room.Stage.Path)).ToList(),
            TimeSpan.FromSeconds(60), CancellationToken.None);
        Console.WriteLine(result.Summary);
        foreach (var item in result.Rooms.Select((room, index) => (room, index)))
            Console.WriteLine($"{(item.room.Passed ? "PASS" : "FAIL")} {staged[item.index].Room.SourcePath}: {item.room.Summary}");
        return result.Passed ? 0 : 2;
    }

    static int GridLoad(StudioWorkspace workspace, string area)
    {
        var grid = new GridAreaService(workspace).Load(area);
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(grid, GridAreaService.Json));
        return 0;
    }

    static int GridSave(StudioWorkspace workspace)
    {
        var input = Console.In.ReadToEnd();
        if (input.Length > 2_000_000) throw new InvalidOperationException("Refused: request larger than 2 MB.");
        var request = System.Text.Json.JsonSerializer.Deserialize<GridArea>(input, GridAreaService.Json)
            ?? throw new InvalidOperationException("Empty grid request.");
        var report = new GridAreaService(workspace).Save(request);
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(report, GridAreaService.Json));
        return report.Passed ? 0 : 3;
    }

    /// <summary>RESULT/SUMMARY output for suite "studio-area": the staged sandbox rooms of one area, static
    /// checks, then one isolated driver copy with them overlaid and preloaded. AREA and OVERLAY lines record
    /// exactly what was checked; publish accepts only these files with these hashes.</summary>
    static async Task<int> SandboxCheck(StudioWorkspace workspace, SandboxService sb, string area, string? sandbox)
    {
        var files = sb.StagedFiles(area);
        Console.WriteLine($"AREA {area}");
        Console.WriteLine($"PLAN {files.Count * 2 + 1}");
        var passed = 0; var total = 0;
        void R(bool ok, string name, string detail) { total++; if (ok) passed++; Console.WriteLine($"RESULT {(ok ? "PASS" : "FAIL")} {name} :: {detail.Replace("\n", " | ")}"); }
        foreach (var f in files) Console.WriteLine($"OVERLAY studio-sandbox {f.Rel} {SandboxRules.ShaFile(f.StagedPath)}");
        R(files.Count > 0, $"area /{SandboxRules.RootRel}/{area} has staged rooms to check", $"{files.Count} staged room(s)");
        var targets = new List<DriverValidationTarget>();
        var objects = files.Select(f => "/" + f.Rel[..^2]).ToHashSet(StringComparer.Ordinal);
        var validator = new RoomValidator(workspace) { ExtraObjects = objects };
        foreach (var f in files)
        {
            var text = File.ReadAllText(f.StagedPath);
            var gen = SandboxRules.IsGenerated(text, out var why);
            var doc = LpcRoomParser.ParseText(f.LogicalPath, text);
            var v = validator.Validate(doc, text);
            R(gen && v.Passed && doc.State == ParseState.ParsedSuccessfully, $"static: /{f.Rel[..^2]} is a valid Studio room",
                (gen ? "" : why + " ") + $"state {doc.State}; " + string.Join(" ", v.Messages.Select(m => $"{(m.IsError ? "ERROR" : "WARN")} {m.Code}: {m.Text}")));
            targets.Add(new DriverValidationTarget(doc, f.StagedPath));
        }
        if (targets.Count > 0)
        {
            var result = await new DriverValidator(workspace) { SandboxParent = sandbox }.ValidateAsync(targets, TimeSpan.FromSeconds(60), CancellationToken.None);
            for (var i = 0; i < targets.Count; i++)
                R(result.Rooms[i].Passed, $"driver: /{files[i].Rel[..^2]} loads in the isolated driver copy",
                    result.Rooms[i].Summary + (result.Rooms[i].ErrorLogs.Count > 0 ? " Errors: " + string.Join(" || ", result.Rooms[i].ErrorLogs).Trim() : ""));
        }
        Console.WriteLine($"SUMMARY check {passed} / {total}");
        return passed == total ? 0 : 3;
    }

    static SandboxAreaModel ReadRequest()
    {
        var input = Console.In.ReadToEnd();
        if (input.Length > 4_000_000) throw new InvalidOperationException("Refused: request larger than 4 MB.");
        return System.Text.Json.JsonSerializer.Deserialize<SandboxAreaModel>(input, SandboxRules.Json) ?? throw new InvalidOperationException("Empty request.");
    }

    /// <summary>1.1.0 review verbs. The service is always constructed with the fixed review root.</summary>
    static async Task<int> ReviewVerb(StudioWorkspace workspace, Options o)
    {
        var rv = new SandboxService(o.LibRoot, o.StagingRoot, SandboxRules.ReviewRootRel);
        string J(object x) => System.Text.Json.JsonSerializer.Serialize(x, SandboxRules.Json);
        var a = o.Review!;
        switch (a[0])
        {
            case "load": Console.WriteLine(J(rv.Load(a[1]))); return 0;
            case "preview": { var r = rv.Preview(ReadRequest()); Console.WriteLine(J(r)); return 0; }
            case "export": { var r = rv.Export(ReadRequest()); Console.WriteLine(J(r)); return r.Passed ? 0 : 3; }
            case "revision": { var (rev, files) = rv.Revision(a[1]); Console.WriteLine(J(new { area = a[1], revision = rev, files })); return 0; }
            case "register": { var r = rv.Register(a[1], a[2]); Console.WriteLine(J(r)); return r.Passed ? 0 : 3; }
            case "provision": { var r = rv.ProvisionRoot(a[1]); Console.WriteLine(J(r)); return r.Passed ? 0 : 3; }
            case "check": return await ReviewCheck(workspace, rv, a[1], a[2], o.Sandbox);
            case "copy-source":
                try { Console.WriteLine(J(rv.CopySource(a[1]))); return 0; }
                catch (InvalidOperationException e) { Console.WriteLine(J(new { error = e.Message })); return 2; }
            default: throw new ArgumentException("unknown review verb");
        }
    }

    /// <summary>RESULT/SUMMARY output for suite "studio-review": the exact registered revision of one review
    /// area. The files must equal the registration before and after the isolated driver load; every .c file
    /// of the area (Studio-generated or not) is loaded in a disposable copy of the lib. REVISION and OVERLAY
    /// lines record what was tested. Nothing in the lib or the live game is written.</summary>
    static async Task<int> ReviewCheck(StudioWorkspace workspace, SandboxService rv, string area, string revision, string? sandbox)
    {
        var reg = rv.ReadRegistration();
        var (now, files) = rv.Revision(area);
        Console.WriteLine($"AREA {area}");
        Console.WriteLine($"REVISION {revision}");
        Console.WriteLine($"PLAN {files.Count * 2 + 2}");
        var passed = 0; var total = 0;
        void R(bool ok, string name, string detail) { total++; if (ok) passed++; Console.WriteLine($"RESULT {(ok ? "PASS" : "FAIL")} {name} :: {detail.Replace("\n", " | ")}"); }
        foreach (var kv in files) Console.WriteLine($"OVERLAY studio-review {kv.Key} {kv.Value}");
        var regOk = reg != null && reg.Area == area && reg.Revision == revision && now == revision &&
                    reg.Files.Count == files.Count && reg.Files.All(kv => files.TryGetValue(kv.Key, out var h) && h == kv.Value);
        R(regOk, $"R01 revision {revision} of /{SandboxRules.ReviewRootRel}/{area} is exactly the registered export",
            reg == null ? "nothing registered" : $"registered {reg.Area} {reg.Revision[..Math.Min(12, reg.Revision.Length)]}, on Fedora now {(now == "" ? "no files" : now[..12])}, {files.Count} file(s)");
        var targets = new List<DriverValidationTarget>();
        var rels = files.Keys.ToList();
        if (regOk)
        {
            var objects = rels.Select(f => "/" + f[..^2]).ToHashSet(StringComparer.Ordinal);
            var validator = new RoomValidator(workspace) { ExtraObjects = objects };
            foreach (var rel in rels)
            {
                var path = Path.Combine(workspace.LibRoot, rel);
                var text = File.ReadAllText(path);
                var gen = SandboxRules.IsGenerated(text, out var why);
                var doc = LpcRoomParser.ParseText(path, text);
                var v = validator.Validate(doc, text);
                R(v.Passed, $"static: /{rel[..^2]} {(gen ? "(Studio room)" : "(not Studio-generated, read-only in Studio)")} validates",
                    $"state {doc.State}; " + string.Join(" ", v.Messages.Select(m => $"{(m.IsError ? "ERROR" : "WARN")} {m.Code}: {m.Text}")));
                targets.Add(new DriverValidationTarget(doc, path));
            }
            var result = await new DriverValidator(workspace) { SandboxParent = sandbox }.ValidateAsync(targets, TimeSpan.FromSeconds(60), CancellationToken.None);
            for (var i = 0; i < targets.Count; i++)
                R(result.Rooms[i].Passed, $"driver: /{rels[i][..^2]} loads in the isolated driver copy",
                    result.Rooms[i].Summary + (result.Rooms[i].ErrorLogs.Count > 0 ? " Errors: " + string.Join(" || ", result.Rooms[i].ErrorLogs).Trim() : ""));
        }
        else
            foreach (var rel in rels)
            {
                R(false, $"static: /{rel[..^2]} validates", "not run: the files are not the registered revision");
                R(false, $"driver: /{rel[..^2]} loads in the isolated driver copy", "not run: the files are not the registered revision");
            }
        var (after, _) = rv.Revision(area);
        R(regOk && after == revision, "R02 the area did not change while it was tested", after == revision ? "unchanged" : "CHANGED during the test: this result does not describe any single revision");
        Console.WriteLine($"SUMMARY check {passed} / {total}");
        return passed == total && total == files.Count * 2 + 2 ? 0 : 3;
    }

    /// <summary>RESULT/SUMMARY output for tools/testsuite/run_suite.py (suite "studio-grid").</summary>
    static async Task<int> GridCheck(StudioWorkspace workspace, string area, string? sandbox)
    {
        var service = new GridAreaService(workspace);
        var targets = service.StagedTargets(area);
        var objects = targets.Select(t => "/" + Path.ChangeExtension(workspace.RelativeToLib(t.Room.SourcePath), null)!.Replace('\\', '/')).ToList();
        Console.WriteLine($"PLAN {targets.Count * 2 + 1}");
        void Rec(bool ok, string name, string detail) =>
            Console.WriteLine($"RESULT {(ok ? "PASS" : "FAIL")} {name} :: {detail.Replace("\n", " | ")}");
        var passed = 0; var total = 0;
        void R(bool ok, string name, string detail) { total++; if (ok) passed++; Rec(ok, name, detail); }
        R(targets.Count > 0, $"area /{area} has staged rooms to check", $"{targets.Count} staged room(s) under {Path.Combine(workspace.StagingRoot, "lib", area)}");
        var validator = new RoomValidator(workspace) { ExtraObjects = new HashSet<string>(objects, StringComparer.Ordinal) };
        for (var i = 0; i < targets.Count; i++)
        {
            var v = validator.Validate(targets[i].Room, File.ReadAllText(targets[i].StagedPath));
            var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(targets[i].StagedPath)))[..12];
            R(v.Passed && targets[i].Room.CanGenerate, $"static: {objects[i]} parses and validates",
                $"sha256 {hash}; state {targets[i].Room.State}; " + string.Join(" ", v.Messages.Select(m => $"{(m.IsError ? "ERROR" : "WARN")} {m.Code}: {m.Text}")));
        }
        if (targets.Count > 0)
        {
            var result = await new DriverValidator(workspace) { SandboxParent = sandbox }
                .ValidateAsync(targets, TimeSpan.FromSeconds(60), CancellationToken.None);
            for (var i = 0; i < targets.Count; i++)
            {
                var r = result.Rooms[i];
                R(r.Passed, $"driver: {objects[i]} loads in the isolated driver copy",
                    r.Summary + (r.ErrorLogs.Count > 0 ? " Errors: " + string.Join(" || ", r.ErrorLogs).Trim() : ""));
            }
        }
        Console.WriteLine($"SUMMARY check {passed} / {total}");
        return passed == total ? 0 : 3;
    }
}
