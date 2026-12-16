using System.Text.Json;
using System.Text.Json.Nodes;
using AetherMUDStudio.Core;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

namespace AetherMUDStudio.Desktop;

/// <summary>Scripted runner for the window self-test: answers like run_suite.py (start-exclusive refuses while
/// any run is active), starts nothing real.</summary>
sealed class AreaFakeRunner : IQueueRunner
{
    public readonly List<(string Id, string Suite, string Status, string Revision, string Area, string FailDetail)> Runs = new();
    public List<string> Starts { get; } = new();
    public int MaxConcurrent { get; private set; }
    public Func<(string Area, string Revision)> Registered = () => ("", "");
    int _n;
    static RunnerReply Ok(JsonNode n, int code = 0) => new(true, code, n.ToJsonString(), "");
    public void Other(string suite) => Runs.Add(($"suite-20261124-2100{_n:D2}-{_n++:x6}", suite, "running", "", "", ""));
    public void Finish(string suite, string status, string failDetail = "")
    { var i = Runs.FindLastIndex(r => r.Suite == suite && r.Status == "running"); Runs[i] = Runs[i] with { Status = status, FailDetail = failDetail }; }
    public Task<RunnerReply> StartExclusive(string suite)
    {
        if (Runs.FirstOrDefault(r => r.Status == "running") is { Id: not null } a && a.Id != null)
            return Task.FromResult(Ok(new JsonObject { ["error"] = $"suite '{a.Suite}' is already running as {a.Id}", ["active_run"] = a.Id, ["active_suite"] = a.Suite }, 3));
        var (area, rev) = Registered();
        var id = $"suite-20261124-2200{_n:D2}-{_n++:x6}"; Starts.Add(suite);
        Runs.Add((id, suite, "running", rev, area, ""));
        MaxConcurrent = Math.Max(MaxConcurrent, Runs.Count(r => r.Status == "running"));
        return Task.FromResult(Ok(new JsonObject { ["run_id"] = id, ["status"] = "running" }));
    }
    JsonObject Report((string Id, string Suite, string Status, string Revision, string Area, string FailDetail) r)
    {
        var results = new JsonArray(new JsonObject { ["name"] = $"R01 revision {r.Revision} of /domains/review/{r.Area} is exactly the registered export", ["passed"] = true, ["detail"] = "ok" });
        if (r.Status != "running")
            results.Add(new JsonObject { ["name"] = "driver: /domains/review/mill/room_1 loads in the isolated driver copy", ["passed"] = r.Status == "success", ["detail"] = r.FailDetail });
        return new JsonObject { ["run_id"] = r.Id, ["suite"] = r.Suite, ["status"] = r.Status, ["elapsed_s"] = 40,
            ["modes"] = new JsonArray(new JsonObject { ["mode"] = "check", ["status"] = r.Status, ["results"] = results }) };
    }
    public Task<RunnerReply> Status(string runId) => Task.FromResult(Ok(Report(Runs.Single(r => r.Id == runId))));
    public Task<RunnerReply> Active() => Task.FromResult(Ok(new JsonArray(Runs.Where(r => r.Status == "running").Select(r => (JsonNode)new JsonObject { ["run_id"] = r.Id, ["suite"] = r.Suite }).ToArray())));
    public Task<RunnerReply> Latest(string suite) => Task.FromResult(Ok(new JsonArray(Runs.Where(r => r.Suite == suite).TakeLast(1).Select(r => (JsonNode)new JsonObject { ["run_id"] = r.Id, ["status"] = r.Status }).ToArray())));
    public Task<RunnerReply> Deliver(string runId) => Task.FromResult(Ok(new JsonObject { ["run_id"] = runId, ["state"] = "saved", ["path"] = "/home/thurtea/servers/am/test-reports/runs/" + runId }));
    public Task<RunnerReply> DeliverQueue(string payload) => Task.FromResult(Ok(new JsonObject()));
    public Task<RunnerReply> Requests() => Task.FromResult(Ok(new JsonArray()));
}

/// <summary>Fedora stand-in for the window self-test: the real review and sandbox services on a disposable
/// lib, called in-process with the same JSON the SSH entry points use; run information from the fake runner.</summary>
sealed class LocalReviewRemote(SandboxService review, SandboxService sandbox, AreaFakeRunner runner) : IReviewRemote
{
    public int Previews, Exports;
    static RemoteResult J(object o, bool ok = true) => new(ok ? 0 : 3, JsonSerializer.Serialize(o, SandboxRules.Json), "", RemoteFailure.None, "");
    static RemoteResult R(RunnerReply r) => new(r.ExitCode, r.Stdout, "", RemoteFailure.None, r.Message);
    static SandboxAreaModel M(string json) => JsonSerializer.Deserialize<SandboxAreaModel>(json, SandboxRules.Json)!;
    public Task<RemoteResult> Load(string area) => Task.FromResult(J(review.Load(area)));
    public Task<RemoteResult> Preview(string json) { Previews++; return Task.FromResult(J(review.Preview(M(json)))); }
    public Task<RemoteResult> Export(string json) { Exports++; var r = review.Export(M(json)); return Task.FromResult(J(r, r.Passed)); }
    public Task<RemoteResult> Register(string area, string rev) { var r = review.Register(area, rev); return Task.FromResult(J(r, r.Passed)); }
    public Task<RemoteResult> ProvisionRoot() { var r = review.ProvisionRoot("/domains/review"); return Task.FromResult(J(r, r.Passed)); }
    public Task<RemoteResult> SandboxLoad(string area) => Task.FromResult(J(sandbox.Load(area)));
    public Task<RemoteResult> CopySource(string dir)
    {
        try { return Task.FromResult(J(review.CopySource(dir))); }
        catch (InvalidOperationException e) { return Task.FromResult(J(new { error = e.Message }, false)); }
    }
    public Task<RemoteResult> ListAreas() => Task.FromResult(J(new { areas = LibraryAreas.Scan(review.LibRoot).Select(e => new { dir = e.Folder, files = e.Files }) }));
    public async Task<RemoteResult> Latest(string suite) => R(await runner.Latest(suite));
    public async Task<RemoteResult> Status(string runId) => R(await runner.Status(runId));
    public Task<RemoteResult> Handoff(string runId) => Task.FromResult(new RemoteResult(0,
        $"Run {runId}: studio-review.\nFAIL driver load. Log mentions /home/thurtea/servers/am/nightmare3_fluffos_v2/lib/secure/save/users/c/cmb.o and the room file.", "", RemoteFailure.None, ""));
    public Task<RemoteResult> Staff(string verb, string json) => Task.FromResult(new RemoteResult(2, "{\"ok\":false,\"error\":\"not used\"}", "", RemoteFailure.None, ""));
}

/// <summary>Window self-test of the Area Editor (--selftest-shell; offline, disposable files, no SSH, no
/// gameplay suite).</summary>
static class AuthoringSelfTest
{
    public static async Task<List<(string, bool, string)>> Run(MainWindow w, AreaAuthoringView v, Func<string, Task> snap, Func<Control, bool> inside)
    {
        var res = new List<(string, bool, string)>();
        try { await Body(res, w, v, snap, inside); }
        catch (Exception e) { res.Add(("U99 the Area Editor self-test ran to the end", false, e.GetType().Name + ": " + e.Message)); }
        return res;
    }

    static async Task Body(List<(string, bool, string)> res, MainWindow w, AreaAuthoringView v, Func<string, Task> snap, Func<Control, bool> inside)
    {
        void Check(string n, bool ok, string d = "") => res.Add((n, ok, d));
        // The staff checks already ran against the real rank gate. These area checks use the tools.
        var tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ams-area-selftest-" + Guid.NewGuid().ToString("N")[..8]);
        var lib = System.IO.Path.Combine(tmp, "lib"); var stg = System.IO.Path.Combine(tmp, "staging"); var drafts = System.IO.Path.Combine(tmp, "drafts");
        Directory.CreateDirectory(System.IO.Path.Combine(lib, "domains", "Praxis")); Directory.CreateDirectory(stg);
        v.AllowCreation = () => true;
        v.RefreshAccess();
        // 1.2.0: export refuses unresolved exits, so the room U07 links to exists in this lib, as it does in the real one
        File.WriteAllText(System.IO.Path.Combine(lib, "domains", "Praxis", "n_centre1.c"), "#include <std.h>\ninherit ROOM;\nvoid create() { ::create(); set_short(\"Centre\"); set_long(\"Stub.\\n\"); }\n");
        // 1.2.0: a small hand-written area for Copy Existing Area (U23)
        var oldDir = System.IO.Path.Combine(lib, "domains", "Old", "areas"); Directory.CreateDirectory(oldDir);
        File.WriteAllText(System.IO.Path.Combine(oldDir, "gate.c"), "#include <std.h>\n#define NPC \"/domains/Old/npcs/\"\ninherit ROOM;\nvoid create() {\n    ::create();\n    set_property(\"light\", 3);\n    set_short(\"Old gate\");\n    set_long(\"A gate.\\n\");\n    set_exits( ([ \"north\" : \"/domains/Old/areas/hall\", \"west\" : \"/domains/Praxis/n_centre1\" ]) );\n    set_smell(\"default\", \"Rust.\");\n}\nvoid reset() {\n    ::reset();\n    if(!present(\"guard\")) clone_object(NPC + \"guard\")->move(this_object());\n}\n");
        File.WriteAllText(System.IO.Path.Combine(oldDir, "hall.c"), "#include <std.h>\ninherit ROOM;\nvoid create() {\n    ::create();\n    set_short(\"Old hall\");\n    set_long(\"A hall.\\n\");\n    if (random(2)) set_exits( ([ \"south\" : \"/domains/Old/areas/gate\" ]) );\n}\n");
        var oldBefore = string.Join(",", Directory.EnumerateFiles(oldDir).OrderBy(x => x).Select(SandboxRules.ShaFile));
        var review = new SandboxService(lib, stg, SandboxRules.ReviewRootRel);
        var sandbox = new SandboxService(lib, stg);
        sandbox.ProvisionRoot("/domains/sandbox");
        var sbDir = System.IO.Path.Combine(lib, "domains", "sandbox", "oldyard"); Directory.CreateDirectory(sbDir);
        var yard = new SandboxRoom { Id = "yard", Short = "A yard", Long = "A muddy yard.", Exits = { new SandboxExit { Direction = "north", Destination = "/domains/sandbox/oldyard/barn" } } };
        File.WriteAllText(System.IO.Path.Combine(sbDir, "yard.c"), SandboxRules.Generate("oldyard", yard));
        File.WriteAllText(System.IO.Path.Combine(sbDir, "barn.c"), "#include <std.h>\ninherit ROOM;\nvoid create() { ::create(); set_short(\"Barn\"); set_long(\"Hand.\\n\"); }\n");
        string Hash(string dir) => string.Join(",", Directory.EnumerateFiles(dir).OrderBy(x => x).Select(SandboxRules.ShaFile));
        var sandboxBefore = Hash(sbDir);
        var runner = new AreaFakeRunner();
        runner.Registered = () => review.ReadRegistration() is { } g ? (g.Area, g.Revision) : ("", "");
        var remote = new LocalReviewRemote(review, sandbox, runner);
        v.UseOffline(() => remote, () => runner, drafts);
        v.AutoConfirm = (_, _) => true;
        v.AutoAsk = _ => new[] { "oldyard", "yard_copy" };
        string shown = "";
        v.ShowReportOverride = (_, t) => { shown = t; return Task.CompletedTask; };
        async Task Click(string text) { var b = v.AllButtons.First(x => x.Content?.ToString() == text); b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(150); }
        Button B(string text) => v.AllButtons.First(x => x.Content?.ToString() == text);
        SandboxRoom R(string id) => v.Draft!.Model.Rooms.Single(r => r.Id == id);
        await Task.Delay(200);

        Check("U01 with no area open the page shows Create an Area (name, ID, destination, Create Area) and secondary Open Draft and Copy from Sandbox; the editor is hidden",
            v.StartVisible && !v.EditorVisible && v.AllButtons.Any(b => b.Content?.ToString() == "Open Draft" && b.IsEffectivelyVisible) &&
            v.AllButtons.Any(b => b.Content?.ToString() == "Copy from Sandbox..." && b.IsEffectivelyVisible) && !v.CreateButton.IsEnabled && v.StartWhy.Contains("Type a name"), v.StartWhy);
        await snap("area-0-start");
        v.TestSetName("The Old Mill!");
        var suggested = v.TestId; var dest = v.StartDestination; var okNow = v.CreateButton.IsEnabled;
        v.TestSetArea("Old Mill");
        var badWhy = v.StartWhy; var badDisabled = !v.CreateButton.IsEnabled;
        v.TestSetArea("mill");
        Check("U02 the ID is suggested from the name and editable; the destination preview follows it; an invalid ID disables Create Area with the reason inline",
            suggested == "the_old_mill" && dest == "/domains/review/the_old_mill/" && okNow && badDisabled && badWhy.Contains("must start with a lowercase letter") &&
            v.StartDestination == "/domains/review/mill/" && v.CreateButton.IsEnabled, $"{suggested} | {dest} | {badWhy}");
        await Click("Create Area");
        Check("U03 Create Area opens the grid at once with Paint Rooms selected and the hint 'Click or drag on the grid to create rooms'; the draft is saved in the existing format",
            v.EditorVisible && !v.StartVisible && v.PaintSelected && v.HintText.StartsWith("Click or drag on the grid to create rooms") && v.Draft!.Model.Name == "The Old Mill!" &&
            File.Exists(System.IO.Path.Combine(drafts, "mill.area.json")), v.HintText);
        await snap("area-1-created");

        v.PressCell(0, 0); v.ReleaseCell(0, 0);
        v.PressCell(1, 0); v.DragCell(2, 0); v.DragCell(3, 0); v.ReleaseCell(3, 0);
        var afterPaint = v.Draft.Model.Rooms.Count; var noInferred = v.Draft.Model.Rooms.All(r => r.Exits.Count == 0);
        v.UndoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(50); var afterUndo = v.Draft.Model.Rooms.Count;
        v.RedoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(50);
        Check("U04 a click and a three-cell drag create four rooms (one undo step for the drag); adjacent rooms get no exit by themselves",
            afterPaint == 4 && noInferred && afterUndo == 1 && v.Draft.Model.Rooms.Count == 4, $"{afterPaint} {afterUndo}");
        v.Select(R("room_2")); var describeHint = v.HintText;
        v.Select(null); var selectHint = v.HintText;
        v.ToggleHints(); var hidden = v.HintText == "" && B("Show hints").IsVisible; v.ToggleHints();
        Check("U05 hints follow the work: a selected unfinished room says to describe it; with nothing selected, select a room or Connect; hints can be hidden and shown",
            describeHint.StartsWith("Describe room_") && selectHint.StartsWith("Select a room to describe it, or use Connect") && hidden && v.HintText != "", describeHint + " | " + selectHint);
        v.TestAutoJoin(true); v.PressCell(0, 1); v.DragCell(1, 1); v.ReleaseCell(1, 1); v.TestAutoJoin(false);
        var key4 = R("room_4").Key;
        v.TestSetTool("select"); v.PressCell(3, 0); v.ReleaseCell(5, 2);
        v.TestSetTool("connect"); v.TestTwoWay(false); v.PressCell(1, 0); v.PressCell(2, 0);
        var dashed = v.Map.Children.OfType<Line>().Any(l => (l.Tag as string) == "one-way");
        v.TestTwoWay(true); v.PressCell(2, 0); v.PressCell(1, 0);
        v.TestSetTool("paint"); v.TestSetFloor(1); v.PressCell(0, 0); v.ReleaseCell(0, 0);
        v.TestSetFloor(0); v.TestSetTool("connect"); v.PressCell(0, 0); v.TestSetFloor(1); v.PressCell(0, 0);
        v.Select(R("room_1"));
        v.TestAddExit("climb", "room_4", null, false);
        v.TestAddExit("northwest", null, "/domains/Praxis/n_centre1", true);
        Check("U06 advanced authoring is unchanged: joined stroke, move keeps key and file name, one-way and two-way links, floors with up/down, custom and off-area exits",
            R("room_5").Exits.Any(e => e.Direction == "east") && v.Draft.ByKey(key4) is { Id: "room_4", X: 5, Y: 2 } && dashed &&
            R("room_3").Exits.Any(e => e.Direction == "west") && R("room_1").Exits.Any(e => e.Direction == "up") && R("room_7").Floor == 1 &&
            R("room_1").Exits.Any(e => e.Direction == "climb") && R("room_1").Exits.Any(e => e.Destination == "/domains/Praxis/n_centre1"));

        await Click("Export to Fedora...");
        Check("U07 Export with unfinished rooms is refused locally with the list; nothing is sent; no text is invented",
            remote.Previews == 0 && v.StatusText.StartsWith("Not exported") && v.SummaryText.Contains("room_1: the short description is empty") && R("room_1").Short == "", v.StatusText);
        foreach (var r in v.Draft.Model.Rooms.ToList())
        { v.Select(r); await Task.Delay(20); v.ShortBox.Text = "Mill room " + r.Id[5..]; v.LongBox.Text = "Flour dust hangs in the air.\nThe floor creaks."; }
        v.Select(R("room_1"));
        v.LongBox.Text = "Flour dust hangs in the air.\nThe floor creaks.\nA millstone stands here.";
        v.UndoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(50);
        var undoOk = R("room_1").Long == "Flour dust hangs in the air.\nThe floor creaks.";
        v.Select(R("room_1"));
        v.AddItemButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(50);
        v.ItemNamesBox.Text = "statue, old statue"; v.ItemDescBox.Text = "A \"weathered\" statue \\ of a miller.\nMoss covers it.";
        v.Select(null);
        Check("U08 undo restores a typed field; items with aliases are edited; with every room finished the hint says Export to Fedora and names the review limits",
            undoOk && R("room_1").Items.Single().Names.SequenceEqual(new[] { "statue", "old statue" }) && v.HintText.StartsWith("Ready: Export to Fedora") && v.HintText.Contains("not access-restricted"), v.HintText);

        await Click("Export to Fedora...");
        var offered = v.ProvisionOffered;
        await Click("Provision Review Root...");
        await Click("Export to Fedora...");
        var outDir = System.IO.Path.Combine(lib, "domains", "review", "mill");
        var confirm = v.DialogLog.LastOrDefault(d => d.StartsWith("Export to Fedora")) ?? "";
        var r1 = File.Exists(System.IO.Path.Combine(outDir, "room_1.c")) ? File.ReadAllText(System.IO.Path.Combine(outDir, "room_1.c")) : "";
        Check("U09 the first export offers Provision Review Root, then shows the destination, the files and the review limits before writing only /domains/review/mill/",
            offered && confirm.Contains("/domains/review/mill/") && confirm.Contains("New 7") && confirm.Contains("not access-restricted") && confirm.Contains("does not load or reload the live game") &&
            Directory.GetFiles(outDir).Length == 7 && v.Draft.Model.Revision.Length == 64 && r1.Contains("({ \"statue\", \"old statue\" })"), v.StatusText);
        Check("U10 after export the hint says the exported revision is not tested and points to Test This Area", v.HintText.Contains("is not tested: press Test This Area"), v.HintText);
        // 1.8.5: the export's in-game lines, put into the Client input line unsent
        {
            var gl = (v.GameLines.ItemsSource as IEnumerable<string> ?? Array.Empty<string>()).ToList();
            var sent = new List<byte[]>();
            w.Client!.SendOverride = b => { sent.Add(b); return Task.CompletedTask; };
            var before = w.Client.Input.Text;
            v.GameLines.SelectedIndex = 0;
            v.PutLineButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); await Task.Delay(250);
            var typed = w.Client.Input.Text ?? "";
            await snap("area-game-lines");
            Check("U28 after export the Area Editor lists 'update /domains/review/mill/<room>' for each written room and a goto, and Put in Client input types the chosen line into the Client input, NOT sent (1.8.5)",
                gl.Count == 8 && gl.Take(7).All(x => x.StartsWith("update /domains/review/mill/")) && gl[^1].StartsWith("goto /domains/review/mill/")
                && v.PutLineButton.IsVisible && typed == gl[0] && sent.Count == 0 && w.CurrentSection == AetherMUDStudio.Core.Section.Client,
                string.Join(" | ", gl) + $" :: typed '{typed}', sent {sent.Count}");
            w.Client.Input.Text = before; w.Client.SendOverride = null;
            w.ShowSection(AetherMUDStudio.Core.Section.Area); await Task.Delay(250);
        }
        var rev1 = v.Draft.Model.Revision;

        runner.Other("integ-death");
        await Click("Test This Area");
        var blocked = v.TestController.State == AreaTestController.Phase.Blocked;
        var testBtnOff = !B("Test This Area").IsEnabled;
        Check("U11 with another suite running nothing starts; the area page says so plainly and offers Run After It (no tab switch)",
            blocked && runner.Starts.Count == 0 && v.TestPanel.IsVisible && B("Run After It").IsVisible && v.TestHead.StartsWith("Area test: Another test is running") && testBtnOff && v.EditorVisible,
            v.TestHead + " | " + v.StatusText);
        await snap("area-2-other-suite-running");
        await Click("Run After It");
        var waiting = v.TestController.State == AreaTestController.Phase.Waiting;
        v.Select(R("room_2")); v.ShortBox.Text = "Mill room two, changed";
        await Click("Export to Fedora...");
        var rev2 = v.Draft.Model.Revision;
        runner.Finish("integ-death", "success");
        await v.SelfTestTick();
        Check("U12 while waiting, a newer export is never picked up: when the other suite ends, the check refuses because Fedora is no longer the requested revision; nothing starts",
            waiting && rev2 != rev1 && v.TestController.Revision == rev1 && v.TestController.State == AreaTestController.Phase.CouldNotRun &&
            runner.Starts.Count == 0 && v.TestController.Message.Contains("no longer revision"), v.TestController.Message);

        await Click("Test This Area");
        B("Test This Area").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var again = await v.TestController.Request(v.Draft.Model.Area, v.Draft.Model.Revision);
        await v.SelfTestTick();
        Check("U13 one click starts exactly one studio-review of the exported revision; further clicks start nothing; it shows Running with elapsed time on the area page",
            runner.Starts.SequenceEqual(new[] { "studio-review" }) && runner.MaxConcurrent == 1 && v.TestController.State == AreaTestController.Phase.Running &&
            again.Contains("already") && v.TestHead.StartsWith("Area test: Running (") && review.ReadRegistration()?.Revision == rev2 && v.EditorVisible, v.TestHead);
        runner.Finish("studio-review", "assertion_failure", "Error in loading object /domains/review/mill/room_1 | log at /home/thurtea/servers/am/nightmare3_fluffos_v2/lib/secure/save/users/c/cmb.o");
        await v.SelfTestTick();
        Check("U14 a failed result shows Failed, the failed check first, and View Report on the area page (no Copy for Assistant or Export Review Bundle since 1.8.3); the report is saved on Fedora",
            v.TestController.State == AreaTestController.Phase.Failed && v.TestHead.StartsWith("Area test: Failed") && v.TestFailureLines == 1 &&
            B("View Report").IsVisible && !v.AllButtons.Any(x => x.Content?.ToString() is "Copy for Assistant" or "Export Review Bundle") && v.TestController.ReportSaved.StartsWith("Report saved"), v.TestHead);
        Check("U14b after a failure the hint says the test failed and what to do; no stale 'not tested' line is shown",
            v.HintText.Contains("failed (see below)"), v.HintText);
        await snap("area-3-test-failed");
        await Click("View Report");
        Check("U15 View Report shows the runner's own report of this run, redacted (no private save paths)",
            shown.Contains("[player-save-path]") && !shown.Contains("secure/save/users") && shown.Length > 0, shown.Length.ToString());
        v.Select(R("room_3")); v.ShortBox.Text = "Mill room three, changed";
        Check("U16 after a change the hint says the test applies to an older revision", v.HintText.Contains("older revision"), v.HintText);
        File.AppendAllText(System.IO.Path.Combine(outDir, "room_2.c"), "/* hand edit on Fedora */\n");
        await Click("Export to Fedora...");
        Check("U17 an external edit on Fedora is refused as a conflict; the hand edit stays",
            File.ReadAllText(System.IO.Path.Combine(outDir, "room_2.c")).EndsWith("/* hand edit on Fedora */\n") && v.StatusText.Contains("refused"), v.StatusText);
        v.Select(R("room_3"));
        await v.DeleteRoom();
        var del = v.DialogLog.LastOrDefault(d => d.StartsWith("Delete room")) ?? "";
        Check("U18 Delete Room lists the exits that lead to it and keeps the exported file on Fedora",
            del.Contains("room_2 east") && del.Contains("stays on Fedora") && v.Draft.Model.Rooms.All(r => r.Id != "room_3") && File.Exists(System.IO.Path.Combine(outDir, "room_3.c")), del);
        v.SaveDraft(false);
        await Click("Close Area");
        var backToStart = v.StartVisible;
        v.TestSetName("Yard copy"); v.TestSetArea("yard_copy");
        await Click("Copy from Sandbox...");
        Check("U19 Close Area returns to the start screen; Copy from Sandbox makes a new draft and leaves the sandbox files unchanged",
            backToStart && v.EditorVisible && v.Draft.Model.Area == "yard_copy" && v.Draft.Model.Source.Kind == "sandbox-copy" && Hash(sbDir) == sandboxBefore, v.StatusText);
        Check("U20 the editor has no publish or promote action and does not advertise quests or campaigns as available",
            !v.AllButtons.Any(b => (b.Content?.ToString() ?? "") is var c && (c.Contains("Publish") || c.Contains("Promote") || c.Contains("Quest") || c.Contains("Campaign"))));
        w.WindowState = WindowState.Normal; w.Width = 900; w.Height = 600; await Task.Delay(500);
        var outside = v.MainButtons.Where(b => b.IsEffectivelyVisible && !inside(b)).Select(b => b.Content?.ToString()).ToList();
        var mapH = v.Map.Parent is Control host ? ((Control?)host.Parent)?.Bounds.Height ?? 0 : 0;
        Check("U21 at 900x600 the area actions, tools, hint, undo and redo are visible and the map keeps at least 150 px",
            outside.Count == 0 && mapH >= 150, string.Join(",", outside) + $" map {mapH:0} px");
        await snap("area-4-small-900x600");
        await Click("Close Area");
        Check("U22 at 900x600 the start screen's Create Area is reachable", v.StartVisible && inside(v.CreateButton), "");
        await snap("area-5-start-small");
        w.Width = 1250; w.Height = 820; await Task.Delay(300);
        v.AutoAsk = _ => new[] { "domains/Old/areas", "old_copy" };
        await Click("Copy Existing Area...");
        var copiedOk = v.EditorVisible && v.Draft?.Model.Area == "old_copy" && v.Draft.Model.Rooms.Count == 2 && v.Draft.Model.Rooms.All(r => r.Preserved != null && !r.ReadOnly);
        v.TestSelect("hall"); var hall = (v.ShortBox.IsEnabled, v.AddExitButton.IsEnabled, v.LightBox.IsEnabled, v.RoomIssuesText);
        v.TestSelect("gate"); var gate = (v.ShortBox.IsEnabled, v.AddExitButton.IsEnabled, v.LightBox.IsEnabled, v.RoomIssuesText);
        v.ShortBox.Text = "Old gate (review copy)";
        var gateRoom = copiedOk ? R("gate") : null;
        var oldAfter = string.Join(",", Directory.EnumerateFiles(oldDir).OrderBy(x => x).Select(SandboxRules.ShaFile));
        Check("U23 Copy Existing Area copies a hand-written area into a new draft (saved as .area2.json): each copy keeps its code; short is editable; a room with conditional exits keeps its exits locked; properties stay locked; exits between copies point at the copies; the originals are unchanged",
            copiedOk && hall.Item1 && !hall.Item2 && !hall.Item3 && hall.Item4.Contains("conditional") && gate.Item1 && gate.Item2 && !gate.Item3 &&
            gate.Item4.Contains("reset()") && gateRoom!.Short == "Old gate (review copy)" && gateRoom.Exits.Any(e => e.Destination == "/domains/review/old_copy/hall") &&
            gateRoom.Exits.Any(e => e.Destination == "/domains/Praxis/n_centre1") && oldAfter == oldBefore && File.Exists(System.IO.Path.Combine(drafts, "old_copy.area2.json")),
            v.StatusText + " | " + hall.Item4 + " | " + gate.Item4);
        await snap("area-6-copied-room");
        // 1.4.0 (E2): smell, listen and search on a copy, in the inspector
        v.TestSelect("gate");
        var smellShown = v.SmellBox.Text; var smellOn = v.SmellBox.IsEnabled; var lightOff = !v.LightBox.IsEnabled;
        v.SmellBox.Text = "Rust and rain.";
        v.SearchBox.Text = "Nothing behind the gate.";
        var gr = R("gate");
        Check("U24 a copy's smell is shown and editable in the inspector, search text can be added, properties stay locked; the draft holds the new texts and the copy still generates with its reset() spawn",
            smellShown == "Rust." && smellOn && lightOff && gr.Smell == "Rust and rain." && gr.Search == "Nothing behind the gate." &&
            PreservedRules.Body(gr).Contains("set_smell(\"default\", \"Rust and rain.\")") && PreservedRules.Body(gr).Contains("clone_object(NPC + \"guard\")"),
            $"'{smellShown}' {smellOn} {lightOff} '{gr.Smell}' '{gr.Search}'");
        await snap("area-7-copy-senses");
        foreach (var m in await w.MenuSelfTest(v, snap)) res.Add(m);          // 1.3.0 menu bar, shortcuts and Reset View on this area
        // 1.5.0: Generate Floor from Template, castle fields, Import Draft
        if (v.Draft != null) v.SaveDraft(false);
        v.AutoAsk = _ => new[] { "2", "5", "2", "3" };
        await v.GenerateFloor(); await Task.Delay(200);
        var genOk = v.EditorVisible && v.Draft?.Model.Area == "castle/f002" && v.Draft.Model.Rooms.Count == 10 && v.StatusText.StartsWith("Generated castle/f002");
        v.TestSelect("hall_01");
        var castleOn = v.CastleBox.IsChecked == true && v.CastleBox.IsEnabled;
        v.SecretsBox.Text = "tapestry | up | stair | Behind the tapestry, a ladder.";
        var sec = v.Draft?.Model.Rooms.Single(r => r.Id == "hall_01").Secrets.SingleOrDefault();
        v.SaveDraft(false);
        await v.GenerateFloor(); var genAgain = v.StatusText;
        var imp = System.IO.Path.Combine(tmp, "castle~f009.area.json");
        var fm = CastleTemplate.Floor(9, 4, 1, 2); foreach (var r in fm.Rooms) { r.Short = "Room " + r.Id; r.Long = "Text for " + r.Id + "."; }
        File.WriteAllText(imp, JsonSerializer.Serialize(fm, SandboxRules.Json));
        var i1 = v.ImportDraftFile(imp); var openedImport = v.Draft?.Model.Area == "castle/f009";
        var i2 = v.ImportDraftFile(imp);
        File.WriteAllText(imp + ".bad", "{ not json");
        var i3 = v.ImportDraftFile(imp + ".bad");
        Check("U25 File > Generate Floor makes castle/f002 (10 placeholder castle rooms) and refuses a second one; castle secret ways typed in the inspector become full paths; Import Draft opens a prepared draft, never overwrites one and refuses a file that is not a draft",
            genOk && castleOn && sec != null && sec.Dest == "/domains/review/castle/f002/stair" && sec.Dir == "up" && genAgain.Contains("already exists") &&
            openedImport && i1.StartsWith("Imported castle/f009") && i2.Contains("already exists") && i3.StartsWith("Not imported") && File.Exists(System.IO.Path.Combine(drafts, "castle~f009.area.json")),
            $"{genOk} {castleOn} {sec?.Dest} | {genAgain} | {i1} | {i2} | {i3}");
        await snap("area-8-castle-floor");
        // 1.8.1: every domain and area is listed when the Area Editor tab opens; one click copies a listed folder
        if (v.Draft != null) v.SaveDraft(false);
        for (var i = 0; i < 40 && (v.LibraryCount == 0 || v.LibraryLoading); i++)
        {
            if (!v.LibraryLoading && v.LibraryCount == 0) { w.ShowSection(Section.Ready); w.ShowSection(Section.Area); }
            await Task.Delay(100);
        }
        var folders = v.LibraryFolders;
        var listOk = folders.Contains("domains/Old/areas") && folders.Contains("domains/Praxis") &&
                     !folders.Any(f => f.StartsWith("domains/sandbox") || f.StartsWith("domains/review")) && v.LibraryMessage.StartsWith("2 domain(s), 2 area folder(s), 3 .c file(s)");
        v.SelectLibrary("domains/Old/areas"); await Task.Delay(100);
        var canCopy = v.CopyLibraryButton.IsEnabled;
        v.AutoAsk = _ => new[] { "domains/Old/areas", "old_listed" };
        v.CopyLibraryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(300);
        var ask = v.DialogLog.LastOrDefault(d => d.StartsWith("Copy an existing area")) ?? "";
        var oldStill = string.Join(",", Directory.EnumerateFiles(oldDir).OrderBy(x => x).Select(SandboxRules.ShaFile)) == oldBefore;
        Check("U26 opening the Area Editor lists every domain and area folder (read only; review and sandbox roots left out); Copy Selected Area opens the copy dialog with that folder filled in and copies it into a new draft; the originals are unchanged",
            listOk && canCopy && ask.Contains(": domains/Old/areas") && v.Draft?.Model.Area == "old_listed" && v.Draft.Model.Rooms.Count == 2 && oldStill &&
            AreaAuthoringView.SuggestId("domains/Old/areas") == "old_areas" && AreaAuthoringView.SuggestId("domains/9x/Y") == "x_y",
            $"{string.Join(";", folders)} | {v.LibraryMessage} | {canCopy} | {v.Draft?.Model.Area} | {v.StatusText}");
        await snap("area-9-library");
        // 1.8.3: the owner removed Copy for Assistant, Copy All Failures and Export Review Bundle (results upload by themselves).
        var gone = new[] { "Copy for Assistant", "Copy All Failures", "Export Review Bundle" };
        var tasksButtons = w.Ready?.GetLogicalDescendants().OfType<Button>().Select(x => x.Content?.ToString() ?? "").ToList() ?? new List<string>();
        var areaButtons = v.AllButtons.Select(x => x.Content?.ToString() ?? "").ToList();
        Check("U27 no Copy for Assistant, Copy All Failures or Export Review Bundle button on the Tasks page or in the Area Editor; View Report and Export to Fedora stay; dialogs use the main window",
            !tasksButtons.Concat(areaButtons).Any(gone.Contains) && tasksButtons.Contains("View Report") && areaButtons.Contains("Export to Fedora...") && MainWindow.DialogOwner(v, w) == w,
            string.Join(",", tasksButtons.Concat(areaButtons).Where(gone.Contains)));
        try { Directory.Delete(tmp, true); } catch { }
    }
}
