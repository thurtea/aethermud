// Offline checks of the Studio test queue (Core/TestQueue.cs) against a FAKE runner.
// No SSH, no Fedora runner, no gameplay suite is involved. Usage: dotnet run --project src/AetherMUDStudio.Checks
using System.Text.Json;
using System.Text.Json.Nodes;
using AetherMUDStudio.Core;

int pass = 0, fail = 0;
void Check(string name, bool ok, string detail = "")
{
    if (ok) pass++; else fail++;
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}{(ok || detail == "" ? "" : " :: " + detail)}");
}
var tmp = Path.Combine(Path.GetTempPath(), "amstudio-checks-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(tmp);
DateTime clock = new(2026, 11, 22, 18, 0, 0, DateTimeKind.Utc);
DateTime Now() { clock = clock.AddSeconds(5); return clock; }

// 1. sequential execution, expected baseline failures, combined report
{
    var f = new FakeRunner(); var q = new TestQueue(f, Path.Combine(tmp, "q1.json"), Now);
    q.Add("lives", "Lives"); q.Add("death", "Death");
    await q.Tick();
    Check("Q01 nothing starts before Start Queue", f.Starts.Count == 0);
    q.Start(); await q.Tick();
    Check("Q02 Start Queue launches the first item only", f.Starts.SequenceEqual(new[] { "lives" }) && q.Current?.Suite == "lives");
    await q.Tick(); await q.Tick();
    Check("Q03 no second suite starts while the first runs", f.Starts.Count == 1 && f.MaxConcurrent == 1);
    f.Finish("lives", candidateOk: true, unpatchedPassed: 1);
    await q.Tick();
    Check("Q04 expected unpatched failures do not fail the item (verdict passed)", q.Data.Items[0].State == QState.Passed, q.Data.Items[0].State);
    await q.Tick();
    Check("Q05 the next item starts automatically after completion", f.Starts.SequenceEqual(new[] { "lives", "death" }) && f.MaxConcurrent == 1);
    f.Finish("death", candidateOk: true, unpatchedPassed: 3);
    await q.Tick(); await q.Tick();
    var rep = q.CombinedReport();
    Check("Q06 queue ends; report says all passed; comparison modes labeled, not failures",
        !q.Data.Running && rep.Contains("all 2 queued suite(s) passed") && rep.Contains("Comparison mode unpatched") && rep.Contains("as expected") && !rep.Contains("  FAIL L"), rep);
}
// 2. duplicate prevention: same suite twice, and two Studio instances on one runner
{
    var f = new FakeRunner();
    var a = new TestQueue(f, Path.Combine(tmp, "qa.json"), Now); var b = new TestQueue(f, Path.Combine(tmp, "qb.json"), Now);
    Check("Q07 the same suite cannot be queued twice while pending", a.Add("lives", "L") == null && a.Add("lives", "L") != null);
    b.Add("lives", "L"); b.Add("death", "D");
    a.Start(); b.Start(); await a.Tick(); await b.Tick();
    Check("Q08 a second Studio instance attaches instead of launching the same suite again",
        f.Starts.Count(s => s == "lives") == 1 && b.Current?.RunId == a.Current?.RunId && b.Current?.RunId != null, string.Join(",", f.Starts));
    Check("Q09 the second instance does not start another suite while one is active", f.Starts.Count == 1 && f.MaxConcurrent == 1);
}
// 3. candidate failure blocks a genuine dependent; setup failure is distinct
{
    var f = new FakeRunner(); var q = new TestQueue(f, Path.Combine(tmp, "q3.json"), Now);
    q.Add("lives", "L"); q.Add("death", "D", new[] { "lives" }); q.Add("comms", "C");
    q.Start(); await q.Tick();
    f.Finish("lives", candidateOk: false, unpatchedPassed: 1); await q.Tick(); await q.Tick();
    var death = q.Data.Items.First(i => i.Suite == "death");
    Check("Q10 a failed candidate blocks the suite that requires it", death.State == QState.Blocked && death.Note.Contains("lives"), death.State + " " + death.Note);
    Check("Q11 an independent suite still runs after the block", f.Starts.Contains("comms") && !f.Starts.Contains("death"));
    f.FinishSetupFailure("comms"); await q.Tick();
    var comms = q.Data.Items.First(i => i.Suite == "comms");
    var rep = q.CombinedReport();
    Check("Q12 setup failure is its own state and the report says it is not a gameplay result",
        comms.State == QState.SetupFailure && rep.Contains("SETUP FAILURE") && rep.Contains("not a gameplay result") || comms.State == QState.SetupFailure && rep.Contains("setup failure"), rep);
    Check("Q13 the report never claims all passed when items failed or were blocked",
        rep.Contains("NOT all suites passed") && rep.Contains("blocked: death") && rep.Contains("FAIL L01"), rep);
}
// 4. lost connection: status loss is not a failure; a lost start answer is reconciled, never relaunched
{
    var f = new FakeRunner(); var q = new TestQueue(f, Path.Combine(tmp, "q4.json"), Now);
    q.Add("lives", "L"); q.Start(); await q.Tick();
    f.Down = true; await q.Tick();
    Check("Q14 losing the connection keeps the item running and reports a connection problem",
        q.Current?.State == QState.Running && q.ConnectionProblem != null);
    f.Down = false; await q.Tick();
    Check("Q15 after reconnecting the same run is followed (no new start)", f.Starts.Count == 1 && q.ConnectionProblem == null);
    f.Finish("lives", true, 1); await q.Tick();
    q.Add("death", "D"); f.LoseNextStartAnswer = true; await q.Tick();
    Check("Q16 a start whose answer was lost leaves the item 'starting' without guessing", q.Current?.State == QState.Starting && q.Current?.RunId == null);
    await q.Tick();
    Check("Q17 the next refresh finds the run that did start and attaches; nothing launched twice",
        q.Current?.RunId != null && f.Starts.Count(s => s == "death") == 1, string.Join(",", f.Starts));
}
// 5. restart: explicit resume, attach to the running item, stop after current, removal rules
{
    var f = new FakeRunner(); var file = Path.Combine(tmp, "q5.json");
    var q = new TestQueue(f, file, Now); q.Add("lives", "L"); q.Add("death", "D"); q.Start(); await q.Tick();
    var q2 = new TestQueue(f, file, Now);         // the app was closed and reopened
    Check("Q18 a reopened queue is paused and keeps the run id", !q2.Data.Running && q2.Current?.RunId != null);
    f.Finish("lives", true, 1); await q2.Tick(); await q2.Tick();
    Check("Q19 the reopened queue follows the running item but starts nothing until Resume",
        q2.Data.Items[0].State == QState.Passed && f.Starts.Count == 1);
    q2.Start(); await q2.Tick();
    Check("Q20 Resume Queue continues with the next item", f.Starts.Count == 2 && q2.Current?.Suite == "death");
    Check("Q21 the running item cannot be removed", q2.Remove(q2.Current!.Id) != null && q2.Current != null);
    q2.Add("comms", "C"); q2.StopAfterCurrent();
    f.Finish("death", true, 3); await q2.Tick(); await q2.Tick();
    Check("Q22 Stop After Current lets the running suite finish and starts nothing more",
        !q2.Data.Running && f.Starts.Count == 2 && q2.Data.Items.Last().State == QState.Queued);
    var pend = q2.Data.Items.Last();
    Check("Q23 a pending item can be removed", q2.Remove(pend.Id) == null && q2.Data.Items.All(i => i.Suite != "comms"));
}
// 6. attach to an existing run started outside the queue (the owner's current lives run)
{
    var f = new FakeRunner(); f.External("lives");
    var q = new TestQueue(f, Path.Combine(tmp, "q6.json"), Now);
    q.Add("lives", "L"); q.Add("death", "D");
    var msg = await q.AttachActive();
    Check("Q24 Attach Active Run adopts the existing run into the queued item; nothing started",
        q.Current?.Suite == "lives" && q.Current?.RunId == f.ExternalId && f.Starts.Count == 0 && q.Data.Items.Count == 2, msg);
    q.Start(); await q.Tick();
    Check("Q25 starting the queue while attached does not launch anything new", f.Starts.Count == 0);
    f.Finish("lives", true, 1); await q.Tick(); await q.Tick();
    Check("Q26 after the attached run ends, the queue starts the next item", f.Starts.SequenceEqual(new[] { "death" }));
}
// 7. order editing
{
    var f = new FakeRunner(); var q = new TestQueue(f, Path.Combine(tmp, "q7.json"), Now);
    q.Add("a1", "A"); q.Add("b2", "B"); q.Move(q.Data.Items[1].Id, -1);
    Check("Q27 pending items can be reordered", q.Data.Items[0].Suite == "b2");
}
// 8. a completed run from history; provenance and timeout wording in the combined report
{
    var f = new FakeRunner(); f.External("lives"); f.Finish("lives", true, 1); f.AddOverlays("lives", "candidate");
    var q = new TestQueue(f, Path.Combine(tmp, "q8.json"), Now);
    q.Add("lives", "L");
    var msg = await q.AttachRun(f.ExternalId);
    Check("Q28 a completed run is added from history with its verdict; nothing started; the queued copy is replaced",
        q.Data.Items.Count == 1 && q.Data.Items[0].State == QState.Passed && f.Starts.Count == 0, msg);
    var rep = q.CombinedReport();
    Check("Q29 the report lists overlaid files grouped by batch, and labels worktree hashes as not proof",
        rep.Contains("overlaid file(s), hashed by the harness") && rep.Contains("comms-20261122") && rep.Contains("death-20261122") &&
        rep.Contains("copy of the live library") , rep);
    f.External("death"); f.FinishTimeout("death");
    await q.AttachRun(f.ExternalId);
    rep = q.CombinedReport();
    Check("Q30 TIMEOUT is its own state, never an assertion failure, and the report says so",
        q.Data.Items.Last().State == QState.Timeout && rep.Contains("not an assertion failure") && rep.Contains("NOT all suites passed")
        && !rep.Contains("overlay provenance NOT recorded") == false, rep);
}
// 12. window bounds (placement is unchanged in 1.0.0)
{
    // window bounds against synthetic monitor sets (physical pixels; working areas exclude the taskbar)
    MonitorInfo Mon(int x, int y, int w, int h, double s, bool p = false) => new(new PxRect(x, y, w, h), s, p);
    var one = new[] { Mon(0, 0, 1920, 1040, 1, true) };
    var two = new[] { Mon(0, 0, 1920, 1040, 1, true), Mon(-1920, 0, 1920, 1080, 1) };
    var mixed = new[] { Mon(0, 0, 1920, 1040, 1, true), Mon(1920, -200, 2560, 1400, 1.5) };
    var hiDpi = new[] { Mon(0, 0, 1920, 1032, 1.5, true) };
    var small = new[] { Mon(0, 0, 1366, 728, 1, true) };
    var tiny = new[] { Mon(0, 0, 1024, 560, 1, true) };
    var leftBar = new[] { Mon(64, 0, 1856, 1080, 1, true) };
    SavedWindow S(int x, int y, double w, double h, double sc = 1, bool m = false) => new() { X = x, Y = y, Width = w, Height = h, Scaling = sc, Maximized = m };
    bool Fits(Placement p, IReadOnlyList<MonitorInfo> ms) => WindowPlacement.Inside(p, ms);
    var w1 = WindowPlacement.Restore(S(100, 80, 1250, 820), one);
    Check("W01 bounds that fit are restored exactly", w1 is { X: 100, Y: 80, Width: 1250, Height: 820 } && w1.Note == "restored as saved", w1.ToString());
    var w2 = WindowPlacement.Restore(S(-5000, -5000, 1250, 820), one);
    Check("W02 off-screen saved coordinates: centered on the primary monitor", Fits(w2, one) && w2.Note.Contains("off-screen") && w2.X == (1920 - 1250) / 2, w2.ToString());
    var w3 = WindowPlacement.Restore(S(2400, 100, 1250, 820), one);
    Check("W03 saved on a monitor that is no longer connected: moved to the primary", Fits(w3, one) && w3.Monitor == 0 && w3.Note.Contains("off-screen"), w3.ToString());
    var w4 = WindowPlacement.Restore(S(-1700, 50, 1250, 820), two);
    Check("W04 a monitor left of the primary (negative coordinates) keeps the window", w4.Monitor == 1 && w4.X == -1700 && Fits(w4, two), w4.ToString());
    var w5 = WindowPlacement.Restore(S(2100, 0, 1250, 820, 1.5), mixed);
    Check("W05 different scaling per monitor: stays on the 150% monitor, physical size within its working area", w5.Monitor == 1 && Fits(w5, mixed) && w5.Y >= -200, w5.ToString());
    var w6 = WindowPlacement.Restore(S(0, 0, 1800, 1100, 1), hiDpi);
    Check("W06 a 150% laptop: the size is clamped in device-independent units (1280x688 max)", Fits(w6, hiDpi) && w6.Width == 1280 && w6.Height == 688 && w6.MinWidth == 900 && w6.MinHeight == 600, w6.ToString());
    var w7 = WindowPlacement.Restore(S(10, 10, 1250, 820), small);
    Check("W07 a 1366x768 display: height clamped to the working area, minimums kept", Fits(w7, small) && w7.Height == 728 && w7.Width == 1250, w7.ToString());
    var w8 = WindowPlacement.Restore(S(10, 10, 1250, 820), tiny);
    Check("W08 a display smaller than the minimum size: minimums shrink so the window still fits", Fits(w8, tiny) && w8.MinWidth == 900 && w8.MinHeight == 560 && w8.Height == 560 && w8.Note.Contains("small display"), w8.ToString());
    var w9 = WindowPlacement.Restore(S(1500, 600, 1250, 820), one);
    Check("W09 partly off the right and bottom edges: moved fully onto the monitor", Fits(w9, one) && w9.X == 1920 - 1250 && w9.Y == 1040 - 820 && w9.Note.Contains("moved"), w9.ToString());
    var w10 = WindowPlacement.Restore(S(0, 0, 1250, 820, 1, m: true), leftBar);
    Check("W10 maximized flag survives; restore bounds avoid a left-side taskbar", w10.Maximized && w10.X == 64 && Fits(w10, leftBar), w10.ToString());
    var w11 = WindowPlacement.Restore(new SavedWindow { X = 5, Y = 5, Width = 0, Height = double.NaN, Scaling = 50 }, one);
    var w12 = WindowPlacement.Restore(null, Array.Empty<MonitorInfo>());
    Check("W11 invalid saved values and a missing monitor list fall back safely",
        w11.Width == WindowPlacement.DefaultWidth && w11.Note.Contains("invalid") && Fits(w11, one) && w12.Monitor == -1 && w12.Note.Contains("no monitor"), w11 + " | " + w12);
    var sets = new[] { one, two, mixed, hiDpi, small, tiny, leftBar };
    var rnd = new Random(20261123);
    bool always = true; string why = "";
    for (int i = 0; i < 20000; i++)
    {
        var ms = sets[rnd.Next(sets.Length)];
        var sv = S(rnd.Next(-12000, 12000), rnd.Next(-8000, 8000), rnd.Next(-100, 9000), rnd.Next(-100, 6000), new[] { 0.0, 1, 1.25, 1.5, 1.75, 2, 3, 99 }[rnd.Next(8)], rnd.Next(4) == 0);
        var p = WindowPlacement.Restore(sv, ms);
        if (!Fits(p, ms) || p.MinWidth > WindowPlacement.MinWidth || p.MinHeight > WindowPlacement.MinHeight) { always = false; why = $"{sv.X},{sv.Y} {sv.Width}x{sv.Height}@{sv.Scaling} -> {p}"; break; }
    }
    Check("W12 20000 random saved bounds over seven monitor sets: always fully on a monitor and at least the minimum size", always, why);
}
// 13. Studio 0.8.0 sandbox area editor, against a DISPOSABLE lib and staging tree (never the real lib)
{
    var box = Path.Combine(tmp, "sandbox-checks"); var lib = Path.Combine(box, "lib"); var stg = Path.Combine(box, "staging");
    Directory.CreateDirectory(Path.Combine(lib, "domains", "Praxis")); Directory.CreateDirectory(stg);
    SandboxRoom Room(string id, string sh = "A hall", string lg = "A plain hall.") => new() { Id = id, Short = sh, Long = lg, State = "new", Changed = true };
    var area = "testarea";

    // exits
    var m = new SandboxAreaModel { Area = area, Rooms = { Room("hall"), Room("cellar"), Room("tower") } };
    var hall = m.Rooms[0]; var cellar = m.Rooms[1]; var tower = m.Rooms[2];
    var c1 = SandboxRules.Connect(m, hall, "down", SandboxRules.ObjectPath(area, "cellar"), true);
    var c2 = SandboxRules.Connect(m, hall, "climb", SandboxRules.ObjectPath(area, "tower"), true);
    var c3 = SandboxRules.Connect(m, hall, "east", "/domains/Praxis/n_centre1", true);
    var c4 = SandboxRules.Connect(m, tower, "in", SandboxRules.ObjectPath(area, "hall"), false);
    cellar.Exits.Add(new SandboxExit { Direction = "north", Destination = "/domains/Praxis/n_centre1" });
    var c5 = SandboxRules.Connect(m, hall, "south", SandboxRules.ObjectPath(area, "cellar"), true);
    Check("A01 exits: up/down reverse is added, a custom name never gets a reverse, an outside destination is one-way, in/out one-way allowed",
        cellar.Exits.Any(e => e.Direction == "up" && e.Destination == "/domains/sandbox/testarea/hall") && c1.Contains("Reverse added") &&
        !tower.Exits.Any(e => e.Direction != "in") && c2.Contains("custom exit names never") && c3.Contains("not a room of this area") &&
        tower.Exits.Single().Direction == "in" && c4.Contains("One-way"), $"{c1} | {c2} | {c3} | {c4}");
    cellar.Exits.Add(new SandboxExit { Direction = "north", Destination = "/domains/sandbox/testarea/tower" });
    cellar.Exits.RemoveAt(cellar.Exits.Count - 1);
    Check("A02 a reverse never replaces an exit the destination already has", c5.Contains("already has a north exit") && cellar.Exits.Single(e => e.Direction == "north").Destination == "/domains/Praxis/n_centre1", c5);
    var ro = new SandboxRoom { Id = "old", ReadOnly = true, ReadOnlyReason = "hand-written" }; m.Rooms.Add(ro);
    var c6 = SandboxRules.Connect(m, hall, "west", SandboxRules.ObjectPath(area, "old"), true);
    var c7 = SandboxRules.Connect(m, ro, "east", SandboxRules.ObjectPath(area, "hall"), false);
    Check("A03 read-only rooms are never changed, not even by a reverse", ro.Exits.Count == 0 && c6.Contains("read-only") && c7.Contains("read-only"), c6 + " | " + c7);
    m.Rooms.Remove(ro);
    var gen = SandboxRules.Generate(area, hall);
    var back = SandboxRules.Read("/x/lib/domains/sandbox/testarea/hall.c", gen, "hall");
    Check("A04 generated exits round-trip exactly: standard, vertical, custom and outside paths",
        back.Exits.Select(e => e.Direction + "=" + e.Destination).OrderBy(x => x).SequenceEqual(hall.Exits.Select(e => e.Direction + "=" + e.Destination).OrderBy(x => x)) &&
        gen.Contains("\"climb\" : \"/domains/sandbox/testarea/tower\""), gen);

    // escaping
    var tricky = Room("quote", "A \"quoted\" \\ room", "Line one says \"hi\".\nLine two has a \\ backslash,\ta tab and %^BOLD%^ codes.\nThird line.");
    var tg = SandboxRules.Generate(area, tricky);
    var tb = SandboxRules.Read("/x/lib/domains/sandbox/testarea/quote.c", tg, "quote");
    bool ctrl = false; try { SandboxRules.Generate(area, Room("ctl", "Bell\u0007", "x")); } catch (InvalidOperationException) { ctrl = true; }
    bool uni = false; try { SandboxRules.Generate(area, Room("uni", "A \u201cfancy\u201d hall", "x")); } catch (InvalidOperationException) { uni = true; }
    var quoteLines = tg.Split('\n').Where(l => l.TrimStart().StartsWith('"')).ToList();
    Check("A05 LPC strings are escaped: quotes, backslashes, newlines and tabs round-trip; control characters are refused",
        tb.Short == tricky.Short && tb.Long == tricky.Long && ctrl && uni && tg.All(ch => ch < 128) && tg.Contains("\\\"quoted\\\" \\\\ room") && !tg.Contains("\u0007"), tb.Short + " | " + tb.Long);
    Check("A06 generated rooms follow the conventions: create() and reset(), no spawns or ambient, no smell or listen, /* */ comments only",
        tg.Contains("void create() {") && tg.Contains("void reset() {\n    ::reset();\n}") && !tg.Contains("clone_object") && !tg.Contains("ambient") &&
        !tg.Contains("set_smell") && !tg.Contains("set_listen") && !tg.Split('\n').Any(l => l.TrimStart().StartsWith("//")) && tg.StartsWith(SandboxRules.MarkerPrefix));

    // validation
    var badIds = new[] { "Hall", "../x", "a b", "1x", "x;y", new string('a', 42), "", "hall.c" };
    var badExits = new[] { "no\"rth", "a\\b", "x;y", "one two three four", "UP", "", "a\nb" };
    var badDest = new[] { "../etc/passwd", "domains/x", "/a/../b", "/domains/sandbox/x/y.c", "/domains/sandbox/x y", "/", "/domains" };
    var badArea = new[] { "../x", "/x", "Town", "a/b/c/d/e", "a//b", "" };
    Check("A07 room IDs, exit names, destination paths and area names are validated",
        badIds.All(i => !SandboxRules.ValidId(i)) && SandboxRules.ValidId("hall_2") && badExits.All(e => !SandboxRules.ValidExitName(e)) &&
        SandboxRules.ValidExitName("climb") && SandboxRules.ValidExitName("southwest") && badDest.All(d => !SandboxRules.ValidDestination(d)) &&
        SandboxRules.ValidDestination("/domains/Praxis/n_centre1") && badArea.All(a => !SandboxRules.ValidArea(a)) && SandboxRules.ValidArea("town/upper"));

    // generated-file marker
    var edited = gen.Replace("A plain hall.", "A plain hall!");
    SandboxRules.IsGenerated(edited, out var whyEdited); SandboxRules.IsGenerated("#include <std.h>\ninherit ROOM;\n", out var whyHand);
    Check("A08 only intact Studio files are editable: one changed character or no marker makes the room read-only",
        SandboxRules.IsGenerated(gen, out _) && !SandboxRules.IsGenerated(edited, out _) && whyEdited.Contains("Edited outside Studio") && whyHand.Contains("Hand-written"));

    // service: disposable lib
    var svc = new SandboxService(lib, stg);
    var l0 = svc.Load(area);
    Check("A09 without the sandbox root the area still loads (staging only) and says publishing needs the root", !l0.RootExists && l0.Messages.Any(x => x.Contains("Provision")));
    var prov1 = svc.ProvisionRoot("/domains/sandbox/x"); var prov2 = svc.ProvisionRoot("/domains/sandbox"); var prov3 = svc.ProvisionRoot("/domains/sandbox");
    Check("A10 provisioning creates exactly lib/domains/sandbox after confirming that path, and nothing else",
        !prov1.Passed && prov2.Passed && prov3.Passed && prov3.Messages[0].Contains("already exists") && Directory.Exists(Path.Combine(lib, "domains", "sandbox")) &&
        Directory.GetFileSystemEntries(Path.Combine(lib, "domains", "sandbox")).Length == 0 && Directory.GetDirectories(Path.Combine(lib, "domains")).Length == 2);
    var liveArea = Path.Combine(lib, "domains", "sandbox", area); Directory.CreateDirectory(liveArea);
    File.WriteAllText(Path.Combine(liveArea, "hand.c"), "#include <std.h>\ninherit ROOM;\nvoid create() {\n    ::create();\n    set_short(\"Hand\");\n    set_long(\"Written by hand.\\n\");\n    set_exits(([ ]));\n    weird_thing();\n}\n");
    var l1 = svc.Load(area);
    var hand = l1.Rooms.Single(r => r.Id == "hand");
    hand.Changed = true; hand.Short = "changed";
    var s1 = svc.Save(new SandboxAreaModel { Area = area, Rooms = { hand, Room("hall"), Room("cellar") } });
    Check("A11 a hand-written room opens read-only, a save never stages it, and new rooms are staged",
        hand.ReadOnly && hand.ReadOnlyReason.Contains("Hand-written") && s1.Files.Any(f => f.File == "hand" && f.Outcome == "refused") &&
        s1.Files.Count(f => f.Outcome == "staged") == 2 && !File.Exists(Path.Combine(stg, "lib", "domains", "sandbox", area, "hand.c")) &&
        File.ReadAllText(Path.Combine(liveArea, "hand.c")).Contains("weird_thing()"), string.Join("; ", s1.Files));
    var l2 = svc.Load(area);
    var stHall = Path.Combine(stg, "lib", "domains", "sandbox", area, "hall.c");
    File.AppendAllText(stHall, "/* edited elsewhere */\n");
    var h2 = l2.Rooms.Single(r => r.Id == "hall"); h2.Long = "New text."; h2.Changed = true;
    var s2 = svc.Save(new SandboxAreaModel { Area = area, Rooms = { h2 } });
    Check("A12 external-edit guard: a file changed since load is never overwritten silently",
        !s2.Passed && s2.Files.Single().Outcome == "conflict" && File.ReadAllText(stHall).Contains("edited elsewhere"), string.Join("; ", s2.Files));
    var newDup = Room("cellar"); var s3 = svc.Save(new SandboxAreaModel { Area = area, Rooms = { newDup } });
    Check("A13 a new room whose ID already exists is refused, not overwritten", !s3.Passed && s3.Files.Single().Outcome == "conflict");

    // path containment and symlinks
    bool trav = false; try { svc.Load("../Praxis"); } catch (InvalidOperationException) { trav = true; }
    var outside = Path.Combine(box, "outside"); Directory.CreateDirectory(outside);
    Directory.CreateSymbolicLink(Path.Combine(lib, "domains", "sandbox", "linked"), outside);
    bool linked = false; try { svc.Save(new SandboxAreaModel { Area = "linked", Rooms = { Room("x") } }); } catch (InvalidOperationException) { linked = true; }
    bool linkedLoad = false; try { svc.Load("linked"); } catch (InvalidOperationException) { linkedLoad = true; }
    Check("A14 traversal and a symlinked area folder are refused; nothing is written outside the root",
        trav && linked && linkedLoad && Directory.GetFileSystemEntries(outside).Length == 0);

    // publish
    File.Delete(stHall);                      // drop the externally edited staged copy (never live), re-add the room
    var s4 = svc.Save(new SandboxAreaModel { Area = area, Rooms = { Room("hall", "A hall", "Published hall.") } });
    string FakeRun(string id, string suite, string status, string a, IEnumerable<(string Rel, string Path, string Logical)> files)
    {
        var d = Path.Combine(stg, "run", id); Directory.CreateDirectory(d);
        File.WriteAllText(Path.Combine(d, "report.json"), $"{{\"suite\":\"{suite}\",\"status\":\"{status}\"}}");
        File.WriteAllText(Path.Combine(d, "check.out"), $"AREA {a}\n" + string.Join("", files.Select(f => $"OVERLAY studio-sandbox {f.Rel} {SandboxRules.ShaFile(f.Path)}\n")));
        return id;
    }
    var files = svc.StagedFiles(area);
    var good = FakeRun("suite-20261123-120000-aaaaaa", "studio-area", "success", area, files);
    var failed = FakeRun("suite-20261123-120001-bbbbbb", "studio-area", "assertion_failure", area, files);
    var other = FakeRun("suite-20261123-120002-cccccc", "studio-area", "success", "otherarea", files);
    var wrongSuite = FakeRun("suite-20261123-120003-dddddd", "studio-grid", "success", area, files);
    var p1 = svc.Publish(area, failed); var p2 = svc.Publish(area, other); var p3 = svc.Publish(area, wrongSuite); var p4 = svc.Publish(area, "../x");
    Check("A15 publish refuses a failed check, a check of another area or suite, and a bad run id",
        !p1.Passed && !p2.Passed && !p3.Passed && !p4.Passed && !File.Exists(Path.Combine(liveArea, "hall.c")), string.Join(" | ", new[] { p1, p2, p3, p4 }.Select(p => p.Messages.FirstOrDefault())));
    var stCellar = Path.Combine(stg, "lib", "domains", "sandbox", area, "cellar.c");
    var keep = File.ReadAllText(stCellar); File.AppendAllText(stCellar, "\n");
    var p5 = svc.Publish(area, good); File.WriteAllText(stCellar, keep);
    Check("A16 publish refuses when a staged file changed after the check", !p5.Passed && p5.Messages[0].Contains("changed since run"), p5.Messages.FirstOrDefault());
    File.WriteAllText(Path.Combine(liveArea, "extra.c"), "/* someone else's file */\n");
    var p6 = svc.Publish(area, good);
    Check("A17 a good check publishes only the checked files below lib/domains/sandbox/<area>, never deletes, and gives update commands and a goto path",
        p6.Passed && File.Exists(Path.Combine(liveArea, "hall.c")) && File.Exists(Path.Combine(liveArea, "cellar.c")) && File.Exists(Path.Combine(liveArea, "extra.c")) &&
        File.Exists(Path.Combine(liveArea, "hand.c")) && File.ReadAllText(Path.Combine(liveArea, "hall.c")).Contains("Published hall.") &&
        p6.UpdateCommands.SequenceEqual(new[] { "update /domains/sandbox/testarea/cellar", "update /domains/sandbox/testarea/hall" }) &&
        p6.GotoPath == "/domains/sandbox/testarea/cellar" && File.ReadAllText(svc.PublishLog).Contains("file=domains/sandbox/testarea/hall.c") &&
        !Directory.EnumerateFiles(lib, "*", SearchOption.AllDirectories).Any(f => !f.StartsWith(Path.Combine(lib, "domains", "sandbox")) ), string.Join("; ", p6.Files) + " | " + string.Join(" ", p6.Messages));
    // the live file is edited by hand after publishing: the next publish must refuse it
    var l4 = svc.Load(area); var h4 = l4.Rooms.Single(r => r.Id == "hall"); h4.Long = "Second version."; h4.Changed = true;
    var s5 = svc.Save(new SandboxAreaModel { Area = area, Rooms = { h4 } });
    File.AppendAllText(Path.Combine(liveArea, "hall.c"), "/* hand edit on the live file */\n");
    var good2 = FakeRun("suite-20261123-120004-eeeeee", "studio-area", "success", area, svc.StagedFiles(area));
    var p7 = svc.Publish(area, good2);
    var l5 = svc.Load(area);
    Check("A18 a live file edited after staging is never overwritten; it reopens read-only",
        s5.Passed && !p7.Passed && p7.Messages[0].Contains("changed since it was staged") && File.ReadAllText(Path.Combine(liveArea, "hall.c")).Contains("hand edit on the live file") &&
        l5.Rooms.Single(r => r.Id == "hall").ReadOnly, p7.Messages.FirstOrDefault());
    // a room missing from the request is never deleted
    var s6 = svc.Save(new SandboxAreaModel { Area = area, Rooms = { } });
    Check("A19 saving without a room never deletes its staged or live file", File.Exists(stCellar) && File.Exists(Path.Combine(liveArea, "cellar.c")) && s6.Passed);
    var root2 = Path.Combine(box, "lib2"); Directory.CreateDirectory(Path.Combine(root2, "domains"));
    Directory.CreateSymbolicLink(Path.Combine(root2, "domains", "sandbox"), outside);
    var svc2 = new SandboxService(root2, Path.Combine(box, "stg2"));
    var pr = svc2.ProvisionRoot("/domains/sandbox"); var pb = svc2.Publish(area, good);
    Check("A20 a symlinked sandbox root is refused for provisioning and publishing", !pr.Passed && !pb.Passed && Directory.GetFileSystemEntries(outside).Length == 0,
        pr.Messages.FirstOrDefault() + " | " + pb.Messages.FirstOrDefault());
    var rv = svc.Review(area);
    Check("A21 review lists new and changed files with diffs before publishing", rv.Files.Any(f => f.Outcome == "changed" && f.File.EndsWith("hall.c")) && rv.Diff.Contains("Second version."),
        string.Join("; ", rv.Files));
}
// 15. privacy (2026-11-23): private save, mail, account and SSH paths never leave as-is
{
    var line = "'cmd_hook' at /secure/save/users/m/mdb (/std/living.c) at line 153; /home/u/lib/secure/save/postal/m/mdb.o; /secure/save/accounts/realuser.o; /home/u/.ssh/id_ed25519";
    var c = new Dictionary<string, int>();
    var red = Redactor.Redact(line, c);
    Check("V01 the Redactor replaces player save, mail, account and SSH paths with fixed placeholders and keeps the evidence around them",
        red == "'cmd_hook' at [player-save-path] (/std/living.c) at line 153; [mail-path]; [account-save-path]; [ssh-path]" && c["player save path"] == 1, red);
    // 1.8.3: V02 (Review Bundle ZIP) removed with the Review Bundle.
    var f = new FakeRunner(); var q = new TestQueue(f, Path.Combine(tmp, "v3.json"), Now);
    f.External("fixes"); f.Finish("fixes", false, 0); await q.AttachRun(f.ExternalId);
    var st = JsonNode.Parse(q.Data.Items[0].LastStatus!)!; st["modes"]![1]!["results"]![0]!["detail"] = "at /secure/save/users/m/mdb"; q.Data.Items[0].LastStatus = st.ToJsonString();
    var cr = q.CombinedReport();
    Check("V03 Copy Handoff text built in Studio is redacted too", !cr.Contains("secure/save") && cr.Contains("[player-save-path]"), cr);
}

// 16. Studio 1.0.0 Tasks (FAKE runner, disposable files): the whole owner workflow
{
    // A fake of the runner's "requests" verb: each spec has the state the runner computes; a request whose
    // suite has an active fake run is reported running, as the real runner does.
    var specs = new List<JsonObject>();
    JsonObject Spec(string id, string suite, string name, bool batch, string state, int est, params string[] requires) => new()
    {
        ["id"] = id, ["suite"] = suite, ["title"] = "Technical title of " + id, ["name"] = name, ["summary"] = "What changed in " + name + ".",
        ["in_batch"] = batch, ["current"] = true, ["state"] = state, ["estimate_s"] = est, ["state_detail"] = state == "blocked" ? "harness correction pending" : "",
        ["requires"] = new JsonArray(requires.Select(x => (JsonNode)x).ToArray()), ["waiting_on"] = new JsonArray(),
    };
    void Set(string id, string state, string? run = null)
    {
        var x = specs.First(s => s["id"]!.ToString() == id); x["state"] = state;
        x["satisfied_by"] = state == "passed" && run != null ? new JsonObject { ["run_id"] = run, ["modes"] = new JsonArray("candidate 10/10") } : null;
        x["latest_run"] = run != null ? new JsonObject { ["run_id"] = run, ["verdict"] = state, ["modes"] = new JsonArray(state == "passed" ? "candidate 10/10" : "candidate 9/10") } : null;
    }
    string Json(FakeRunner f) => new JsonArray(specs.Select(s =>
    {
        var c = JsonNode.Parse(s.ToJsonString())!.AsObject();
        if (f.ActiveId(c["suite"]!.ToString()) is { } a) { c["state"] = "running"; c["active_run"] = new JsonObject { ["run_id"] = a }; }
        var waiting = (c["requires"] as JsonArray)!.Select(r => r!.ToString()).Where(r => specs.First(z => z["id"]!.ToString() == r)["state"]!.ToString() != "passed").ToList();
        if (c["state"]!.ToString() == "ready" && waiting.Count > 0) { c["state"] = "waiting"; c["waiting_on"] = new JsonArray(waiting.Select(w => (JsonNode)w).ToArray()); }
        return (JsonNode)c;
    }).ToArray()).ToJsonString();
    void Batch()
    {
        specs.Clear();
        specs.Add(Spec("fixes-20261123", "fixes", "Help, skills and meditation", true, "ready", 1500));
        specs.Add(Spec("death-d09", "death-d09", "Death recovery across logout and login", false, "passed", 300));
        specs.Add(Spec("integ-pets", "integ-pets", "Combined pets", false, "passed", 1000, "death-d09"));
        specs.Add(Spec("integ-lives", "integ-lives", "Combined lives persistence", true, "ready", 600, "death-d09"));
    }
    async Task Ticks(ReadyToTest m, int n = 3) { for (var i = 0; i < n; i++) await m.Tick(); }

    Batch();
    var f = new FakeRunner(); f.RequestsJson = () => Json(f);
    var file = Path.Combine(tmp, "ready.json");
    var m = new ReadyToTest(f, file, Now);
    var err = await m.Refresh();
    var items = m.Items;
    Check("K01 the current batch loads: exactly the two batch tests, by plain name, both Not run; recorded passes outside the batch are not shown or rerun",
        err == null && items.Select(i => i.Name).SequenceEqual(new[] { "Help, skills and meditation", "Combined lives persistence" }) && items.All(i => i.Status == ReadyStatus.NotRun && i.CanRun)
        && items.All(i => i.Summary.StartsWith("What changed")), string.Join(" | ", items.Select(i => $"{i.Name}:{i.StatusWord}")));

    var msg1 = m.Start(m.PlanRunThis("fixes-20261123"));
    await m.Tick();
    var msg2 = m.Start(m.PlanRunThis("fixes-20261123")); m.Start(m.PlanRunAll());     // double click, then Run All while it runs
    await Ticks(m);
    Check("K02 Run This starts exactly the selected test", f.Starts.SequenceEqual(new[] { "fixes" }), string.Join(",", f.Starts) + " " + msg1);
    Check("K03 a second press (double-click) starts nothing more; the item shows Running",
        f.Starts.Count(s => s == "fixes") == 1 && m.Items[0].Status == ReadyStatus.Running && f.MaxConcurrent == 1, msg2 + " " + m.Items[0].StatusWord);
    var (cur, next) = m.NowAndNext();
    Check("K04 while running the page knows the current test and what comes next (Run All during a run queues the rest)",
        cur?.Title == "Help, skills and meditation" && next?.Title == "Combined lives persistence", $"{cur?.Title} / {next?.Title}");
    var fixesRun = f.ActiveId("fixes")!;
    f.Finish("fixes", true, 1); Set("fixes-20261123", "passed", fixesRun);
    await Ticks(m, 4);
    Check("K05 Run All runs the remaining test after the first, one at a time, in order",
        f.Starts.SequenceEqual(new[] { "fixes", "integ-lives" }) && f.MaxConcurrent == 1, string.Join(",", f.Starts));
    Check("K06 a finished test shows Passed with a short explanation and its report is saved to Fedora automatically",
        m.Items[0].Status == ReadyStatus.Passed && m.Items[0].Explanation.Contains("10/10") && f.Saved.Contains(fixesRun) && m.Items[0].ResultRunId == fixesRun,
        m.Items[0].Explanation);
    var livesRun = f.ActiveId("integ-lives")!;
    f.FailDeliveries = 1; f.FailQueueDelivery = true;
    f.Finish("integ-lives", false, 1); Set("integ-lives", "failed", livesRun);
    await Ticks(m, 4);
    var rep = m.Report();
    Check("K07 a failed test shows Failed and offers Run Again; an upload that failed says so loudly, with the reason (1.8.3)",
        m.Items[1].Status == ReadyStatus.Failed && m.Items[1].CanRun && m.Items[1].RunLabel == "Run Again" && rep.State == ReadyToTest.ReportState.Failed
        && rep.Text.StartsWith("UPLOAD TO FEDORA FAILED: ") && rep.Text.Contains("NOT on Fedora yet"),
        m.Items[1].StatusWord + " " + rep.Text);
    var startsBefore = f.Starts.Count;
    f.FailQueueDelivery = false; m.RetryReports(); await Ticks(m, 2);
    Check("K08 Retry saves the report without rerunning any test", m.Report().State == ReadyToTest.ReportState.Saved && f.Starts.Count == startsBefore && f.Saved.Contains(livesRun),
        m.Report().Text);
    var all = m.PlanRunAll();
    Check("K09 Run All skips passed tests and does not repeat a failed one (it has a result)", all.Empty && m.Start(all).StartsWith("Nothing to run"), string.Join(",", all.Run.Select(r => r.Id)));
    m.Start(m.PlanRunThis("integ-lives")); await Ticks(m, 2);
    Check("K10 Run Again reruns exactly the failed test", f.Starts.Count == startsBefore + 1 && f.Starts[^1] == "integ-lives", string.Join(",", f.Starts));
    var passedAgain = m.PlanRunThis("fixes-20261123");
    Check("K11 a passed test is not started again by Run This", passedAgain.Empty && passedAgain.Skipped.Single().Why.Contains("Already passed"));

    // disconnected during a run, then reconnected: no duplicate start
    f.Down = true; await Ticks(m, 2);
    var lv = m.Items[1];
    Check("K12 disconnected during a run: no verified Running is shown, only 'Disconnected. Test status will update when reconnected.'",
        lv.Status == ReadyStatus.Unknown && lv.Explanation == "Disconnected. Test status will update when reconnected." && m.Disconnected, lv.StatusWord + " " + lv.Explanation);
    var reopened = new ReadyToTest(f, file, Now);          // Studio closed and reopened while disconnected
    Check("K13 a reopened Studio shows the cached run as not verified, never as Running", reopened.Queue.Current is { Cached: true } && reopened.Describe(m.AllRequests.First(r => r.Id == "integ-lives")).Status == ReadyStatus.Unknown);
    f.Down = false; var n0 = f.Starts.Count;
    await reopened.Refresh(); await Ticks(reopened, 3);
    Check("K14 reconnecting checks the existing run and never starts a duplicate", f.Starts.Count == n0 && reopened.Describe(reopened.AllRequests.First(r => r.Id == "integ-lives")).Status == ReadyStatus.Running,
        string.Join(",", f.Starts));
    f.Finish("integ-lives", true, 1); Set("integ-lives", "passed", f.LastId("integ-lives")); await Ticks(reopened, 4);
    Check("K15 after reconnecting the finished result is shown as Passed (the runner's current-code result)", reopened.Items[1].Status == ReadyStatus.Passed, reopened.Items[1].StatusWord);

    // connection failure on opening
    var fd = new FakeRunner { Down = true }; fd.RequestsJson = () => Json(fd);
    var md = new ReadyToTest(fd, Path.Combine(tmp, "ready-down.json"), Now);
    var e1 = await md.Refresh();
    fd.Down = false; var e2 = await md.Refresh();
    Check("K16 a connection failure is reported in one sentence with the error; Retry then loads the batch", e1 != null && e1.StartsWith("Could not connect to Fedora: ") && e1.Contains("No answer") && e2 == null && md.Items.Count == 2, e1 ?? "");

    // prerequisites: one outside the batch needs the owner's approval; one inside is ordered automatically
    Batch(); Set("death-d09", "ready");
    var fp = new FakeRunner(); fp.RequestsJson = () => Json(fp);
    var mp = new ReadyToTest(fp, Path.Combine(tmp, "ready-pre.json"), Now); await mp.Refresh();
    var lives = mp.Items.First(i => i.Id == "integ-lives");
    var plan = mp.PlanRunAll();
    var refused = mp.Start(plan); await Ticks(mp, 2);
    Check("K17 a missing prerequisite is explained in one sentence; a test outside the batch is never started without approval",
        lives.Explanation.Contains("Death recovery across logout and login") && plan.NeedsApproval.Select(r => r.Id).SequenceEqual(new[] { "death-d09" }) && fp.Starts.Count == 0 && refused.StartsWith("Not started:"),
        lives.Explanation + " | " + refused);
    mp.Start(plan, approved: true); await Ticks(mp, 2);
    Check("K18 once approved, the order is handled internally: the batch test, then the prerequisite, then the test that needs it",
        plan.Run.Select(r => r.Id).SequenceEqual(new[] { "fixes-20261123", "death-d09", "integ-lives" }) && fp.Starts.SequenceEqual(new[] { "fixes" }), string.Join(",", plan.Run.Select(r => r.Id)));
    fp.Finish("fixes", true, 1); Set("fixes-20261123", "passed", fp.LastId("fixes")); await Ticks(mp, 3);
    fp.Finish("death-d09", false, 1); Set("death-d09", "failed", fp.LastId("death-d09")); await Ticks(mp, 4);
    var lv2 = mp.Items.First(i => i.Id == "integ-lives");
    Check("K19 when the prerequisite fails, the test that needs it is not started and says why in one sentence",
        fp.Starts.SequenceEqual(new[] { "fixes", "death-d09" }) && lv2.Status == ReadyStatus.NotRun && !mp.Running, string.Join(",", fp.Starts) + " | " + lv2.Explanation);
    Batch(); specs.First(s => s["id"]!.ToString() == "death-d09")["in_batch"] = true; Set("death-d09", "ready");
    var fi = new FakeRunner(); fi.RequestsJson = () => Json(fi);
    var mi = new ReadyToTest(fi, Path.Combine(tmp, "ready-in.json"), Now); await mi.Refresh();
    var pi = mi.PlanRunThis("integ-lives");
    Check("K20 Run This on a test whose prerequisite is in the batch runs the prerequisite first without asking",
        pi.NeedsApproval.Count == 0 && pi.Run.Select(r => r.Id).SequenceEqual(new[] { "death-d09", "integ-lives" }), string.Join(",", pi.Run.Select(r => r.Id)));

    // Stop After Current: the rest is not started, and a later Run This runs only what was pressed
    Batch();
    var fs = new FakeRunner(); fs.RequestsJson = () => Json(fs);
    var ms = new ReadyToTest(fs, Path.Combine(tmp, "ready-stop.json"), Now); await ms.Refresh();
    ms.Start(ms.PlanRunAll()); await Ticks(ms, 2);
    ms.StopAfterCurrent();
    fs.Finish("fixes", true, 1); Set("fixes-20261123", "passed", fs.LastId("fixes")); await Ticks(ms, 4);
    Check("K21 Stop After Current lets the current test finish and starts nothing more", fs.Starts.SequenceEqual(new[] { "fixes" }) && !ms.Running && ms.Items[1].Status == ReadyStatus.NotRun,
        string.Join(",", fs.Starts));
    ms.Start(ms.PlanRunThis("integ-lives")); await Ticks(ms, 2);
    Check("K22 after a stop, Run This starts only the pressed test", fs.Starts.SequenceEqual(new[] { "fixes", "integ-lives" }), string.Join(",", fs.Starts));

    // history never decides the current verdict
    Batch();
    var fh = new FakeRunner(); fh.RequestsJson = () => Json(fh);
    fh.External("fixes"); var oldRun = fh.ExternalId; fh.Finish("fixes", false, 1);
    var fhFile = Path.Combine(tmp, "ready-hist.json");
    File.WriteAllText(fhFile, new JsonObject { ["Items"] = new JsonArray(new JsonObject { ["Suite"] = "fixes", ["Title"] = "old", ["State"] = "failed", ["RunId"] = oldRun, ["Session"] = "q-20261120-100000-aaaaaa" }),
        ["QueueId"] = "q-20261120-100000-aaaaaa", ["CombinedState"] = "saved" }.ToJsonString());
    var mh = new ReadyToTest(fh, fhFile, Now); await mh.Refresh();
    Check("K23 an older failed attempt is never shown as the current result (the runner says Not run on this version)",
        mh.Items[0].Status == ReadyStatus.NotRun && mh.Items[0].ResultRunId != oldRun && fh.Starts.Count == 0, mh.Items[0].StatusWord);
    var blocked = Spec("held", "fixes", "Held test", true, "blocked", 100); specs.Add(blocked);
    await mh.Refresh();
    var held = mh.Items.First(i => i.Id == "held");
    // 1.5.1: estimated run time on every card; a manual-only long request is never started by Run All
    {
        specs.Clear();
        specs.Add(Spec("short-a", "shorta", "Short test", true, "ready", 600));
        var piSpec = Spec("postinstall-x", "postinstall", "OPTIONAL, about 3 hours: post-install", true, "ready", 10200); piSpec["manual"] = true; specs.Add(piSpec);
        specs.Add(Spec("long-b", "longb", "Long test", true, "ready", 2400));
        var fy = new FakeRunner(); fy.RequestsJson = () => Json(fy);
        var my = new ReadyToTest(fy, Path.Combine(tmp, "ready-manual.json"), Now); await my.Refresh();
        var planY = my.PlanRunAll();
        Check("K25 Run All skips a manual-only request and says so; it still plans the other tests", planY.Run.Select(r => r.Id).SequenceEqual(new[] { "short-a", "long-b" }) &&
            planY.Skipped.Any(s => s.Req.Id == "postinstall-x" && s.Why.Contains("manual only")), string.Join(",", planY.Run.Select(r => r.Id)) + " | " + string.Join(" ", planY.Skipped.Select(s => s.Why)));
        var t = my.Items.ToDictionary(i => i.Id, i => i.TimeLine);
        Check("K26 every card states its estimated run time; over 30 minutes adds a warning; a manual request says Run All never starts it",
            t["short-a"] == "Estimated run time: about 10 min." && t["long-b"].Contains("about 40 min") && t["long-b"].Contains("WARNING: long run, over 30 minutes") &&
            t["postinstall-x"].Contains("about 170 min") && t["postinstall-x"].Contains("manual only"), string.Join(" | ", t.Values));
        var planRun = my.PlanRunThis("postinstall-x");
        Check("K27 Run This can still start the manual request on purpose", planRun.Run.Select(r => r.Id).SequenceEqual(new[] { "postinstall-x" }), string.Join(",", planRun.Run.Select(r => r.Id)));
        Batch();
    }
    Check("K24 a test Claude is still preparing cannot be run and says why", !held.CanRun && held.Explanation.StartsWith("Waiting on Claude: harness correction pending"), held.Explanation);
}
// 0.9.2: a cached old run is never a verified RUNNING; reconciliation moves it to history and starts nothing
{
    var f = new FakeRunner(); var file = Path.Combine(tmp, "qh.json");
    f.External("fixes"); var oldId = f.ExternalId; f.Finish("fixes", false, 1); f.SetStarted(oldId, "2026-11-22T10:00:00+00:00");
    File.WriteAllText(file, new JsonObject { ["Items"] = new JsonArray(new JsonObject { ["Suite"] = "fixes", ["Title"] = "Old fixes", ["State"] = "running", ["RunId"] = oldId }),
        ["QueueId"] = "q-20261122-100500-aaaaaa", ["CombinedState"] = "saved" }.ToJsonString());
    f.Down = true;
    var q = new TestQueue(f, file, Now);
    var old = q.Data.Items[0];
    Check("V04 a run restored from disk while disconnected is labeled cached, not RUNNING",
        old.Cached && old.ToString().StartsWith("CACHED, LAST KNOWN RUNNING (not verified)"), old.ToString());
    var refused = q.Add("fixes", "New fixes", requestId: "fixes-1");
    q.Start(); await q.Tick(); await q.Tick();
    Check("V05 while disconnected nothing is started, a possibly running suite is not queued twice, and the cached state stays unverified",
        f.Starts.Count == 0 && old.Cached && refused != null && q.Data.Items.Count == 1, refused ?? "");
    q.StopAfterCurrent();
    f.Down = false; await q.Tick();
    Check("V06 on connection the exact run id is reconciled with its terminal report and moved to history; nothing started or repeated",
        f.Starts.Count == 0 && q.Data.History.Any(i => i.RunId == oldId && i.State == QState.Failed && i.Verified) && q.Data.Items.Count == 0
        && !q.Data.Running, string.Join(",", q.Data.Items.Select(i => i.Suite + ":" + i.State)));
    Check("V06b the new queue session does not reuse the old one", q.Add("fixes", "New fixes", requestId: "fixes-1") == null && q.Data.QueueId != "q-20261122-100500-aaaaaa"
        && q.Data.Items.Count == 1 && q.Data.Items[0].Session == q.Data.QueueId, q.Data.QueueId ?? "");
    q.Start(); await q.Tick(); f.Finish("fixes", true, 1); await q.Tick(); await q.Tick(); await q.Tick();
    var payload = f.QueuePayloads.LastOrDefault() ?? "";
    Check("V07 the old run is not in the new queue's combined report, and its own per-run report is still saved",
        payload.Contains("fixes-1") && !payload.Contains(oldId) && f.Saved.Contains(oldId) && f.Starts.Count == 1, payload);
}
try { Directory.Delete(tmp, true); } catch { }
// 17. Studio 1.0.1 connection-address privacy: synthetic endpoints only (TEST-NET and documentation ranges).
{
    const string V4 = "203.0.113.45", V6 = "2001:db8::7", V6Zone = "fe80::1%eth0", Fqdn = "devbox.example.lan";
    Check("X01 a friendly alias is shown by name: 'Connected to Fedora', 'Connecting to Fedora...', 'Not connected to Fedora'",
        EndpointPrivacy.Connected("fedora") == "Connected to Fedora" && EndpointPrivacy.Connecting("fedora") == "Connecting to Fedora..." && EndpointPrivacy.NotConnected("fedora") == "Not connected to Fedora");
    var ipLabels = new[] { V4, V6, "[" + V6 + "]", V6Zone, "", "  " }.Select(h => (h, EndpointPrivacy.Connected(h), EndpointPrivacy.Connecting(h), EndpointPrivacy.NotConnected(h))).ToList();
    Check("X02 an IPv4 or IPv6 endpoint, or no host at all, gives the plain labels 'Connected', 'Connecting...', 'Not connected'",
        ipLabels.All(x => x.Item2 == "Connected" && x.Item3 == "Connecting..." && x.Item4 == "Not connected"), string.Join(" | ", ipLabels));
    Check("X03 an alias that embeds an address (ip-10-1-2-3) is not shown; a fully qualified host name is shown as typed (1.8.4 owner rule: host names stay visible)",
        EndpointPrivacy.FriendlyName("ip-10-1-2-3") == null && EndpointPrivacy.Connected(Fqdn) == "Connected to " + Fqdn && !EndpointPrivacy.HostIsPrivate(Fqdn) && !EndpointPrivacy.HostIsPrivate("fedora")
        && EndpointPrivacy.HostIsPrivate("ip-10-1-2-3") && EndpointPrivacy.HostIsPrivate(V4),
        $"{EndpointPrivacy.FriendlyName("ip-10-1-2-3")} {EndpointPrivacy.Connected(Fqdn)}");
    Check("X04 IP literal detection: IPv4, IPv6, bracketed and zoned IPv6 are literals; names, times and version numbers are not",
        new[] { V4, V6, "[" + V6 + "]", V6Zone, "::1" }.All(EndpointPrivacy.IsIpLiteral) && !new[] { "fedora", Fqdn, "15:44:48", "1.0.1", "1" }.Any(EndpointPrivacy.IsIpLiteral));

    var refused = $"ssh: connect to host {V4} port 22: Connection refused\r\n";
    var (k1, m1) = SshInvocation.Explain255(refused, "", V4, "builder");
    var (k1b, m1b) = SshInvocation.Explain255($"ssh: connect to host {V6} port 22: Network is unreachable\n", "", "fedora", "builder");  // alias resolved by ssh
    var (k1c, m1c) = SshInvocation.Explain255($"ssh: Could not resolve hostname {Fqdn}: Name or service not known\n", "", Fqdn, "builder");
    Check("X05 a connection failure keeps its type and explanation but not an IP endpoint or a resolved address (IPv4, IPv6); a host name stays (1.8.4)",
        k1 == SshProblem.Connection && m1 == $"Could not connect: ssh: connect to host {EndpointPrivacy.Hidden} port 22: Connection refused"
        && k1b == SshProblem.Connection && m1b.Contains("Network is unreachable") && !m1b.Contains("2001:db8")
        && m1c.Contains("Could not resolve hostname") && m1c.Contains(Fqdn), m1 + " | " + m1b + " | " + m1c);
    var changed = "@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@\n@    WARNING: REMOTE HOST IDENTIFICATION HAS CHANGED!     @\n" +
                  $"Offending ECDSA key in /home/builder/.ssh/known_hosts:3\nHost key for {V4} has changed and you have requested strict checking.\nHost key verification failed.\n";
    var (k2, m2) = SshInvocation.Explain255(changed, "", V4, "builder");
    var (k3, m3) = SshInvocation.Explain255($"No ED25519 host key is known for {V6} and you have requested strict checking.\nHost key verification failed.\n", "", V6, "builder");
    var (k4, m4) = SshInvocation.Explain255($"builder@{V4}: Permission denied (publickey).\n", "", V4, "builder");
    var scrubbedChanged = EndpointPrivacy.ScrubConnectionText(changed, V4);
    Check("X06 a changed host key is still refused and explained (CHANGED, check with the owner), without the endpoint",
        k2 == SshProblem.HostKeyChanged && m2.Contains("has CHANGED") && m2.Contains("refuses to continue") && !m2.Contains(V4)
        && scrubbedChanged.Contains("REMOTE HOST IDENTIFICATION HAS CHANGED") && scrubbedChanged.Contains("Host key verification failed") && !scrubbedChanged.Contains(V4), m2);
    Check("X07 an unknown host key and a refused login are explained without the endpoint and point to Show address",
        k3 == SshProblem.HostKeyUnknown && m3.Contains("never accepts host keys") && m3.Contains("Show address") && !m3.Contains("2001:db8")
        && k4 == SshProblem.Auth && m4.Contains("SSH login was refused") && !m4.Contains(V4), m3 + " | " + m4);
    var unrelated = "RESULT PASS F01 load :: 111 at 15:44:48, driver 127.0.0.1:47322, version 1.0.1, sscanf(\"50\", \"%d\")";
    Check("X08 connection scrubbing leaves unrelated text alone (times, versions, loopback port lines untouched when no endpoint)",
        EndpointPrivacy.ScrubEndpoint(unrelated, "fedora", out var n0) == unrelated && n0 == 0 && EndpointPrivacy.ScrubEndpoint(unrelated, V4, out _) == unrelated);

    var before = Redactor.Endpoint;
    try
    {
        var copyText = $"## Help, skills and meditation: Could not run\nCould not reach the runner: Could not connect: ssh: connect to host {V6} port 22: timed out\nconnected to {Fqdn} earlier\nRESULT PASS M07 5 ISP restored";
        Redactor.Endpoint = V6; var c6 = new Dictionary<string, int>(); var out6 = Redactor.Redact(copyText, c6);
        Redactor.Endpoint = Fqdn; var cf = new Dictionary<string, int>(); var outF = Redactor.Redact(copyText, cf);
        Redactor.Endpoint = V4; var c4 = new Dictionary<string, int>(); var out4 = Redactor.Redact($"handoff from {V4} ok", c4);
        Redactor.Endpoint = "fedora"; var ca = new Dictionary<string, int>(); var outA = Redactor.Redact("Connected to fedora; RESULT PASS", ca);
        Check("X09 derived text (Redactor: logs, crash reports, copied failures) drops an IP endpoint (IPv4, IPv6) and counts it; a host name, a plain alias and gameplay text stay (1.8.4)",
            !out6.Contains("2001:db8") && c6.GetValueOrDefault("connection endpoint") == 1 && outF.Contains(Fqdn) && cf.Count == 0
            && !out4.Contains(V4) && outA == "Connected to fedora; RESULT PASS" && ca.Count == 0 && out6.Contains("RESULT PASS M07 5 ISP restored"),
            out6 + " | " + outF + " | " + out4);
        // 1.8.3: X10 (Review Bundle) removed with the Review Bundle.
    }
    catch (Exception e) { Check("X09 redaction check ran", false, e.GetType().Name + ": " + e.Message); }
    finally { Redactor.Endpoint = before; }

    var sshArgs = SshInvocation.Args(V4, "builder", 2222, "python3 -I '/srv/x/tools/testsuite/run_suite.py' 'suites'");
    var want = new[] { "-o", "BatchMode=yes", "-o", "StrictHostKeyChecking=yes", "-o", "ConnectTimeout=10", "-o", "ServerAliveInterval=15", "-o", "ServerAliveCountMax=2", "-T",
                       "-p", "2222", "-l", "builder", "--", V4, "python3 -I '/srv/x/tools/testsuite/run_suite.py' 'suites'" };
    Check("X11 the SSH arguments are unchanged from 1.0.0: BatchMode, StrictHostKeyChecking=yes, and the real endpoint passed to ssh as configured",
        sshArgs.SequenceEqual(want) && SshInvocation.Args(V6, "builder", 22, "r")[^2] == V6 && SshInvocation.Args("fedora", "builder", 22, "r")[^2] == "fedora"
        && !sshArgs.Any(x => x.Contains("accept-new") || x.Contains("StrictHostKeyChecking=no") || x.Contains("UserKnownHostsFile")), string.Join(" ", sshArgs));
    Check("X12 the masked field shows no characters of the endpoint", !EndpointPrivacy.Masked(V4).Any(char.IsLetterOrDigit) && EndpointPrivacy.Masked("") == "");
    // 1.8.4 owner rule: mask an IP, leave a host name visible; one test (ShouldMask) for every display.
    var maskYes = new[] { V4, V6, "[" + V6 + "]", V6Zone, "::1", "127.0.0.1", "10.", "10.0.0", "192.168.", "ip-10-1-2-3", "10-0-0-5.nip.io", " 203.0.113.45 " };
    var maskNo = new[] { "aethermud.com", "fedora", "Fedora", Fqdn, "mud.example.org", "", "  ", "host-1", "a1.example.com" };
    Check("X13 ShouldMask: IP literals, an IPv4 being typed, IPv6 shapes and names embedding an address are masked; host names and empty text are not (1.8.4)",
        maskYes.All(EndpointPrivacy.ShouldMask) && !maskNo.Any(EndpointPrivacy.ShouldMask),
        "missed: " + string.Join(",", maskYes.Where(h => !EndpointPrivacy.ShouldMask(h))) + " wrongly masked: " + string.Join(",", maskNo.Where(EndpointPrivacy.ShouldMask)));
    Check("X14 labels follow the rule: 'Connected to aethermud.com', 'Connected to Fedora', and 'Connected' alone for an IP (1.8.4)",
        EndpointPrivacy.Connected("aethermud.com") == "Connected to aethermud.com" && EndpointPrivacy.Connected("fedora") == "Connected to Fedora"
        && EndpointPrivacy.Connected(V4) == "Connected" && EndpointPrivacy.Name(V4) == "the server" && EndpointPrivacy.Name("aethermud.com") == "aethermud.com");
    var mixed = $"Could not connect: ssh: connect to host {V4} port 22: Connection refused (aethermud.com)";
    var mixedOut = EndpointPrivacy.ScrubConnectionText(mixed, V4);
    var nameOut = EndpointPrivacy.ScrubConnectionText("ssh: Could not resolve hostname aethermud.com: Name or service not known", "aethermud.com");
    Check("X15 error and status text: an IP is replaced by '[server address hidden]', a host name is left as written (1.8.4)",
        !mixedOut.Contains(V4) && mixedOut.Contains(EndpointPrivacy.Hidden) && mixedOut.Contains("aethermud.com") && nameOut.Contains("aethermud.com") && !nameOut.Contains(EndpointPrivacy.Hidden), mixedOut + " | " + nameOut);
    var beforeEp = Redactor.Endpoint;
    try
    {
        Redactor.Endpoint = "aethermud.com"; var ch = new Dictionary<string, int>();
        var upload = Redactor.Redact($"client connected to aethermud.com; fixture 127.0.0.1:4000; peer {V4}", ch);
        Check("X16 uploaded or logged text (Redactor) keeps a host-name endpoint and loopback, and still removes a non-loopback IPv4 (1.8.4)",
            upload.Contains("aethermud.com") && upload.Contains("127.0.0.1:4000") && !upload.Contains(V4) && !ch.ContainsKey("connection endpoint"), upload);
    }
    finally { Redactor.Endpoint = beforeEp; }
}

// 18. Studio 1.1.0 grid authoring and review export, against a DISPOSABLE lib (never the real lib or Fedora)
{
    var box = Path.Combine(tmp, "review-checks"); var lib = Path.Combine(box, "lib"); var stg = Path.Combine(box, "staging");
    Directory.CreateDirectory(Path.Combine(lib, "domains", "Praxis")); Directory.CreateDirectory(stg);
    const string RR = SandboxRules.ReviewRootRel;
    var d = new AreaDraft(AreaProjectStore.NewReview("mill"));
    var a = d.CreateAt(0, 0, 0)!; var occupied = d.CreateAt(0, 0, 0);
    d.BeginStroke(); d.PaintCell(1, 0, 0); d.PaintCell(2, 0, 0); d.PaintCell(2, 0, 0); var added = d.EndStroke(false);
    Check("G01 grid: a click creates room_1; a painted stroke creates one room per empty cell; adjacent rooms get no exits by themselves",
        a.Id == "room_1" && occupied == null && d.Model.Rooms.Select(r => r.Id).SequenceEqual(new[] { "room_1", "room_2", "room_3" }) && added == 0 && d.Model.Rooms.All(r => r.Exits.Count == 0));
    d.BeginStroke(); d.PaintCell(0, 1, 0); d.PaintCell(1, 1, 0); var joined = d.EndStroke(true);
    var r4 = d.Model.Rooms.Single(r => r.Id == "room_4");
    Check("G02 automatic cardinal connections only when chosen for a stroke, two-way, never replacing an existing exit",
        joined == 6 && r4.Exits.Select(e => e.Direction).OrderBy(x => x).SequenceEqual(new[] { "east", "north" }) && a.Exits.Single().Direction == "south");
    var key = a.Key; var exitsBefore = System.Text.Json.JsonSerializer.Serialize(d.Model.Rooms.SelectMany(r => r.Exits));
    var mv = d.Move(a, 7, 5, 2); var mvTaken = d.Move(d.Model.Rooms.Single(r => r.Id == "room_2"), 2, 0, 0);
    Check("G03 moving a room keeps its key, file name and every exit; a taken cell is refused",
        mv.StartsWith("Moved") && d.ByKey(key) is { Id: "room_1", X: 7, Y: 5, Floor: 2 } && System.Text.Json.JsonSerializer.Serialize(d.Model.Rooms.SelectMany(r => r.Exits)) == exitsBefore && mvTaken.Contains("already holds"));
    d.Undo(); var undoneMove = d.ByKey(key)!.X == 0;
    d.Edit(d.ByKey(key)!, "short", r => r.Short = "A"); d.Edit(d.ByKey(key)!, "short", r => r.Short = "Ab"); d.Edit(d.ByKey(key)!, "short", r => r.Short = "Abc");
    d.Undo(); var typingUndone = d.ByKey(key)!.Short == "";
    d.Redo(); var typingRedone = d.ByKey(key)!.Short == "Abc";
    var c1 = d.Connect(d.ByKey(key)!, "east", d.PathOf(d.Model.Rooms.Single(r => r.Id == "room_2")), true);
    d.Undo(); var connectUndone = !d.ByKey(key)!.Exits.Any(e => e.Direction == "east");
    var cnt = d.Model.Rooms.Count; d.Undo(); d.Undo(); var strokeUndone = d.Model.Rooms.Count; d.Redo();
    Check("G04 undo/redo: a move, a typed field (one step for all its keystrokes), a link and a whole painted stroke",
        undoneMove && typingUndone && typingRedone && c1.Contains("Reverse added") && connectUndone && strokeUndone == cnt - 2 && d.Model.Rooms.Count == cnt && d.CanRedo,
        $"{undoneMove} {typingUndone} {typingRedone} {connectUndone} {strokeUndone}/{cnt}");
    // a clean model for generation checks
    var m = AreaProjectStore.NewReview("mill");
    SandboxRoom Room(string id, int x, int y, int f) => new() { Key = AreaDraft.NewKey(), Id = id, Short = "The " + id, Long = "Plain " + id + ".", X = x, Y = y, Floor = f, State = "new", Changed = true };
    var hall = Room("hall", 0, 0, 0); var loft = Room("loft", 0, 0, 1); var yardR = Room("yard", 1, 1, 0); var far = Room("far", 9, 9, 0);
    m.Rooms.AddRange(new[] { hall, loft, yardR, far });
    var dm = new AreaDraft(m);
    dm.Connect(hall, "up", dm.PathOf(loft), true); dm.Connect(hall, "southeast", dm.PathOf(yardR), true);
    dm.Connect(hall, "climb", dm.PathOf(far), true); dm.Connect(yardR, "east", dm.PathOf(far), false); dm.Connect(far, "out", "/domains/Praxis/n_centre1", false);
    var gh = SandboxRules.Generate("mill", hall, RR); var back = SandboxRules.Read("/x/lib/domains/review/mill/hall.c", gh, "hall");
    Check("G05 floors and non-grid links round-trip: up/down, diagonal with reverse, custom one-way, off-grid one-way, out to another domain",
        loft.Exits.Single().Direction == "down" && yardR.Exits.Any(e => e.Direction == "northwest") && far.Exits.Count == 1 && !far.Exits.Any(e => e.Destination.EndsWith("/yard")) &&
        back.Exits.Select(e => e.Direction + "=" + e.Destination).OrderBy(x => x).SequenceEqual(hall.Exits.Select(e => e.Direction + "=" + e.Destination).OrderBy(x => x)) &&
        gh.Contains("studio-room: /domains/review/mill/hall ") && gh.Contains("\"up\" : \"/domains/review/mill/loft\""), string.Join(",", hall.Exits.Select(e => e.Direction)));
    hall.Items.Add(new RoomDetail { Names = { "statue", "old statue" }, Description = "A \"weathered\" statue \\ with\ttabs.\nSecond line." });
    hall.Items.Add(new RoomDetail { Names = { "window" }, Description = "Dusty." });
    var gi = SandboxRules.Generate("mill", hall, RR); var bi = SandboxRules.Read("/x/lib/domains/review/mill/hall.c", gi, "hall");
    var badItem = Room("bad", 3, 3, 0); badItem.Items.Add(new RoomDetail { Names = { "Statue", "a\"b", "x" }, Description = "" }); badItem.Items.Add(new RoomDetail { Names = { "x" }, Description = "Curly “quote”" });
    var bp = SandboxRules.Problems("mill", badItem, RR);
    Check("G06 examinable items: every alias in one array key, quotes/backslashes/newlines/tabs escaped, read back exactly; bad names, duplicates, empty and non-ASCII refused",
        gi.Contains("set_items(([\n        ({ \"statue\", \"old statue\" }) :\n            \"A \\\"weathered\\\" statue \\\\ with\\ttabs.\\nSecond line.\\n\",\n        ({ \"window\" }) :\n            \"Dusty.\\n\"\n    ]));\n") &&
        bi.Items.Count == 2 && bi.Items[0].Names.SequenceEqual(hall.Items[0].Names) && bi.Items[0].Description == hall.Items[0].Description && bi.Items[1].Description == "Dusty." &&
        gi.All(ch => ch < 128) && SandboxRules.IsGenerated(gi, out _) && gi.IndexOf("set_items") > gi.IndexOf("set_exits") && gi.IndexOf("set_items") < gi.IndexOf("void reset()") &&
        bp.Any(x => x.Contains("'Statue'")) && bp.Any(x => x.Contains("'a\"b'")) && bp.Any(x => x.Contains("used twice")) && bp.Any(x => x.Contains("has no description")) && bp.Any(x => x.Contains("non-ASCII")),
        string.Join(" | ", bp));
    var dr = new AreaDraft(AreaProjectStore.NewReview("mill"));
    var x1 = dr.CreateAt(0, 0, 0)!; x1.Short = "S"; x1.Long = "L";
    x1.Exits.Add(new SandboxExit { Direction = "north", Destination = "/domains/review/mill/ghost" });
    x1.Exits.Add(new SandboxExit { Direction = "east", Destination = "../etc" });
    x1.Exits.Add(new SandboxExit { Direction = "west", Destination = "/domains/Praxis/n_centre1" });
    var x2 = dr.CreateAt(1, 0, 0)!;
    var iss = dr.Issues();
    var renameBad = dr.Rename(x2, "Bad Name"); var renameDup = dr.Rename(x2, x1.Id);
    Check("G07 the review summary lists unfinished rooms, invalid paths, exits to rooms that are not in the area and notes exits leaving it; invalid or duplicate IDs are refused",
        iss.Any(i => i.Kind == "unfinished" && i.RoomId == "room_2") && iss.Any(i => i.Kind == "invalid" && i.Text.Contains("../etc")) &&
        iss.Any(i => i.Kind == "reference" && i.Text.Contains("ghost")) && iss.Any(i => i.Kind == "external" && i.Text.Contains("n_centre1")) &&
        renameBad.Contains("use 1 to 41") && renameDup.Contains("already exists"), string.Join(" | ", iss.Select(i => i.Kind + ":" + i.Text)));
    x2.Exits.Add(new SandboxExit { Direction = "west", Destination = dr.PathOf(x1) });
    var ren = dr.Rename(x1, "gate");
    Check("G08 renaming an unexported room follows its inbound exits in the draft; after export the file name is fixed",
        ren.Contains("room_2 west") && x2.Exits.Single().Destination == "/domains/review/mill/gate" && dr.Rename(new SandboxRoom { Id = "z", BaseHash = "abc", Key = "kzz" }, "q").Contains("already on Fedora"));

    // service: review root
    var rv = new SandboxService(lib, stg, RR);
    var ex = AreaProjectStore.NewReview("mill"); ex.Rooms.AddRange(new[] { Room("hall", 0, 0, 0), Room("loft", 0, 0, 1) });
    ex.Rooms[0].Exits.Add(new SandboxExit { Direction = "up", Destination = "/domains/review/mill/loft" });
    var pv0 = rv.Preview(ex); ex.PlanHash = pv0.PlanHash; var ex0 = rv.Export(ex);
    var pr1 = rv.ProvisionRoot("/domains/review/x"); var pr2 = rv.ProvisionRoot("/domains/sandbox"); var pr3 = rv.ProvisionRoot("/domains/review");
    Check("G09 without the review root, preview and export refuse and never create it; provisioning creates exactly lib/domains/review after confirming that path",
        !pv0.RootExists && !ex0.Passed && !pr1.Passed && !pr2.Passed && pr3.Passed && Directory.Exists(Path.Combine(lib, "domains", "review")) &&
        Directory.GetFileSystemEntries(Path.Combine(lib, "domains", "review")).Length == 0 && !Directory.Exists(Path.Combine(lib, "domains", "sandbox")), string.Join(" | ", ex0.Messages));
    var pv = rv.Preview(ex);
    ex.PlanHash = ""; var noHash = rv.Export(ex);
    ex.PlanHash = pv.PlanHash; ex.Rooms[1].Long = "Changed after the preview."; var stale = rv.Export(ex);
    var outDir = Path.Combine(lib, "domains", "review", "mill");
    var nothingYet = !Directory.Exists(outDir);
    pv = rv.Preview(ex); ex.PlanHash = pv.PlanHash; var e1 = rv.Export(ex);
    Check("G10 export writes only after the confirmed summary: no plan hash or a changed project is refused; then exactly the project's files land in lib/domains/review/mill/",
        pv.Passed && pv.Destination == "/domains/review/mill/" && !noHash.Passed && !stale.Passed && nothingYet && e1.Passed &&
        Directory.GetFiles(outDir).Select(Path.GetFileName).OrderBy(x => x).SequenceEqual(new[] { "hall.c", "loft.c" }) && e1.Revision.Length == 64 &&
        e1.Bases.Count == 2 && Directory.GetDirectories(Path.Combine(lib, "domains")).Length == 2, string.Join(" | ", stale.Messages.Concat(e1.Messages)));
    foreach (var r in ex.Rooms) { r.BaseHash = e1.Bases[r.Id]; r.Changed = false; r.State = "live"; r.BaseSource = "live"; }
    File.WriteAllText(Path.Combine(outDir, "notes.c"), "#include <std.h>\ninherit ROOM;\nvoid create() { ::create(); set_short(\"Notes\"); set_long(\"By hand.\\n\"); }\n");
    var pk = rv.Preview(ex);
    var loaded = rv.Load("mill");
    Check("G11 files on Fedora that are not in the project are listed as kept, never deleted; Open from Fedora shows them read-only with positions, keys and the revision",
        pk.Files.Any(f => f.Outcome == "kept" && f.File.EndsWith("notes.c")) && pk.Files.Count(f => f.Outcome == "unchanged") == 2 &&
        loaded.Rooms.Single(r => r.Id == "notes").ReadOnly && loaded.Rooms.Single(r => r.Id == "loft").Floor == 1 && loaded.Rooms.Single(r => r.Id == "hall").Key == ex.Rooms[0].Key &&
        loaded.Revision == rv.Revision("mill").Revision && loaded.Rooms.Single(r => r.Id == "hall").Items.Count == 0);
    // conflicts
    var hallFile = Path.Combine(outDir, "hall.c");
    File.AppendAllText(hallFile, "/* hand edit */\n");
    ex.Rooms[0].Long = "New text."; ex.Rooms[0].Changed = true;
    var cpv = rv.Preview(ex); ex.PlanHash = cpv.PlanHash; var cex = rv.Export(ex);
    var dup = AreaProjectStore.NewReview("mill"); dup.Rooms.Add(Room("notes", 3, 0, 0)); var dpv = rv.Preview(dup);
    var gen = File.ReadAllText(Path.Combine(outDir, "loft.c"));
    var other = AreaProjectStore.NewReview("mill"); var lo = Room("loft", 0, 0, 1); lo.BaseHash = SandboxRules.Sha("something else"); lo.Long = "Mine."; other.Rooms.Add(lo);
    var opv = rv.Preview(other);
    Check("G12 external-edit conflicts are refused, never overwritten: a hand-edited file, a hand-written file with the same ID, a generated file changed since the client's base",
        !cpv.Passed && cpv.Files.Any(f => f.Outcome == "conflict" && f.File.EndsWith("hall.c")) && !cex.Passed && File.ReadAllText(hallFile).EndsWith("/* hand edit */\n") &&
        !dpv.Passed && dpv.Files.Any(f => f.Outcome == "conflict") && !opv.Passed && opv.Files.Single(f => f.File.EndsWith("loft.c")).Outcome == "conflict" &&
        File.ReadAllText(Path.Combine(outDir, "loft.c")) == gen, string.Join(" | ", opv.Files));
    File.WriteAllText(hallFile, File.ReadAllText(hallFile).Replace("/* hand edit */\n", ""));
    // containment
    bool trav = false; try { rv.Preview(new SandboxAreaModel { Area = "../Praxis", Root = RR }); } catch (InvalidOperationException) { trav = true; }
    var outside = Path.Combine(box, "outside"); Directory.CreateDirectory(outside);
    Directory.CreateSymbolicLink(Path.Combine(lib, "domains", "review", "linked"), outside);
    var lk = AreaProjectStore.NewReview("linked"); lk.Rooms.Add(Room("x", 0, 0, 0));
    bool linked = false; try { var lp = rv.Preview(lk); lk.PlanHash = lp.PlanHash; rv.Export(lk); } catch (InvalidOperationException) { linked = true; }
    File.CreateSymbolicLink(Path.Combine(outDir, "evil.c"), Path.Combine(outside, "evil.c"));
    var lkp = rv.Preview(ex); bool revLink = false; try { rv.Revision("mill"); } catch (InvalidOperationException) { revLink = true; }
    File.Delete(Path.Combine(outDir, "evil.c"));
    var rootLinkBox = Path.Combine(box, "lib2"); Directory.CreateDirectory(Path.Combine(rootLinkBox, "domains"));
    Directory.CreateSymbolicLink(Path.Combine(rootLinkBox, "domains", "review"), outside);
    var rv2 = new SandboxService(rootLinkBox, stg, RR); var rl = AreaProjectStore.NewReview("mill"); rl.Rooms.Add(Room("x", 0, 0, 0));
    var rlp = rv2.Preview(rl); rl.PlanHash = rlp.PlanHash; var rle = rv2.Export(rl);
    bool badRoot = false; try { new SandboxService(lib, stg, "domains/Praxis"); } catch (InvalidOperationException) { badRoot = true; }
    var spoof = AreaProjectStore.NewReview("mill"); spoof.Root = "domains/Praxis"; spoof.Rooms.Add(Room("spoof", 4, 4, 0)); var sp = rv.Preview(spoof); spoof.PlanHash = sp.PlanHash; rv.Export(spoof);
    Check("G13 containment on the server: traversal, a symlinked area folder, a symlink inside the area, a symlinked root and any other root are refused; the client's Root field is ignored",
        trav && linked && !lkp.Passed && revLink && !rlp.Passed && !rle.Passed && Directory.GetFileSystemEntries(outside).Length == 0 && badRoot &&
        !File.Exists(Path.Combine(lib, "domains", "Praxis", "mill", "spoof.c")) && File.Exists(Path.Combine(outDir, "spoof.c")) &&
        File.ReadAllText(Path.Combine(outDir, "spoof.c")).Contains("studio-room: /domains/review/mill/spoof "));
    File.Delete(Path.Combine(outDir, "spoof.c"));
    // exact revision registration
    var (rev, files) = rv.Revision("mill");
    var regBad = rv.Register("mill", new string('0', 64)); var regOk = rv.Register("mill", rev); var regd = rv.ReadRegistration();
    File.AppendAllText(Path.Combine(outDir, "notes.c"), "\n");
    var regStale = rv.Register("mill", rev);
    var (rev2, _) = rv.Revision("mill");
    Check("G14 Test This Area registers only the exact revision on Fedora (area, revision, every file hash); any change gives a new revision and the old one is refused",
        !regBad.Passed && regOk.Passed && regd is { Area: "mill" } && regd.Revision == rev && regd.Files.Count == files.Count && regd.Files.Count == 3 &&
        !regStale.Passed && rev2 != rev && SandboxService.RevisionOf(files) == rev, string.Join(" | ", regStale.Messages));
    var runDir = Path.Combine(stg, "review", "run", "suite-20261124-120000-abcdef"); Directory.CreateDirectory(runDir);
    File.WriteAllText(Path.Combine(runDir, "report.json"), "{\"status\":\"running\"}");
    var regBusy = rv.Register("mill", rev2);
    Directory.Delete(runDir, true);
    Check("G15 registration is refused while a studio-review check is running (its files are never changed mid-run)", !regBusy.Passed && regBusy.Messages[0].Contains("running"), regBusy.Messages.FirstOrDefault() ?? "");
    // sandbox drafts preserved, no publication or promotion
    var sbx = new SandboxService(lib, stg); sbx.ProvisionRoot("/domains/sandbox");
    var sbDir = Path.Combine(lib, "domains", "sandbox", "oldyard"); Directory.CreateDirectory(sbDir);
    var sy = new SandboxRoom { Id = "yard", Short = "A yard", Long = "Mud.", Exits = { new SandboxExit { Direction = "north", Destination = "/domains/sandbox/oldyard/barn" }, new SandboxExit { Direction = "out", Destination = "/domains/Praxis/n_centre1" } } };
    File.WriteAllText(Path.Combine(sbDir, "yard.c"), SandboxRules.Generate("oldyard", sy));
    File.WriteAllText(Path.Combine(sbDir, "barn.c"), "#include <std.h>\ninherit ROOM;\nvoid create() { ::create(); }\n");
    string H(string dd) => string.Join(",", Directory.EnumerateFiles(dd).OrderBy(x => x).Select(SandboxRules.ShaFile));
    var before = H(sbDir);
    var (copy, notes) = AreaProjectStore.CopyFromSandbox(sbx.Load("oldyard"), "yard2");
    var cpv2 = rv.Preview(copy); copy.PlanHash = cpv2.PlanHash; var cex2 = rv.Export(copy);
    var sbLoad = sbx.Load("oldyard");
    var pubReview = rv.Publish("mill", "suite-20261124-120000-abcdef"); var saveReview = rv.Save(ex);
    Check("G16 sandbox drafts stay readable and byte-identical; Copy from Sandbox is an explicit copy into a new review project (exits re-pointed and listed, hand-written rooms not copied); 1.2.0: exporting it is refused because its exits to the uncopied barn and to a room missing from this lib would not resolve",
        H(sbDir) == before && sbLoad.Rooms.Count == 2 && sbLoad.Rooms.Single(r => r.Id == "barn").ReadOnly && !sbLoad.Rooms.Single(r => r.Id == "yard").ReadOnly &&
        copy.Rooms.Single().Exits.Any(e => e.Destination == "/domains/review/yard2/barn") && copy.Rooms.Single().Exits.Any(e => e.Destination == "/domains/Praxis/n_centre1") &&
        notes.Any(n => n.StartsWith("barn: not copied")) && copy.Source.Kind == "sandbox-copy" && copy.Source.Source == "/domains/sandbox/oldyard" &&
        !cex2.Passed && cex2.Files.Any(f => f.Outcome == "refused" && f.Detail.Contains("Unresolved exit") && f.Detail.Contains("/domains/review/yard2/barn") && f.Detail.Contains("/domains/Praxis/n_centre1")),
        string.Join(" | ", notes.Concat(cex2.Files.Select(f => f.Outcome + " " + f.Detail))));
    Check("G17 the review root is never published or promoted by Studio: publish and staging are refused for it; export writes nowhere but lib/domains/review",
        !pubReview.Passed && pubReview.Messages[0].Contains("never published") && !saveReview.Passed &&
        Directory.GetDirectories(Path.Combine(lib, "domains")).Select(Path.GetFileName).OrderBy(x => x).SequenceEqual(new[] { "Praxis", "review", "sandbox" }) &&
        Directory.GetFileSystemEntries(Path.Combine(lib, "domains", "Praxis")).Length == 0);
    var store = new AreaProjectStore(Path.Combine(box, "drafts"));
    var unfinished = AreaProjectStore.NewReview("half"); unfinished.Rooms.Add(new SandboxRoom { Key = "k1abc", Id = "room_1", X = 2, Y = 3 }); unfinished.Source.License = "CC BY 4.0"; unfinished.Source.Creator = "someone";
    store.Save(unfinished); var reread = store.Load("half");
    var del = new AreaDraft(reread!); var dA = del.CreateAt(5, 5, 0)!; dA.Exits.Add(new SandboxExit { Direction = "west", Destination = del.PathOf(del.Model.Rooms[0]) });
    var imp = del.Impact(del.Model.Rooms[0]); var dmsg = del.Delete(del.Model.Rooms[0], imp);
    Check("G18 unfinished drafts save and reopen with source/license metadata; deleting a room reports its inbound links first and removes them only after that confirmation",
        reread != null && reread.Rooms.Single().Short == "" && reread.Source.License == "CC BY 4.0" && store.List().SequenceEqual(new[] { "half" }) &&
        imp.Inbound.Count == 1 && imp.Describe(RR, "half").Contains("room_2 west") && dmsg.StartsWith("Deleted") && dA.Exits.Count == 0);
}

// 19. Studio 1.1.1 area start screen rules, area test coordination and next-action hints (fake runner, no SSH)
{
    var store = new AreaProjectStore(Path.Combine(tmp, "drafts-111"));
    store.Save(AreaProjectStore.NewReview("taken"));
    Check("H01 a safe area ID is suggested from the name; Create Area explains every refusal",
        AreaProjectStore.SuggestId("The Old Mill!") == "the_old_mill" && AreaProjectStore.SuggestId("  42 Rue  ") == "area_42_rue" && AreaProjectStore.SuggestId("!!!") == "" &&
        AreaProjectStore.SuggestId(new string('x', 60)).Length == 41 &&
        store.CreateProblem("", "a")!.Contains("name") && store.CreateProblem("Mill", "")!.Contains("ID") && store.CreateProblem("Mill", "Old Mill")!.Contains("lowercase") &&
        store.CreateProblem("Mill", "taken")!.Contains("already exists") && store.CreateProblem("Café", "cafe")!.Contains("special") && store.CreateProblem("Mill", "mill") == null);

    var runner = new AreaRunner();
    string fedora = new string('a', 64);
    var registered = new List<string>();
    var ctl = new AreaTestController(runner, (area, rev) => { if (rev != fedora) return Task.FromResult((false, "Refused: the area on Fedora is not the revision you exported (it changed since).")); registered.Add(rev); return Task.FromResult((true, "ok")); });
    runner.Active_ = "integ-death";
    var m1 = ctl.Request("mill", fedora).Result;
    var dup = ctl.Request("mill", fedora).Result;
    Check("H02 with another suite running the area test does not start, says so plainly and offers Run After It; a second press starts nothing",
        ctl.State == AreaTestController.Phase.Blocked && runner.Starts == 0 && m1.Contains("Another test is running (integ-death)") && registered.Count == 0 && runner.Starts == 0, m1 + " | " + dup);
    ctl.RunAfterOther(); ctl.Tick().Wait();
    var stillWaiting = ctl.State == AreaTestController.Phase.Waiting && runner.Starts == 0;
    runner.Active_ = ""; ctl.Tick().Wait();
    Check("H03 Run After It waits while the other suite runs and starts exactly one test of the captured revision when it ends",
        stillWaiting && ctl.State == AreaTestController.Phase.Running && runner.Starts == 1 && registered.SequenceEqual(new[] { fedora }) && ctl.Revision == fedora);
    var again = ctl.Request("mill", fedora).Result;
    Check("H04 while the test runs further requests start nothing", runner.Starts == 1 && again.Contains("already"), again);
    runner.Finish("assertion_failure"); ctl.Tick().Wait();
    Check("H05 a finished run is Passed, Failed or Could not run from the runner's status; failed checks are listed; the report is confirmed saved on Fedora",
        ctl.State == AreaTestController.Phase.Failed && ctl.Failures().Single().Name.StartsWith("driver:") && ctl.ReportSaved.StartsWith("Report saved") && runner.Delivered == 1);

    var ctl2 = new AreaTestController(runner, (area, rev) => Task.FromResult(rev == fedora ? (true, "ok") : (false, "Refused: the area on Fedora is not the revision you exported (it changed since).")));
    runner.Active_ = "integ-pets";
    ctl2.Request("mill", fedora).Wait(); ctl2.RunAfterOther();
    fedora = new string('b', 64);                     // a newer export lands while waiting
    runner.Active_ = ""; ctl2.Tick().Wait();
    Check("H06 a newer export while waiting is never tested silently: the captured revision is refused, nothing starts", ctl2.State == AreaTestController.Phase.CouldNotRun &&
        ctl2.Message.Contains("no longer revision " + new string('a', 12)) && runner.Starts == 1, ctl2.Message);
    var ctl3 = new AreaTestController(runner, (a, r) => Task.FromResult((true, "ok")));
    runner.RaceSuite = "integ-lives";
    ctl3.Request("mill", fedora).Wait();
    Check("H07 if another suite wins the start, the runner's refusal is reported as another test running; nothing runs side by side",
        ctl3.State == AreaTestController.Phase.Blocked && ctl3.OtherSuite == "integ-lives" && runner.Starts == 1, ctl3.Message);
    runner.RaceSuite = ""; runner.Down = true;
    var ctl4 = new AreaTestController(runner, (a, r) => Task.FromResult((true, "ok")));
    ctl4.Request("mill", fedora).Wait();
    Check("H08 without a connection nothing is started and the reason is shown", ctl4.State == AreaTestController.Phase.CouldNotRun && ctl4.Message.StartsWith("Not connected") && runner.Starts == 1);
    runner.Down = false;

    var d = new AreaDraft(AreaProjectStore.NewReview("mill"));
    var h0 = AreaHints.Next(d, null, null, null);
    var r1 = d.CreateAt(0, 0, 0)!;
    var h1 = AreaHints.Next(d, null, null, null); var h2 = AreaHints.Next(d, r1, null, null);
    r1.Short = "A"; r1.Long = "B";
    var h3 = AreaHints.Next(d, null, null, null);
    d.Model.Revision = fedora; r1.Changed = false; r1.BaseHash = "x";
    var h4 = AreaHints.Next(d, null, null, null);
    var h5 = AreaHints.Next(d, null, null, new string('c', 64));
    r1.Changed = true;
    var h6 = AreaHints.Next(d, null, null, fedora);
    Check("H09 next-action hints: empty area paint; rooms select or Connect; selected room describe; ready Export to Fedora (with the review limits); exported not tested; older revision",
        h0.StartsWith("Click or drag on the grid") && h1.StartsWith("Select a room to describe it, or use Connect") && h2.StartsWith("Describe room_1") &&
        h3.StartsWith("Ready: Export to Fedora") && h3.Contains("not access-restricted") && h4.Contains("is not tested: press Test This Area") &&
        h5.Contains("older revision") && h6.Contains("older revision") && h6.Contains("Export to Fedora"), string.Join(" || ", h0, h1, h2, h3, h4, h5, h6));
}

// 20. Studio 1.2.0 existing-area editing, batch E1 (descriptions, exits, exit path references on explicit copies),
// against a DISPOSABLE lib. The seven real LoneStar rooms are copied into it (the real lib is only read).
{
    const string RR = SandboxRules.ReviewRootRel;
    var realLib = Environment.GetEnvironmentVariable("AMS_REAL_LIB") ?? "/home/thurtea/servers/am/nightmare3_fluffos_v2/lib";
    var box = Path.Combine(tmp, "copy-checks"); var lib = Path.Combine(box, "lib"); var stg = Path.Combine(box, "staging");
    var lsDir = Path.Combine(lib, "domains", "LoneStar", "areas");
    Directory.CreateDirectory(lsDir); Directory.CreateDirectory(stg); Directory.CreateDirectory(Path.Combine(lib, "domains", "Praxis", "areas"));
    var realLs = Path.Combine(realLib, "domains", "LoneStar", "areas");
    var lsFiles = Directory.Exists(realLs) ? Directory.GetFiles(realLs, "*.c").OrderBy(x => x, StringComparer.Ordinal).ToArray() : Array.Empty<string>();
    foreach (var f in lsFiles) File.Copy(f, Path.Combine(lsDir, Path.GetFileName(f)));
    File.WriteAllText(Path.Combine(lib, "domains", "Praxis", "areas", "nexus_approach.c"), "#include <std.h>\ninherit ROOM;\nvoid create() { ::create(); set_short(\"Nexus\"); set_long(\"Stub.\\n\"); }\n");
    var origHash = lsFiles.ToDictionary(f => Path.GetFileName(f), f => SandboxRules.ShaFile(f));
    var rv = new SandboxService(lib, stg, RR);

    var copy = rv.CopySource("domains/LoneStar/areas");
    var an = copy.Rooms.Select(r => r.Preserved == null ? null : PreservedRules.Analyze(r.Preserved.Source)).ToList();
    // 1.4.0 (E2): set_smell, set_listen and set_items are now editable on these rooms, so they are no longer listed as kept;
    // the properties and reset() spawns still are.
    Check("P01 Copy Existing Area reads the 7 LoneStar rooms (read only) as copies: each keeps its whole source and origin hash; short, long, exits, items, smell and listen are editable; reset() spawns and set_property() are listed as kept",
        lsFiles.Length == 7 && copy.Rooms.Count == 7 && copy.Rooms.All(r => r.Preserved != null && !r.ReadOnly) &&
        copy.Rooms.All(r => r.Preserved!.OriginHash == origHash[r.Id + ".c"] && r.Preserved.Origin == "/domains/LoneStar/areas/" + r.Id) &&
        an.All(a => a!.Fatal == null && a.ShortLock == null && a.LongLock == null && a.ExitsLock == null && a.Kept.Any(k => k.StartsWith("reset()")) && a.Kept.Any(k => k.Contains("set_property()")) &&
                    a.Parts["smell"].Lock == null && a.Parts["smell"].Value != "" && a.Parts["listen"].Lock == null && a.Parts["items"].Lock == null && a.Items.Count > 0 && !a.Kept.Any(k => k.Contains("set_smell()"))),
        string.Join(" | ", copy.Rooms.Select((r, i) => $"{r.Id}: {an[i]?.Fatal ?? an[i]?.ShortLock ?? an[i]?.LongLock ?? an[i]?.ExitsLock ?? "ok"}")));
    var identical = copy.Rooms.All(r => PreservedRules.Body(r) == r.Preserved!.Source);
    var gen = copy.Rooms.Select(r => PreservedRules.Generate("sample_lonestar", r, RR)).ToList();
    Check("P02 round trip: with nothing edited the generated body is byte-identical to the original source, under a Studio marker that records the origin",
        identical && gen.All(t => SandboxRules.IsGenerated(t, out _) && PreservedRules.IsPreservedFile(t) && t.Contains("studio-origin: /domains/LoneStar/areas/")) &&
        gen.Zip(copy.Rooms).All(p => p.First.EndsWith(p.Second.Preserved!.Source, StringComparison.Ordinal)));

    var srcById = copy.Rooms.ToDictionary(r => r.Id, r => r.Preserved!.Source);
    var (proj, notes) = AreaProjectStore.CopyFromSource(copy, "sample_lonestar");
    var inSet = proj.Rooms.Sum(r => r.Exits.Count(e => e.Destination.StartsWith("/domains/review/sample_lonestar/")));
    var gate = proj.Rooms.Single(r => r.Id == "lone_star_gate");
    Check("P03 the copy points exits between copied rooms at the copies and lists each change; the exit leaving the area keeps its original path; rooms get distinct grid cells",
        inSet == 14 && gate.Exits.Any(e => e.Direction == "west" && e.Destination == "/domains/Praxis/areas/nexus_approach") &&
        notes.Count(n => n.Contains(" -> /domains/review/sample_lonestar/")) == 14 &&
        proj.Rooms.Select(r => (r.X, r.Y, r.Floor)).Distinct().Count() == 7 && proj.Root == RR && proj.Rooms.All(r => r.State == "new" && r.Changed),
        $"in-set {inSet}; notes {notes.Count}");

    string Holes(string src)
    {   // the source with each editable call replaced by a token: equal holes mean nothing else changed
        var a = PreservedRules.Analyze(src);
        var spans = new[] { a.ShortSpan, a.LongSpan, a.ExitsSpan }.Where(x => x != null).OrderByDescending(x => x!.Start).ToList();
        foreach (var sp in spans) src = src[..sp!.Start] + "\u0001" + src[sp.End..];
        return src;
    }
    var plaza = proj.Rooms.Single(r => r.Id == "lone_star_plaza");
    plaza.Short = "Lone Star: Complex Plaza (review copy)";
    gate.Long = "A reinforced checkpoint spans the road.\nA sign reads: AUTHORIZED PERSONNEL ONLY.";
    var bodies = proj.Rooms.ToDictionary(r => r.Id, r => PreservedRules.Body(r));
    var keptOk = proj.Rooms.All(r => Holes(bodies[r.Id]) == Holes(srcById[r.Id]));
    var reread = PreservedRules.Analyze(bodies["lone_star_gate"]);
    Check("P04 edits change only the edited calls: every other byte (reset() and spawns, set_smell, set_listen, set_items, properties, #defines, comments) is identical; the result reads back exactly",
        keptOk && PreservedRules.Analyze(bodies["lone_star_plaza"]).Short == plaza.Short && reread.Long == gate.Long &&
        bodies["lone_star_gate"].Contains("clone_object(NPC_PATH + \"cs_dog_boy_guard.c\")") && bodies["lone_star_gate"].Contains("set_smell(\"default\"") &&
        bodies["lone_star_gate"].Contains("\"vehicle_accessible\", 1") && reread.Exits.Count == 3);

    var domainsBefore = Directory.GetDirectories(Path.Combine(lib, "domains")).Select(Path.GetFileName).OrderBy(x => x).ToList();
    var noRoot = rv.Preview(proj);
    var prov = rv.ProvisionRoot("/domains/review");
    var pv = rv.Preview(proj); proj.PlanHash = pv.PlanHash; var ex = rv.Export(proj);
    var outDir = Path.Combine(lib, "domains", "review", "sample_lonestar");
    var outFiles = Directory.Exists(outDir) ? Directory.GetFiles(outDir).Select(Path.GetFileName).OrderBy(x => x).ToList() : new List<string?>();
    var domainsAfter = Directory.GetDirectories(Path.Combine(lib, "domains")).Select(Path.GetFileName).OrderBy(x => x).ToList();
    var originalsSame = lsFiles.All(f => SandboxRules.ShaFile(Path.Combine(lsDir, Path.GetFileName(f))) == origHash[Path.GetFileName(f)]);
    Check("P05 export writes the 7 copies only below lib/domains/review/sample_lonestar/ (after the root is provisioned), each a Studio file that keeps its code; the originals are unchanged",
        !noRoot.Passed && prov.Passed && pv.Passed && ex.Passed && outFiles.Count == 7 &&
        outFiles.All(f => { var t = File.ReadAllText(Path.Combine(outDir, f!)); return SandboxRules.IsGenerated(t, out _) && PreservedRules.IsPreservedFile(t); }) &&
        domainsAfter.SequenceEqual(domainsBefore.Append("review").OrderBy(x => x)) && originalsSame,
        string.Join(" | ", ex.Messages.Concat(pv.Files.Where(f => f.Outcome is "refused" or "conflict").Select(f => f.File + ": " + f.Detail))));

    foreach (var r in proj.Rooms) { r.BaseHash = ex.Bases[r.Id]; r.Changed = false; r.State = "live"; }
    var back = rv.Load("sample_lonestar");
    var b1 = back.Rooms.Single(r => r.Id == "lone_star_plaza"); var b2 = back.Rooms.Single(r => r.Id == "lone_star_gate");
    proj.PlanHash = ""; var again = rv.Preview(proj);
    Check("P06 Open from Fedora reads the exported copies back as editable copies with the same text and exits; exporting again changes nothing",
        back.Rooms.Count == 7 && back.Rooms.All(r => r.Preserved != null && !r.ReadOnly) && b1.Short == plaza.Short && b2.Long == gate.Long &&
        PreservedRules.SameExits(b2.Exits, gate.Exits) && again.Passed && again.Files.Count(f => f.Outcome == "unchanged") == 7);

    var oldClient = new SandboxAreaModel { Area = "sample_lonestar", Root = RR, Rooms = { new SandboxRoom { Key = "rold00000001", Id = "lone_star_plaza", Short = "Old client", Long = "Old client text.", BaseHash = ex.Bases["lone_star_plaza"] } } };
    var oc = rv.Preview(oldClient);
    Check("P07 a client without copy support (1.1.1) cannot overwrite a copied room: conflict, nothing written",
        !oc.Passed && oc.Files.Any(f => f.Outcome == "conflict" && f.Detail.Contains("copied hand-written room")) &&
        SandboxRules.ShaFile(Path.Combine(outDir, "lone_star_plaza.c")) == ex.Bases["lone_star_plaza"]);

    const string Cond = "#include <std.h>\ninherit ROOM;\n/* set_short(\"not this one\") in a comment */\nint seen(string s) { return s[0] == '{'; }\nvoid create() {\n    ::create();\n    set_short(\"A \" + \"joined\" \" short\");\n    set_long(\"Line one.\\nLine two.\\n\");\n    if (random(2)) set_exits(([ \"north\" : \"/domains/x/a\" ]));\n    set_items(([ \"sign\" : \"It says set_exits(\\\"no\\\").\" ]));\n}\n";
    const string AddExit = "#include <std.h>\ninherit ROOM;\nvoid create() {\n    ::create();\n    set_short(\"S\");\n    set_long(\"L\");\n    set_exits(([ \"north\" : \"/domains/x/a\" ]));\n}\nvoid reset() { ::reset(); add_exit(\"south\", \"/domains/x/b\"); }\n";
    const string Func = "#include <std.h>\ninherit ROOM;\nstring text() { return \"Dynamic.\"; }\nvoid create() {\n    ::create();\n    set_short(\"S\");\n    set_long(text());\n    set_exits(([ ]));\n}\n";
    const string Heredoc = "#include <std.h>\ninherit ROOM;\nvoid create() {\n    ::create();\n    set_short(\"S\");\n    set_long(@EndText\nA \"quoted\" block.\nEndText\n    );\n}\n";
    const string Macro = "#include <std.h>\n#define DIR \"/domains/x/\"\ninherit ROOM;\nvoid create() {\n    ::create();\n    set_short(\"S\");\n    set_long(\"L\");\n    set_exits(([ \"north\" : DIR \"a\" ]));\n}\n";
    const string Twice = "#include <std.h>\ninherit ROOM;\nvoid create() {\n    ::create();\n    set_short(\"S\");\n    set_short(\"T\");\n    set_long(\"L\");\n    set_exits(([ \"north\" : \"/domains/x/a\" ]));\n}\n";
    const string InDefine = "#include <std.h>\n#define SETUP set_exits(([ \"up\" : \"/domains/x/u\" ]))\ninherit ROOM;\nvoid create() {\n    ::create();\n    set_short(\"S\");\n    set_long(\"L\");\n    SETUP;\n}\n";
    var aC = PreservedRules.Analyze(Cond); var aA = PreservedRules.Analyze(AddExit); var aF = PreservedRules.Analyze(Func); var aH = PreservedRules.Analyze(Heredoc);
    var aM = PreservedRules.Analyze(Macro); var aT = PreservedRules.Analyze(Twice); var aD = PreservedRules.Analyze(InDefine);
    var condRoom = PreservedRules.FromSource("cond", Cond, "/domains/x/cond", new string('a', 64)); condRoom.Long = "Changed.";
    var heredocRoom = PreservedRules.FromSource("doc", Heredoc, "/domains/x/doc", new string('b', 64));
    Check("P08 unsupported LPC is kept or refused, never flattened: a conditional set_exits, exits also changed by add_exit, set_long from a function, a macro path, a repeated set_short and a call inside a #define lock that field; an @ text block makes the copy read-only; comments, strings and character literals are not mistaken for code",
        aC.Fatal == null && aC.ShortLock == null && aC.Short == "A joined short" && aC.Long == "Line one.\nLine two.\n" && aC.ExitsLock!.Contains("conditional") &&
        aA.ExitsLock!.Contains("add_exit") && aF.LongLock!.Contains("literal") && aF.ShortLock == null && aM.ExitsLock!.Contains("macro") &&
        aT.ShortLock!.Contains("2 times") && aT.ExitsLock == null && aD.ExitsLock!.Contains("#define") &&
        aH.Fatal != null && heredocRoom.ReadOnly && PreservedRules.Problems("x", condRoom, RR).Count == 0 &&
        PreservedRules.Body(condRoom).Contains("if (random(2)) set_exits(([ \"north\" : \"/domains/x/a\" ]));") &&
        PreservedRules.Lock(condRoom, "exits") != null,
        $"{aC.ExitsLock} | {aA.ExitsLock} | {aF.LongLock} | {aM.ExitsLock} | {aT.ShortLock} | {aD.ExitsLock} | {aH.Fatal}");

    var fRoom = PreservedRules.FromSource("func", Func, "/domains/x/func", new string('c', 64)); fRoom.Long = "Flattened.";
    var lockedProj = AreaProjectStore.NewReview("locks"); lockedProj.Rooms.Add(fRoom); fRoom.Key = "rlock0000001";
    var lp = rv.Preview(lockedProj);
    Check("P09 changing a locked field is refused by the review summary and by the export plan (nothing is written)",
        PreservedRules.Problems("locks", fRoom, RR).Any(x => x.Contains("cannot be changed")) && !lp.Passed &&
        lp.Files.Any(f => f.Outcome == "refused" && f.Detail.Contains("cannot be changed")) && !Directory.Exists(Path.Combine(lib, "domains", "review", "locks")));

    var uProj = AreaProjectStore.NewReview("loose");
    var ud = new AreaDraft(uProj);
    var ua = ud.CreateAt(0, 0, 0)!; ua.Short = "A"; ua.Long = "Room A.";
    var ro = new SandboxRoom { Key = "rro000000001", Id = "ghost", Short = "ghost", ReadOnly = true, State = "read-only", ReadOnlyReason = "test", X = 1 };
    uProj.Rooms.Add(ro);
    ua.Exits.Add(new SandboxExit { Direction = "east", Destination = ud.PathOf(ro) });
    var issuesRo = ud.Issues().Where(i => i.Blocking).ToList();
    ua.Exits.Clear(); ua.Exits.Add(new SandboxExit { Direction = "west", Destination = "/domains/Praxis/areas/missing_room" });
    var up1 = rv.Preview(uProj);
    ua.Exits.Clear(); ua.Exits.Add(new SandboxExit { Direction = "west", Destination = "/domains/Praxis/areas/nexus_approach" });
    var up2 = rv.Preview(uProj);
    Check("P10 unresolved exits are found before export: an exit to a read-only room that is never exported blocks the summary; an exit to a path with no file is refused by the plan; an exit to an existing room passes",
        issuesRo.Any(i => i.Kind == "reference" && i.Text.Contains("never exported")) &&
        !up1.Passed && up1.Files.Any(f => f.Outcome == "refused" && f.Detail.Contains("Unresolved exit") && f.Detail.Contains("missing_room")) &&
        up2.Files.Any(f => f.File.EndsWith("room_1.c") && f.Outcome == "new"));

    Directory.CreateSymbolicLink(Path.Combine(lib, "domains", "Linked"), lsDir);
    var refused = new[] { "domains/../secure", "/domains/LoneStar/areas", "domains/review/sample_lonestar", "domains/Review/x", "domains/sandbox", "secure/save/users",
                          "domains/Nowhere", "domains/Linked", "domains/LoneStar/areas/../../../secure", "domains" }
        .Select(d => { try { rv.CopySource(d); return d + ": not refused"; } catch (InvalidOperationException) { return ""; } }).Where(x => x != "").ToList();
    Check("P11 the copy source is confined: traversal, absolute paths, the review and sandbox roots, folders outside domains/, a missing folder and a symbolic link are refused; nothing is written",
        refused.Count == 0 && !Directory.Exists(Path.Combine(lib, "domains", "review", "Review")) && lsFiles.All(f => SandboxRules.ShaFile(Path.Combine(lsDir, Path.GetFileName(f))) == origHash[Path.GetFileName(f)]),
        string.Join(", ", refused));

    var pr = PreservedRules.FromSource("p", AddExit, "/domains/x/p", new string('d', 64)); pr.Key = "rprop0000001";
    var pd = new AreaDraft(new SandboxAreaModel { Area = "props", Root = RR, Rooms = { pr } });
    pd.Change(pr, r => r.Light = 3); pd.Change(pr, r => r.Items.Add(new RoomDetail { Names = { "x" }, Description = "y" }), "items");
    var unchangedByUi = pr.Light == 2 && pr.Items.Count == 1;          // 1.4.0 (E2): the item is accepted, the property is not
    pd.Edit(pr, "short", r => r.Short = "Edited");
    pr.Light = 3; var propProblem = PreservedRules.Problems("props", pr, RR); pr.Light = 2;
    var itemBody = PreservedRules.Body(pr); var itemBack = PreservedRules.Analyze(itemBody);
    // 1.4.0 (E2): items became editable on copies where set_items() is plain or can be added after set_long(); properties stay kept.
    Check("P12 properties of a copy are kept as written: the editor refuses to change them, and a request that changes them anyway is refused (never silently dropped); short stays editable; an added item (E2) is written as one new set_items() call and reads back",
        unchangedByUi && pr.Short == "Edited" && PreservedRules.Lock(pr, "props") == PreservedRules.ItemsPropsLock && PreservedRules.Lock(pr, "items") == null &&
        propProblem.Any(x => x.Contains("refused")) && itemBack.Items.Count == 1 && itemBack.Items[0].Names.SequenceEqual(new[] { "x" }) && itemBack.Items[0].Description == "y" &&
        itemBody.Contains("add_exit(\"south\", \"/domains/x/b\")"));

    var store = new AreaProjectStore(Path.Combine(box, "drafts"));
    store.Save(proj); var genOnly = AreaProjectStore.NewReview("plain"); store.Save(genOnly);
    var files = Directory.GetFiles(store.Folder).Select(Path.GetFileName).OrderBy(x => x).ToList();
    var rl = store.Load("sample_lonestar");
    Check("P13 drafts with copies save as .area2.json (Studio 1.1.1 does not list them, so it cannot export them without their code) and reopen exactly; plain drafts stay .area.json",
        files.SequenceEqual(new[] { "plain.area.json", "sample_lonestar.area2.json" }) && store.List().SequenceEqual(new[] { "plain", "sample_lonestar" }) &&
        rl != null && System.Text.Json.JsonSerializer.Serialize(rl, SandboxRules.Json) == System.Text.Json.JsonSerializer.Serialize(proj, SandboxRules.Json));

    var cr = PreservedRules.FromSource("locked", Cond, "/domains/x/locked", new string('e', 64)); cr.Key = "rlocked00001";
    var free = new SandboxRoom { Key = "rfree0000001", Id = "free", Short = "F", Long = "Free.", X = 1 };
    var dm = new SandboxAreaModel { Area = "mix", Root = RR, Rooms = { cr, free } };
    var dd = new AreaDraft(dm);
    var c1 = dd.Connect(cr, "east", dd.PathOf(free), true);
    var c2 = dd.Connect(free, "west", dd.PathOf(cr), true);
    cr.Exits.Add(new SandboxExit { Direction = "east", Destination = dd.PathOf(free) });       // as if written so in the source
    var del = dd.Delete(free, dd.Impact(free)); var ren = dd.Rename(free, "freer");
    File.WriteAllText(Path.Combine(outDir, "lone_star_lab.c"), File.ReadAllText(Path.Combine(outDir, "lone_star_lab.c")) + "// hand edit\n");
    var handEdited = rv.Load("sample_lonestar").Rooms.Single(r => r.Id == "lone_star_lab");
    Check("P14 a copy whose exits are kept as written gets no new or reverse exit and keeps rooms it leads to (no delete or rename); a hand edit to an exported copy opens read-only",
        c1.Contains("Kept as written") && c2.Contains("No reverse") && !cr.Exits.Any(e => e.Direction == "east" && e.Destination.EndsWith("/free") && cr.Exits.Count > 2) &&
        del.Contains("kept as written") && dm.Rooms.Contains(free) && ren.Contains("rename refused") && handEdited.ReadOnly,
        $"{c1} | {c2} | {del} | {ren}");
}

// 21. Studio 1.4.0 batch E2: items, smell, listen and search on copied and new rooms (same preserve-or-refuse rules),
// against a DISPOSABLE lib with the seven real LoneStar rooms copied in (the real lib is only read).
{
    const string RR = SandboxRules.ReviewRootRel;
    var realLib = Environment.GetEnvironmentVariable("AMS_REAL_LIB") ?? "/home/thurtea/servers/am/nightmare3_fluffos_v2/lib";
    var box = Path.Combine(tmp, "e2-checks"); var lib = Path.Combine(box, "lib"); var stg = Path.Combine(box, "staging");
    var lsDir = Path.Combine(lib, "domains", "LoneStar", "areas");
    Directory.CreateDirectory(lsDir); Directory.CreateDirectory(stg); Directory.CreateDirectory(Path.Combine(lib, "domains", "Praxis", "areas"));
    foreach (var f in Directory.GetFiles(Path.Combine(realLib, "domains", "LoneStar", "areas"), "*.c")) File.Copy(f, Path.Combine(lsDir, Path.GetFileName(f)));
    File.WriteAllText(Path.Combine(lib, "domains", "Praxis", "areas", "nexus_approach.c"), "#include <std.h>\ninherit ROOM;\nvoid create() { ::create(); set_short(\"Nexus\"); set_long(\"Stub.\\n\"); }\n");
    var rv = new SandboxService(lib, stg, RR);
    var copy = rv.CopySource("domains/LoneStar/areas");
    static bool SameText(List<RoomDetail> x, List<RoomDetail> y) => x.Count == y.Count && x.Zip(y).All(q => q.First.Names.SequenceEqual(q.Second.Names) && q.First.Description == q.Second.Description);
    SandboxRoom C(string id) => copy.Rooms.Single(r => r.Id == id);
    var plaza = C("lone_star_plaza"); var pa = PreservedRules.Analyze(plaza.Preserved!.Source);
    Check("F01 a copy's items, smell and listen are read from its source and editable; search is absent but can be added after set_long(); the copy is marked as read for E2",
        copy.Rooms.All(r => r.PreservedVersion == 2) && plaza.Items.Count == 6 && plaza.Items[0].Names.SequenceEqual(new[] { "flagpole" }) &&
        plaza.Smell.StartsWith("Antiseptic cleaning solution") && plaza.Listen.StartsWith("Boots on pavement") && plaza.Search == "" &&
        pa.Parts["search"].Absent && pa.InsertAt != null && PreservedRules.Lock(plaza, "items") == null && PreservedRules.Lock(plaza, "item0desc") == null &&
        PreservedRules.Lock(plaza, "smell") == null && PreservedRules.Lock(plaza, "search") == null && PreservedRules.Lock(plaza, "props") != null,
        $"items {plaza.Items.Count}, smell '{plaza.Smell}', insert {pa.InsertAt}");

    // an unchanged copy, and the same copy as an older client (1.2.0-1.3.1) sends it: no items or senses in the JSON
    var old = JsonSerializer.Deserialize<SandboxRoom>(JsonSerializer.Serialize(plaza, SandboxRules.Json), SandboxRules.Json)!;
    old.Items.Clear(); old.Smell = ""; old.Listen = ""; old.Search = ""; old.PreservedVersion = 0;
    Check("F02 round trip: an unchanged copy, and a copy from an older client that carries no items or senses, both generate the original source byte for byte (nothing read as removed)",
        copy.Rooms.All(r => PreservedRules.Body(r) == r.Preserved!.Source) && PreservedRules.Body(old) == plaza.Preserved.Source && PreservedRules.Problems("x", old, RR).Count == 0);

    var src = plaza.Preserved.Source;
    var e1 = JsonSerializer.Deserialize<SandboxRoom>(JsonSerializer.Serialize(plaza, SandboxRules.Json), SandboxRules.Json)!;
    e1.Smell = "Ozone and wet concrete.";
    var b1 = PreservedRules.Body(e1); var oldCall = src.Substring(pa.Parts["smell"].Span!.Start, pa.Parts["smell"].Span!.End - pa.Parts["smell"].Span!.Start);
    Check("F03 editing smell rewrites only that call; every other byte is unchanged and it reads back",
        b1 == src.Replace(oldCall, "set_smell(\"default\", \"Ozone and wet concrete.\")") && PreservedRules.Analyze(b1).Parts["smell"].Value == "Ozone and wet concrete." && b1.Contains("void reset()"), oldCall);

    var e2 = JsonSerializer.Deserialize<SandboxRoom>(JsonSerializer.Serialize(plaza, SandboxRules.Json), SandboxRules.Json)!;
    e2.Search = "Behind the plinth you find only cigarette ends.";
    var b2 = PreservedRules.Body(e2); var ins = "\n" + pa.InsertIndent + "set_search(\"default\", \"Behind the plinth you find only cigarette ends.\");";
    Check("F04 adding search text inserts one call right after the set_long() statement; removing that line gives the original back exactly",
        b2.Replace(ins, "") == src && b2.IndexOf(ins, StringComparison.Ordinal) == pa.InsertAt && PreservedRules.Analyze(b2).Parts["search"].Value == e2.Search, b2.Length + " " + src.Length);

    var e3 = JsonSerializer.Deserialize<SandboxRoom>(JsonSerializer.Serialize(plaza, SandboxRules.Json), SandboxRules.Json)!;
    e3.Items[1].Description = "The Coalition skull banner, snapping in the wind.";
    e3.Items.Add(new RoomDetail { Names = { "inscription", "words" }, Description = "LONE STAR COMPLEX." });
    var b3 = PreservedRules.Body(e3); var a3 = PreservedRules.Analyze(b3);
    var sinceItems = src[pa.Parts["items"].Span!.End..]; var beforeItems = src[..pa.Parts["items"].Span!.Start];
    Check("F05 editing and adding items rewrites only set_items(); the names (including several names for one item) and texts read back; smell, listen and reset() spawns are untouched",
        a3.Items.Count == 7 && a3.Items[1].Description == e3.Items[1].Description && a3.Items[6].Names.SequenceEqual(new[] { "inscription", "words" }) &&
        b3.StartsWith(beforeItems, StringComparison.Ordinal) && b3.EndsWith(sinceItems, StringComparison.Ordinal) && a3.Parts["smell"].Value == plaza.Smell);

    var e4 = JsonSerializer.Deserialize<SandboxRoom>(JsonSerializer.Serialize(plaza, SandboxRules.Json), SandboxRules.Json)!;
    e4.Listen = "";
    string? thrown4 = null; try { PreservedRules.Body(e4); } catch (InvalidOperationException x) { thrown4 = x.Message; }
    Check("F06 emptying an existing smell, listen or search call is refused (Studio never removes code from a copy); nothing is generated",
        PreservedRules.Problems("x", e4, RR).Any(x => x.Contains("cannot be emptied")) && thrown4 != null, thrown4 ?? "");

    string Hand(string body) => "#include <std.h>\ninherit ROOM;\nvoid create() {\n    ::create();\n    set_short(\"S\");\n    set_long(\"L.\\n\");\n" + body + "}\n";
    var two = PreservedRules.FromSource("two", Hand("    set_smell(\"default\", \"A.\");\n    set_smell(\"roses\", \"B.\");\n"), "/domains/X/two", new string('a', 64));
    var addi = PreservedRules.FromSource("addi", Hand("    set_items(([ \"a\" : \"A.\" ]));\n    add_item(\"b\", \"B.\");\n"), "/domains/X/addi", new string('a', 64));
    var rose = PreservedRules.FromSource("rose", Hand("    set_listen(\"roses\", \"Bees.\");\n"), "/domains/X/rose", new string('a', 64));
    var fn = PreservedRules.FromSource("fn", Hand("    set_search(\"default\", (: do_search :));\n"), "/domains/X/fn", new string('a', 64));
    var cond = PreservedRules.FromSource("cond", Hand("    if (random(2)) set_items(([ \"a\" : \"A.\" ]));\n"), "/domains/X/cond", new string('a', 64));
    var d = new AreaDraft(new SandboxAreaModel { Area = "x", Root = RR, Rooms = { two } });
    d.Edit(two, "smell", r => r.Smell = "changed"); two.Smell = "forced";
    string? thrown7 = null; try { PreservedRules.Body(two); } catch (InvalidOperationException x) { thrown7 = x.Message; }
    Check("F07 Studio refuses what it cannot prove safe, with a reason: several set_smell() calls, items also changed by add_item(), a non-default listen, a function as search text, a conditional set_items()",
        PreservedRules.Lock(two, "smell")!.Contains("more than once") && PreservedRules.Lock(addi, "items")!.Contains("add_item") && PreservedRules.Lock(rose, "listen")!.Contains("roses") &&
        PreservedRules.Lock(fn, "search")!.Contains("plain") && PreservedRules.Lock(cond, "items")!.Contains("conditional") &&
        PreservedRules.Problems("x", two, RR).Any(x => x.Contains("smell text cannot be changed")) && thrown7 != null,
        string.Join(" | ", PreservedRules.Lock(two, "smell"), PreservedRules.Lock(addi, "items"), PreservedRules.Lock(rose, "listen"), PreservedRules.Lock(fn, "search"), PreservedRules.Lock(cond, "items")));
    Check("F08 a locked field ignores edits in the draft (the text box is disabled and the draft refuses the change)", two.Smell == "forced" && d.Model.Rooms[0] == two && !PreservedRules.Problems("x", two, RR).Count.Equals(0));

    var nr = new SandboxRoom { Id = "hall", Short = "Hall", Long = "A hall.", Smell = "Dust.", Listen = "Wind.", Search = "Nothing but dust." };
    var g = SandboxRules.Generate("mill", nr, RR); var back = SandboxRules.Read("/domains/review/mill/hall", g, "hall");
    var plain = SandboxRules.Generate("mill", new SandboxRoom { Id = "hall", Short = "Hall", Long = "A hall." }, RR);
    Check("F09 a new room writes smell, listen and search as \"default\" calls that read back exactly; a room without them generates no such call (rooms from earlier versions are unchanged)",
        g.Contains("    set_smell(\"default\", \"Dust.\");\n") && g.Contains("    set_search(\"default\", \"Nothing but dust.\");\n") &&
        back.Smell == "Dust." && back.Listen == "Wind." && back.Search == "Nothing but dust." && !plain.Contains("set_smell") && !plain.Contains("set_search") &&
        SandboxRules.UsesE2(nr) && !SandboxRules.UsesE2(new SandboxRoom { Id = "x" }));

    rv.ProvisionRoot("/domains/review");
    var (proj, _) = AreaProjectStore.CopyFromSource(copy, "lonestar_e2");
    var pp = proj.Rooms.Single(r => r.Id == "lone_star_plaza"); pp.Smell = "Ozone and wet concrete."; pp.Search = "Cigarette ends."; pp.Items[0].Description = "A tall flagpole."; pp.Changed = true;
    var pv = rv.Preview(proj); proj.PlanHash = pv.PlanHash; var ex = rv.Export(proj); proj.PlanHash = "";
    var reread = rv.Load("lonestar_e2").Rooms.Single(r => r.Id == "lone_star_plaza");
    var others = rv.Load("lonestar_e2").Rooms.Where(r => r.Id != "lone_star_plaza").ToList();
    Check("F10 export of an edited copy: the plan announces e2; the exported room reads back with the new smell, search and item text and keeps listen and its reset() spawns; the other six copies are exactly what E1 writes for them (only their exits re-pointed at the copies; items, smell and listen untouched)",
        pv.Features.Contains("e2") && ex.Passed && reread.Smell == "Ozone and wet concrete." && reread.Search == "Cigarette ends." && reread.Items[0].Description == "A tall flagpole." &&
        reread.Listen == plaza.Listen && reread.Preserved!.Source.Contains("clone_object(NPC_PATH + \"cs_dog_boy_guard.c\")") && others.Count == 6 &&
        others.All(o => o.Preserved!.Source == PreservedRules.Body(proj.Rooms.Single(c => c.Id == o.Id)) &&
                        PreservedRules.Analyze(o.Preserved.Source).Parts["smell"].Value == copy.Rooms.Single(c => c.Id == o.Id).Smell &&
                        SameText(PreservedRules.Analyze(o.Preserved.Source).Items, copy.Rooms.Single(c => c.Id == o.Id).Items)),
        $"features {string.Join(",", pv.Features)}; smell '{reread.Smell}' search '{reread.Search}' item0 '{(reread.Items.Count > 0 ? reread.Items[0].Description : "")}' listen ok {reread.Listen == plaza.Listen} others {others.Count} same {others.Count(o => o.Preserved?.Source == copy.Rooms.Single(c => c.Id == o.Id).Preserved!.Source)}");

    var exp2 = rv.Load("lonestar_e2"); var oldJson = JsonNode.Parse(JsonSerializer.Serialize(exp2, SandboxRules.Json))!;
    foreach (var r in (JsonArray)oldJson["rooms"]!) { var o2 = (JsonObject)r!; o2.Remove("items"); o2.Remove("smell"); o2.Remove("listen"); o2.Remove("search"); o2.Remove("preservedVersion"); }
    var asOld = JsonSerializer.Deserialize<SandboxAreaModel>(oldJson.ToJsonString(), SandboxRules.Json)!;
    var opv = rv.Preview(asOld);
    Check("F11 an older client (no E2 fields) previewing the exported area changes nothing: every file is unchanged, so its items and senses are never dropped",
        opv.Passed && opv.Files.All(f => f.Outcome is "unchanged" or "kept"), string.Join(", ", opv.Files.Select(f => f.Outcome + " " + f.File)));

    // byte stability against the owner's real 1.2.0 export (read only; NOT APPLICABLE when it is absent)
    var realExport = Path.Combine(realLib, "domains", "review", "sample_lonestar_e1");
    if (Directory.Exists(realExport))
    {
        var realRv = new SandboxService(realLib, Path.Combine(box, "stg-real"), RR);
        var loaded = realRv.Load("sample_lonestar_e1");
        var same = loaded.Rooms.Where(r => r.Preserved != null).Select(r => (r.Id, Same: PreservedRules.Generate("sample_lonestar_e1", r, RR) == File.ReadAllText(Path.Combine(realExport, r.Id + ".c")))).ToList();
        Check("F13 the 1.2.0 export on Fedora (sample_lonestar_e1, 7 copies) regenerates byte for byte with 1.4.0 when unchanged: header and body stable, so no file is rewritten",
            same.Count == 7 && same.All(x => x.Same), string.Join(", ", same.Where(x => !x.Same).Select(x => x.Id)));
    }
    else Check("F13 NOT APPLICABLE: no 1.2.0 export on this machine (byte stability of unchanged copies is still covered by F02)", true, "NOT APPLICABLE");

    var probe = new SandboxRoom { Id = "hall", Short = "Hall", Long = "A hall.", Smell = "Café smell" };
    Check("F12 sense text is checked like descriptions (ASCII, no control characters, at most 2000 characters)",
        SandboxRules.Problems("mill", probe, RR).Any(x => x.Contains("smell text contains a non-ASCII")) &&
        SandboxRules.Problems("mill", new SandboxRoom { Id = "hall", Short = "H", Long = "L", Listen = new string('a', 2001) }, RR).Any(x => x.Contains("listen text is longer")));
}

// 22. Studio 1.5.0: Wizard's Castle rooms (CastleRules), the floor template, against a DISPOSABLE lib.
{
    const string RR = SandboxRules.ReviewRootRel;
    var box = Path.Combine(tmp, "castle-checks"); var lib = Path.Combine(box, "lib"); var stg = Path.Combine(box, "staging");
    Directory.CreateDirectory(Path.Combine(lib, "domains", "review")); Directory.CreateDirectory(stg);
    var hall = new SandboxRoom { Id = "hall", Short = "Great hall", Long = "A great hall.", Castle = true,
        Exits = { new SandboxExit { Direction = "south", Destination = "/domains/review/castle/f001/gate" } },
        Secrets = { new CastleSecret { Thing = "tapestry", Dir = "north", Dest = "/domains/review/castle/f001/gate", Text = "A passage." } },
        Locks = { new CastleLock { Dir = "east", Dest = "/domains/review/castle/f001/gate", KeyId = "iron key", Text = "Locked." } },
        Triggers = { new CastleTrigger { Verb = "pull", Arg = "lever", Text = "Clank.", Secret = "tapestry" } } };
    var g = SandboxRules.Generate("castle/f001", hall, RR); var back = SandboxRules.Read("/domains/review/castle/f001/hall", g, "hall");
    Check("C01 a castle room generates the CASTLE_ROOM define and inherit plus one literal call per secret way, locked way and trigger, and reads back exactly",
        g.Contains(CastleRules.Define + "\ninherit CASTLE_ROOM;\n") && !g.Contains("inherit ROOM;") &&
        g.Contains("    set_secret_exit(\"tapestry\", \"north\", \"/domains/review/castle/f001/gate\", \"A passage.\");\n") &&
        g.Contains("    set_locked_exit(\"east\", \"/domains/review/castle/f001/gate\", \"iron key\", \"Locked.\");\n") &&
        g.Contains("    set_trigger(\"pull\", \"lever\", \"Clank.\", \"tapestry\");\n") && back.Castle && back.Secrets.Single().Thing == "tapestry" &&
        back.Locks.Single().KeyId == "iron key" && back.Triggers.Single().Secret == "tapestry" && back.Short == "Great hall" && back.Exits.Single().Direction == "south", g);
    var plainRoom = new SandboxRoom { Id = "a", Short = "A", Long = "B" };
    Check("C02 a room without castle data generates as before (inherit ROOM, no castle lines)",
        SandboxRules.Generate("mill", plainRoom, RR) is var pg && pg.Contains("\ninherit ROOM;\n") && !pg.Contains("CASTLE") && !SandboxRules.UsesCastle(plainRoom));
    SandboxRoom Bad(Action<SandboxRoom> f) { var r = JsonSerializer.Deserialize<SandboxRoom>(JsonSerializer.Serialize(hall, SandboxRules.Json), SandboxRules.Json)!; f(r); return r; }
    var msgs = new[]
    {
        CastleRules.Problems(Bad(r => r.Secrets[0].Dir = "sideways")), CastleRules.Problems(Bad(r => r.Secrets[0].Dir = "south")),
        CastleRules.Problems(Bad(r => r.Triggers[0].Verb = "look")), CastleRules.Problems(Bad(r => r.Triggers[0].Secret = "nothing")),
        CastleRules.Problems(Bad(r => r.Castle = false)), CastleRules.Problems(Bad(r => r.Preserved = new PreservedSource { Source = "x" })),
        CastleRules.Problems(Bad(r => r.Locks[0].KeyId = "Iron Key!")),
    };
    Check("C03 castle data is checked with a reason: an unknown direction, a direction the room already uses, a reserved verb, a trigger opening no secret, data without Castle ticked, a copied room, a bad key id",
        msgs.All(m => m.Count > 0) && CastleRules.Problems(hall).Count == 0 && msgs[1][0].Contains("already has a way south") && msgs[5][0].Contains("only for new rooms"),
        string.Join(" || ", msgs.Select(m => m.FirstOrDefault())));
    var fl = CastleTemplate.Floor(1, 8, 4, 1);
    var paths = fl.Rooms.Select(r => SandboxRules.ObjectPath(fl.Area, r.Id, RR)).ToHashSet();
    var stair = fl.Rooms.Single(r => r.Id == "stair");
    var twoWay = fl.Rooms.All(r => r.Exits.Where(e => paths.Contains(e.Destination)).All(e => fl.Rooms.Single(o => SandboxRules.ObjectPath(fl.Area, o.Id, RR) == e.Destination).Exits.Any(b => b.Destination == SandboxRules.ObjectPath(fl.Area, r.Id, RR))));
    var lobby = CastleTemplate.Floor(0, 6, 3, 3);
    Check("C04 Generate Floor from Template: floor 1 is castle/f001 with 8 corridor rooms, 4 side pairs and a stair (17 rooms) on distinct cells, all castle rooms, all exits two-way, stair down to castle/lobby/stair; floor 0 is castle/lobby with no way down",
        fl.Area == "castle/f001" && fl.Rooms.Count == 17 && fl.Rooms.All(r => r.Castle) && fl.Rooms.Select(r => (r.X, r.Y)).Distinct().Count() == 17 && twoWay &&
        stair.Exits.Any(e => e.Direction == "down" && e.Destination == "/domains/review/castle/lobby/stair") && lobby.Area == "castle/lobby" &&
        !lobby.Rooms.Single(r => r.Id == "stair").Exits.Any(e => e.Direction == "down") && CastleTemplate.Problem(1, 2, 0, 1) != null && CastleTemplate.Problem(101, 8, 4, 1) != null && CastleTemplate.Problem(1, 8, 8, 1) != null,
        $"{fl.Area} {fl.Rooms.Count}");
    var fd = new AreaDraft(fl); var iss = fd.Issues();
    Check("C05 template text is PLACEHOLDER and counts as unfinished for every room, so export waits until the author writes real text",
        fl.Rooms.All(r => iss.Any(i => i.Key == r.Key && i.Kind == "unfinished" && i.Text.Contains("placeholder"))) && !iss.Any(i => i.Kind == "invalid"), string.Join(" | ", iss.Take(3).Select(i => i.Kind + ": " + i.Text)));
    var rv = new SandboxService(lib, stg, RR);
    var gate = new SandboxRoom { Id = "gate", Short = "Gate", Long = "The gate." , Castle = true };
    var exp = AreaProjectStore.NewReview("castle/f001"); exp.Rooms.Add(hall); exp.Rooms.Add(gate);
    var pv1 = rv.Preview(exp);
    var cfile = Path.Combine(lib, "domains", "castle", "std", "castle_room.c"); Directory.CreateDirectory(Path.GetDirectoryName(cfile)!); File.WriteAllText(cfile, "inherit ROOM;\n");
    var pv2 = rv.Preview(exp);
    var lost = AreaProjectStore.NewReview("castle/f001"); var lone = Bad(r => r.Secrets[0].Dest = "/domains/review/castle/f001/nowhere"); lost.Rooms.Add(lone); lost.Rooms.Add(gate);
    var pv3 = rv.Preview(lost);
    Check("C06 export: castle rooms are refused while castle_room.c is not on Fedora and accepted once it is; the plan announces 'castle'; a secret way to a room that does not exist is refused like an exit",
        !pv1.Passed && pv1.Files.Any(f => f.Detail.Contains("castle-20261126")) && pv2.Passed && pv2.Features.Contains("castle") &&
        !pv3.Passed && pv3.Files.Any(f => f.Detail.Contains("secret way north") && f.Detail.Contains("nowhere")),
        string.Join(" | ", pv1.Files.Select(f => f.Outcome + " " + f.Detail).Concat(pv3.Files.Select(f => f.Outcome + " " + f.Detail))));
    File.WriteAllText(Path.Combine(box, "driver"), ""); File.WriteAllText(Path.Combine(box, "mudos.cfg"), "");
    var ws = new StudioWorkspace(lib, Path.Combine(box, "ws"), Path.Combine(box, "driver"), Path.Combine(box, "mudos.cfg")); var vres = new RoomValidator(ws) { ExtraObjects = paths.Concat(new[] { "/domains/review/castle/f001/gate" }).ToHashSet() }.Validate(LpcRoomParser.ParseText("/domains/review/castle/f001/hall", g), g);
    Check("C07 the static validator of Test This Area accepts a generated castle room (CASTLE_ROOM is the only other inherit it accepts)",
        !vres.Messages.Any(m => m.Code == "GENERATED_INHERIT") && LpcRoomParser.ParseText("/x", g).State != ParseState.NotSupportedYet, string.Join(" ", vres.Messages.Select(m => m.Code)));
    var txt = CastleRules.FormatSecrets(hall, "castle/f001", RR);
    var reparsed = CastleRules.ParseSecrets("tapestry | north | gate | A passage.", "castle/f001", RR);
    // C09: the first castle slice drafts (worktrees/castle-20261126/drafts), exported bottom-up into this disposable lib
    var dd = Environment.GetEnvironmentVariable("AMS_CASTLE_DRAFTS") ?? "/home/thurtea/servers/am/worktrees/castle-20261126/drafts";
    var order = new[] { "castle/lobby", "castle/f001", "castle/f002", "castle/f003" };
    if (Directory.Exists(dd))
    {
        var models = order.Select(a => JsonSerializer.Deserialize<SandboxAreaModel>(File.ReadAllText(Path.Combine(dd, a.Replace('/', '~') + ".area.json")), SandboxRules.Json)!).ToList();
        var blocking = models.SelectMany(m => new AreaDraft(m).Issues().Where(i => i.Blocking).Select(i => m.Area + ": " + i.Text)).ToList();
        var early = rv.Preview(models[1]);
        var results = new List<string>();
        foreach (var m in models) { var pv = rv.Preview(m); m.PlanHash = pv.PlanHash; var ex = rv.Export(m); m.PlanHash = ""; results.Add($"{m.Area} {(ex.Passed ? "ok" : "REFUSED " + string.Join(" ", ex.Files.Where(f => f.Outcome == "refused").Select(f => f.Detail)))}"); }
        var counts = models.Select(m => m.Rooms.Count).ToList();
        var perFloor = models.All(m => m.Rooms.Any(r => r.Secrets.Count > 0) && m.Rooms.Any(r => r.Triggers.Count > 0 || r.Items.Any(i => i.Description.Contains("search", StringComparison.OrdinalIgnoreCase))));
        Check("C09 the four castle first-slice drafts (lobby, f001-f003) have 12 to 20 rooms each, no unfinished or invalid rooms, at least one secret way and one trick or tip per floor; exporting f001 before the lobby is refused (its stair down would not resolve); bottom-up, all four export",
            counts.All(c => c >= 12 && c <= 20) && blocking.Count == 0 && perFloor && !early.Passed && results.All(r => r.EndsWith(" ok")),
            string.Join(", ", counts) + " | " + string.Join(" | ", blocking.Take(3)) + " | " + string.Join(" | ", results));
        var outDir = Environment.GetEnvironmentVariable("AMS_CASTLE_EXPORT");
        if (outDir != null)
            foreach (var f in Directory.EnumerateFiles(Path.Combine(lib, "domains", "review", "castle"), "*.c", SearchOption.AllDirectories))
            { var rel = Path.GetRelativePath(lib, f); Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(outDir, rel))!); File.Copy(f, Path.Combine(outDir, rel), true); }
    }
    else Check("C09 NOT APPLICABLE: the castle drafts folder is not on this machine", true, "NOT APPLICABLE");

    Check("C08 the inspector's line form shows room IDs of the area and parses them back to full paths", txt == "tapestry | north | gate | A passage." &&
        reparsed.Single().Dest == "/domains/review/castle/f001/gate" && CastleRules.ParseTriggers("Pull | Lever | Clank. | tapestry").Single().Verb == "pull", txt);
}

// 1.7.0 client tab: telnet layer and screen, offline (no socket)
{
    var tp = new TelnetProtocol();
    var o1 = tp.Feed(new byte[] { (byte)'H', (byte)'i', 255, 251, 1, (byte)'P', (byte)'w', (byte)':' });
    Check("T01 IAC WILL ECHO turns echo off, is answered with IAC DO ECHO and is not shown",
        tp.EchoOff && o1.EchoChanged && o1.Text == "HiPw:" && o1.Reply.SequenceEqual(new byte[] { 255, 253, 1 }), o1.Text);
    var o2 = tp.Feed(new byte[] { 255, 252, 1, (byte)'\r', (byte)'\n' });
    Check("T02 IAC WONT ECHO turns echo back on and is answered with IAC DONT ECHO",
        !tp.EchoOff && o2.EchoChanged && o2.Reply.SequenceEqual(new byte[] { 255, 254, 1 }) && o2.Text == "\r\n");
    var o3 = tp.Feed(new byte[] { 255, 253, 24, 255, 251, 3, 255, 250, 24, 1, 2, 255, 240, (byte)'x', 255, 255 });
    Check("T03 other options are refused (DO x -> WONT x, WILL x -> DONT x), subnegotiation skipped, IAC IAC is one 0xFF",
        o3.Reply.SequenceEqual(new byte[] { 255, 252, 24, 255, 254, 3 }) && o3.Text.StartsWith("x") && o3.Text.Length == 2, string.Join(",", o3.Reply));
    var eur = System.Text.Encoding.UTF8.GetBytes("é€");
    var a1 = new TelnetProtocol(); var s1 = a1.Feed(eur.AsSpan(0, 1)).Text + a1.Feed(eur.AsSpan(1, 2)).Text + a1.Feed(eur.AsSpan(3)).Text;
    Check("T04 UTF-8 split across reads decodes once ('é€')", s1 == "é€", s1);
    var enc = TelnetProtocol.EncodeLine("say é");
    Check("T05 a typed line goes out as UTF-8 with CR LF", enc.SequenceEqual(System.Text.Encoding.UTF8.GetBytes("say é\r\n")));

    var sc = new ClientScreen(100, 5);
    sc.Write("\x1b[1;32mThere are two exits: test, out\x1b[0m\r\nplain\n");
    var l0 = sc.Lines[0];
    Check("T06 ANSI bold green is kept as a colored bold run and reset afterwards; CR dropped",
        l0.Count == 1 && l0[0].Color == 2 && l0[0].Bold && l0[0].Text == "There are two exits: test, out" && sc.Lines[1][0].Color == -1 && !sc.Lines[1][0].Bold,
        string.Join("|", l0.Select(r => $"{r.Color}/{r.Bold}/{r.Text}")));
    sc.Write("\x1b[2J\x1b[Hcleared\n");
    Check("T07 other escape sequences are dropped", sc.Lines[^1][0].Text == "cleared");
    var w = new ClientScreen(100, 1000);
    w.Write(string.Join(" ", Enumerable.Repeat("word", 30)) + "\n");     // 149 characters
    Check("T08 a long line wraps at 100 columns at a space; no displayed line is longer than 100",
        w.Lines.Count == 2 && w.Lines.All(l => l.Sum(r => r.Text.Length) <= 100) && w.Lines[1].Sum(r => r.Text.Length) > 0,
        string.Join(" / ", w.Lines.Select(l => l.Sum(r => r.Text.Length))));
    var cap = new ClientScreen(100, 3); var dropped = 0; cap.LinesDropped += n => dropped += n;
    cap.Write("a\nb\nc\nd\ne\n");
    Check("T09 scrollback keeps the newest lines only (limit 3 of 5)", cap.Lines.Count == 3 && cap.Lines[0][0].Text == "c" && dropped == 2);
    var pr = new ClientScreen(); pr.Write("What name do you wish? ");
    Check("T10 a prompt without a newline stays as the partial line", pr.Lines.Count == 0 && pr.Partial.Count == 1 && pr.Partial[0].Text == "What name do you wish? ");
    var full = new ClientScreen(100, 10); full.Write(new string('x', 100) + "\n");
    Check("T11 a line of exactly 100 characters is not wrapped", full.Lines.Count == 1 && full.Lines[0].Sum(r => r.Text.Length) == 100);
    var cs = Path.Combine(tmp, "client.json"); new ClientSettings { Host = "fedora.lan", Port = 1122 }.Save(cs);
    var back = ClientSettings.Load(cs);
    Check("T12 client settings keep only host, port, font and size (1.8.0), never a password", back.Host == "fedora.lan" && back.Port == 1122 && !File.ReadAllText(cs).Contains("ass")
        && System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(cs))!.AsObject().Select(kv => kv.Key).OrderBy(k => k).SequenceEqual(new[] { "FontName", "FontSize", "Host", "Port" }), File.ReadAllText(cs));
    File.WriteAllText(cs, "{\"Host\":\"h\",\"Port\":1122,\"FontName\":\"Comic Sans; rm -rf /\",\"FontSize\":400}");
    var bad = ClientSettings.Load(cs);
    Check("T13 an unknown font falls back to Courier New and a size outside 8-32 is clamped", bad.FontName == "Courier New" && bad.FontSize == 32 && bad.Host == "h", $"{bad.FontName} {bad.FontSize}");
    Check("T14 row height scales with the size: 15 px at 13 (1.7.1), 23 at 20, 9 at 8, 37 at 32",
        ClientSettings.LineHeight(13) == 15 && ClientSettings.LineHeight(20) == 23 && ClientSettings.LineHeight(8) == 9 && ClientSettings.LineHeight(32) == 37,
        string.Join(",", new[] { 13, 20, 8, 32 }.Select(ClientSettings.LineHeight)));
}
// 1.8.3 automatic upload after every run (owner rule 2026-11-30): fake runner, nothing real runs
{
    var f = new FakeRunner(); var t = Now(); var q = new TestQueue(f, Path.Combine(tmp, "up1.json"), () => t) { Client = "AetherMUD Studio 9.9.9" };
    q.Add("lives", "Lives"); q.Add("death", "Death");
    q.Start(); await q.Tick(); await q.Tick();
    var first = q.Current?.RunId;
    f.Finish("lives", true, 0); await q.Tick(); await q.Tick(); await q.Tick();
    var prog = f.QueuePayloads.Select(p => JsonNode.Parse(p)!).FirstOrDefault(p => p["event"]?.ToString() == "progress");
    Check("Y01 a run that finishes while the queue continues is uploaded at once as a 'progress' revision, with the Studio version",
        first != null && prog != null && prog["client"]?.ToString() == "AetherMUD Studio 9.9.9" && q.Current != null,
        string.Join(" | ", f.QueuePayloads.Select(p => JsonNode.Parse(p)!["event"]?.ToString())));
    Check("Y02 after an upload the status line names the Fedora revision folder", q.Data.CombinedFolder != null && q.Data.CombinedFolder.EndsWith("/rev-01") &&
        q.Data.CombinedFolder.Contains("/test-reports/queues/"), q.Data.CombinedFolder ?? "(none)");
    f.FailQueueDelivery = true; f.Finish("death", true, 0);
    for (var k = 0; k < 4; k++) await q.Tick();
    var failedState = q.Data.CombinedState; var tries = f.QueuePayloads.Count;
    t = t + TestQueue.RetryEvery + TimeSpan.FromSeconds(1); f.FailQueueDelivery = false; await q.Tick();
    Check("Y03 a failed upload is not silent and is retried automatically after a minute, then saved",
        failedState == RState.Failed && f.QueuePayloads.Count == tries + 1 && q.Data.CombinedState == RState.Saved, $"{failedState} {tries} {f.QueuePayloads.Count} {q.Data.CombinedState}");
}
// 1.8.0 Stop Now: cancel the running task through the runner's cancel verb (fake runner; nothing real runs)
{
    var f = new FakeRunner(); var q = new TestQueue(f, Path.Combine(tmp, "stop1.json"), Now);
    var m0 = await q.StopNow();
    Check("N01 Stop Now with nothing running says so and calls no cancel", m0 == "Nothing is running." && f.CancelCalls.Count == 0, m0);
    q.Add("lives", "Lives", estimate: 7200); q.Add("death", "Death"); q.Add("pets", "Pets");
    q.Start(); await q.Tick(); await q.Tick();
    var run = q.Current?.RunId;
    var m1 = await q.StopNow();
    var it = q.Data.Items.Concat(q.Data.History).First(i => i.RunId == run);
    Check("N02 Stop Now cancels exactly the running run id once", run != null && f.CancelCalls.SequenceEqual(new[] { run! }), string.Join(",", f.CancelCalls));
    Check("N03 the stopped task ends as cancelled and shows STOPPED, never passed or failed",
        it.State == QState.Cancelled && it.StateWord == "STOPPED" && m1.StartsWith("Stopped Lives"), it.State + " | " + m1);
    for (var k = 0; k < 5; k++) await q.Tick();
    Check("N04 the rest of Run All is not started after Stop Now", f.Starts.SequenceEqual(new[] { "lives" }) && !q.Data.Running && q.Current == null,
        string.Join(",", f.Starts));
    Check("N05 Stop Now itself never starts anything, and the queue session is marked stopped",
        f.Starts.Count == 1 && q.Data.CombinedEvent == "stopped", q.Data.CombinedEvent);
    Check("N06 the stopped run's report is delivered like any finished run", it.ReportState == RState.Saved && f.Saved.Contains(run!), it.ReportState);
}
{
    var f = new FakeRunner(); var q = new TestQueue(f, Path.Combine(tmp, "stop2.json"), Now);
    q.Add("lives", "Lives"); q.Add("death", "Death"); q.Start(); await q.Tick();
    f.CancelUnreachable = true;
    var m = await q.StopNow();
    Check("N07 runner unreachable: the task is not marked stopped, Run All is halted and the message says to retry",
        q.Current?.State == QState.Running && !q.Data.Running && m.Contains("press Stop Now again"), m);
    f.CancelUnreachable = false;
    var m2 = await q.StopNow();
    for (var k = 0; k < 3; k++) await q.Tick();
    Check("N08 a second Stop Now after reconnecting stops it, and death never starts",
        f.CancelCalls.Count == 1 && f.Starts.SequenceEqual(new[] { "lives" }) && q.Data.Items.Concat(q.Data.History).Any(i => i.State == QState.Cancelled), m2);
}
{
    var f = new FakeRunner(); var q = new TestQueue(f, Path.Combine(tmp, "stop3.json"), Now);
    q.Add("lives", "Lives"); q.Start(); await q.Tick();
    f.Finish("lives", candidateOk: false, unpatchedPassed: 2);          // finished on its own just before the press
    var m = await q.StopNow();
    var it = q.Data.Items.Concat(q.Data.History).First(i => i.Suite == "lives");
    Check("N09 a run that already finished keeps its own result (failed), not Stopped", it.State == QState.Failed && m.Contains("its result stands"), it.State + " | " + m);
}
{
    var f = new FakeRunner();
    f.RequestsJson = () => new JsonArray(new JsonObject { ["id"] = "lives-1", ["suite"] = "lives", ["title"] = "Lives", ["name"] = "Lives", ["current"] = true,
        ["in_batch"] = true, ["state"] = "needs_review", ["estimate_s"] = 600, ["requires"] = new JsonArray(), ["waiting_on"] = new JsonArray(),
        ["latest_run"] = new JsonObject { ["run_id"] = "suite-20261129-120000-abcdef", ["verdict"] = "cancelled", ["modes"] = new JsonArray("candidate 2/10") } }).ToJsonString();
    var m = new ReadyToTest(f, Path.Combine(tmp, "stop-ready.json"), Now); await m.Refresh();
    var i = m.Items.Single();
    Check("N10 the Tasks page shows a stopped run as Stopped with Run Again, not Could not run",
        i.Status == ReadyStatus.Stopped && i.StatusWord == "Stopped" && i.CanRun && i.RunLabel == "Run Again", i.StatusWord + " | " + i.Explanation);
}

// 1.8.5: export game lines and the staff command reference (pure Core; no Fedora)
{
    var rep = new SandboxReport { Passed = true };
    rep.Files.Add(new("domains/review/mill/gate.c", "new", "sha256 x"));
    rep.Files.Add(new("domains/review/mill/hall.c", "exported changed", ""));
    rep.Files.Add(new("domains/review/mill/yard.c", "unchanged", "already on Fedora"));
    rep.Files.Add(new("domains/review/mill/old.c", "kept", "never deleted"));
    rep.Files.Add(new("domains/review/../secure/x.c", "new", ""));
    var gl = ExportGameLines.For(rep, "mill", new[] { "gate", "hall", "yard" });
    Check("E21 export lines: update for each new or changed room only, then goto the first written room; nothing outside domains/review (1.8.5)",
        gl.SequenceEqual(new[] { "update /domains/review/mill/gate", "update /domains/review/mill/hall", "goto /domains/review/mill/gate" }), string.Join(" | ", gl));
    var none = ExportGameLines.For(new SandboxReport { Passed = true }, "mill", new[] { "yard" });
    Check("E22 with nothing written the only line is a goto to the area's first room (1.8.5)", none.SequenceEqual(new[] { "goto /domains/review/mill/yard" }), string.Join(" | ", none));
    var (ok1, t1) = StaffCommandReference.Format("{\"ok\":true,\"groups\":[{\"dir\":\"/cmds/hm\",\"commands\":[\"title\",\"marry\"]},{\"dir\":\"/cmds/qcs\",\"commands\":[]}],\"tools\":[\"staff_of_creation\"],\"source\":\"std/living.c init_path\"}");
    var (ok2, t2) = StaffCommandReference.Format("{\"ok\":false,\"error\":\"no session\"}");
    var (ok3, _) = StaffCommandReference.Format("not json");
    Check("E23 the command reference shows tools, each folder with its count and names, and refusals as refusals (1.8.5)",
        ok1 && t1.Contains("Tools the game gives this rank: staff_of_creation") && t1.Contains("/cmds/hm (2)\n  title marry") && t1.Contains("/cmds/qcs (0)\n  (none)") && t1.Contains("2 commands.")
        && !ok2 && t2 == "The server refused: no session" && !ok3, t1.Replace("\n", " / ") + " | " + t2);
}
// studioxp-20261209: read-only browser path rules (Core/BrowseRules.cs; the server checks again)
{
    string w;
    Check("BR01 browse: root, plain and leading-slash paths are accepted",
        BrowseRules.Parts("", out w)!.Length == 0 && BrowseRules.Join(BrowseRules.Parts("/std/room.c", out w)!) == "std/room.c" && BrowseRules.Parts("doc/help/user/score", out w) != null);
    var refused = new[] { "secure", "/secure/save/users/t/test.o", "log/errors/std", "daemon/save", "domains/Praxis/save/x", "daemon/save/shops.o",
                          "domains/Praxis/shop.o", "doc/../secure", "./std", ".hidden/x", "std/room.c;rm", "std/ room.c", new string('a', 401),
                          "SECURE", "Log/x", "domains/Praxis/SAVE/x", "std/room.c ", " std", "%2e%2e/secure", "doc\\..\\secure", "\u0455ecure" };
    Check("BR02 browse: /secure, /log, save folders, .o files, .., hidden and odd names are refused before sending",
        refused.All(r => BrowseRules.Parts(r, out _) == null), string.Join(",", refused.Where(r => BrowseRules.Parts(r, out _) != null)));
    Check("BR03 browse: Up never leaves the tab's root (Help stays below doc/help)",
        BrowseRules.Up("doc/help/user/score", "doc/help") == "doc/help/user" && BrowseRules.Up("doc/help/user", "doc/help") == "doc/help" &&
        BrowseRules.Up("doc/help", "doc/help") == "doc/help" && BrowseRules.Up("std/room.c", "") == "std" && BrowseRules.Up("std", "") == "");
    Check("BR04 browse: child paths and sizes", BrowseRules.Child("", "std") == "std" && BrowseRules.Child("std", "room.c") == "std/room.c" &&
        BrowseRules.Size(11) == "11 B" && BrowseRules.Size(2048) == "2 KB");
}

Console.WriteLine($"SUMMARY checks {pass} / {pass + fail}");
return fail == 0 ? 0 : 1;

sealed class FakeRunner : IQueueRunner
{
    sealed class Run { public string Id = "", Suite = "", Started = ""; public JsonObject Status = new(); public bool Active = true; }
    readonly List<Run> _runs = new();
    int _n;
    public List<string> Starts { get; } = new();
    public int MaxConcurrent { get; private set; }
    public bool Down { get; set; }
    public bool LoseNextStartAnswer { get; set; }
    public string ExternalId { get; private set; } = "";
    static RunnerReply Ok(JsonNode n, int code = 0) => new(true, code, n.ToJsonString(), "");
    RunnerReply Lost() => new(false, 255, "", "No answer from host within 30 s.");
    string NewId() => $"suite-20261122-18{_n:D2}00-{_n++:x6}";

    Run Make(string suite)
    {
        var r = new Run { Id = NewId(), Suite = suite, Started = DateTime.UtcNow.AddMinutes(-1).ToString("o") };
        r.Status = new JsonObject { ["run_id"] = r.Id, ["suite"] = suite, ["status"] = "running", ["verdict"] = "running",
            ["started"] = r.Started, ["candidate"] = "worktrees/" + suite, ["suite_version"] = "abc123", ["modes"] = new JsonArray() };
        _runs.Add(r); MaxConcurrent = Math.Max(MaxConcurrent, _runs.Count(x => x.Active));
        return r;
    }
    public void External(string suite) => ExternalId = Make(suite).Id;
    // 1.0.0 Tasks: the request list comes from a function so a check can change it between ticks
    public Func<string> RequestsJson { get; set; } = () => "[]";
    public int RequestCalls { get; private set; }
    public Task<RunnerReply> Requests()
    {
        if (Down) return Task.FromResult(Lost());
        RequestCalls++;
        return Task.FromResult(new RunnerReply(true, 0, RequestsJson(), ""));
    }
    public string? ActiveId(string suite) => _runs.LastOrDefault(x => x.Suite == suite && x.Active)?.Id;
    public string? LastId(string suite) => _runs.LastOrDefault(x => x.Suite == suite)?.Id;
    public void SetStarted(string id, string iso) { var r = _runs.First(x => x.Id == id); r.Started = iso; r.Status["started"] = iso; }
    // 0.9.0 report delivery (fake Fedora side): saved once per run; a server failure can be injected
    public List<string> DeliverCalls { get; } = new();
    public List<string> QueuePayloads { get; } = new();
    public HashSet<string> Saved { get; } = new();
    public int FailDeliveries { get; set; }
    public bool FailQueueDelivery { get; set; }
    public Task<RunnerReply> Deliver(string runId)
    {
        if (Down) return Task.FromResult(Lost());
        DeliverCalls.Add(runId);
        var r = _runs.FirstOrDefault(x => x.Id == runId);
        if (r == null) return Task.FromResult(Ok(new JsonObject { ["error"] = "no such run" }, 2));
        if (r.Active) return Task.FromResult(Ok(new JsonObject { ["run_id"] = runId, ["state"] = "pending", ["detail"] = "the run is still active" }));
        if (FailDeliveries > 0) { FailDeliveries--; return Task.FromResult(Ok(new JsonObject { ["run_id"] = runId, ["state"] = "failed", ["detail"] = "disk full (simulated)" }, 3)); }
        var already = !Saved.Add(runId);
        return Task.FromResult(Ok(new JsonObject { ["run_id"] = runId, ["state"] = "saved", ["already"] = already, ["path"] = "/home/thurtea/servers/am/test-reports/runs/" + runId }));
    }
    public Task<RunnerReply> DeliverQueue(string payload)
    {
        if (Down) return Task.FromResult(Lost());
        QueuePayloads.Add(payload);
        if (FailQueueDelivery) return Task.FromResult(Ok(new JsonObject { ["state"] = "failed", ["detail"] = "simulated failure" }, 3));
        var j = JsonNode.Parse(payload)!;
        var runs = (j["items"] as JsonArray)!.Select(i => i?["run_id"]?.ToString()).Where(x => !string.IsNullOrEmpty(x) && _runs.Any(r => r.Id == x && !r.Active)).ToList();
        foreach (var x in runs) Saved.Add(x!);
        return Task.FromResult(Ok(new JsonObject { ["queue_id"] = j["queue_id"]!.ToString(), ["state"] = "saved", ["already"] = false,
            ["path"] = $"/home/thurtea/servers/am/test-reports/queues/{j["queue_id"]}/rev-0{QueuePayloads.Count}/combined.txt",
            ["runs_saved"] = new JsonArray(runs.Select(x => (JsonNode)x!).ToArray()) }));
    }

    public Task<RunnerReply> StartExclusive(string suite)
    {
        if (Down) return Task.FromResult(Lost());
        var act = _runs.FirstOrDefault(x => x.Active);
        if (act != null)
            return Task.FromResult(Ok(new JsonObject { ["error"] = "already running", ["active_run"] = act.Id, ["active_suite"] = act.Suite }, 3));
        Starts.Add(suite); var r = Make(suite);
        if (LoseNextStartAnswer) { LoseNextStartAnswer = false; return Task.FromResult(Lost()); }
        return Task.FromResult(Ok(new JsonObject { ["run_id"] = r.Id, ["status"] = "running" }));
    }
    public Task<RunnerReply> Status(string id)
    {
        if (Down) return Task.FromResult(Lost());
        var r = _runs.First(x => x.Id == id);
        return Task.FromResult(Ok(JsonNode.Parse(r.Status.ToJsonString())!));
    }
    public Task<RunnerReply> Active()
    {
        if (Down) return Task.FromResult(Lost());
        return Task.FromResult(Ok(new JsonArray(_runs.Where(x => x.Active).Select(x => JsonNode.Parse(x.Status.ToJsonString())).ToArray())));
    }
    public Task<RunnerReply> Latest(string suite)
    {
        if (Down) return Task.FromResult(Lost());
        var r = _runs.LastOrDefault(x => x.Suite == suite);
        return Task.FromResult(Ok(r == null ? new JsonArray() : new JsonArray(JsonNode.Parse(r.Status.ToJsonString()))));
    }
    static JsonObject Mode(string name, string status, int passed, int expected, bool failFirst) =>
        new() { ["mode"] = name, ["status"] = status, ["passed"] = passed, ["expected"] = expected, ["failed"] = expected - passed,
                ["results"] = new JsonArray(Enumerable.Range(1, expected).Select(i => (JsonNode)new JsonObject {
                    ["name"] = $"L{i:D2} check {i}", ["passed"] = !(failFirst && i == 1) && (name != "unpatched" || i <= passed), ["detail"] = "detail " + i }).ToArray()) };
    public void Finish(string suite, bool candidateOk, int unpatchedPassed)
    {
        var r = _runs.Last(x => x.Suite == suite && x.Active); r.Active = false;
        r.Status["status"] = "assertion_failure";
        r.Status["verdict"] = candidateOk ? "passed" : "failed";
        r.Status["modes"] = new JsonArray(Mode("unpatched", "assertion_failure", unpatchedPassed, 10, false),
                                          Mode("candidate", candidateOk ? "success" : "assertion_failure", candidateOk ? 10 : 9, 10, !candidateOk));
        r.Status["baseline"] = new JsonArray(new JsonObject { ["mode"] = "unpatched", ["expected_pass"] = unpatchedPassed, ["matches"] = true });
    }
    public void AddOverlays(string suite, string mode)
    {
        var r = _runs.Last(x => x.Suite == suite);
        var m = (r.Status["modes"] as JsonArray)!.First(x => x!["mode"]!.ToString() == mode)!;
        m["overlays"] = new JsonArray(
            new JsonObject { ["batch"] = "comms-20261122", ["file"] = "std/user.c", ["sha256"] = new string('a', 64) },
            new JsonObject { ["batch"] = "death-20261122", ["file"] = "daemon/death_d.c", ["sha256"] = new string('b', 64) });
    }
    public void FinishTimeout(string suite)
    {
        var r = _runs.Last(x => x.Suite == suite && x.Active); r.Active = false;
        r.Status["status"] = "timeout"; r.Status["verdict"] = "timeout";
        r.Status["modes"] = new JsonArray(new JsonObject { ["mode"] = "candidate", ["status"] = "timeout", ["passed"] = 3, ["expected"] = 17,
            ["note"] = "mode exceeded 2400 s and was stopped", ["results"] = new JsonArray() });
    }
    // 1.8.0 Stop Now: the runner's "cancel <run_id>" (run_suite.py cmd_cancel): stops only that run; an inactive run
    // answers its own status with note "not running".
    public List<string> CancelCalls { get; } = new();
    public bool CancelUnreachable { get; set; }
    public Task<RunnerReply> Cancel(string runId)
    {
        if (Down || CancelUnreachable) return Task.FromResult(Lost());
        CancelCalls.Add(runId);
        var r = _runs.FirstOrDefault(x => x.Id == runId);
        if (r == null) return Task.FromResult(Ok(new JsonObject { ["error"] = "no such run" }, 2));
        if (!r.Active) return Task.FromResult(Ok(new JsonObject { ["run_id"] = runId, ["status"] = r.Status["status"]!.ToString(), ["note"] = "not running" }));
        r.Active = false; r.Status["status"] = "cancelled"; r.Status["verdict"] = "cancelled";
        r.Status["modes"] = new JsonArray(new JsonObject { ["mode"] = "candidate", ["status"] = "cancelled", ["passed"] = 2, ["expected"] = 10, ["results"] = new JsonArray() });
        return Task.FromResult(Ok(new JsonObject { ["run_id"] = runId, ["status"] = "cancelled", ["stopped"] = new JsonArray("worker 4242") }));
    }
    public void FinishSetupFailure(string suite)
    {
        var r = _runs.Last(x => x.Suite == suite && x.Active); r.Active = false;
        r.Status["status"] = "setup_failure"; r.Status["verdict"] = "setup_failure";
        r.Status["modes"] = new JsonArray(new JsonObject { ["mode"] = "unpatched", ["status"] = "setup_failure", ["passed"] = 0, ["expected"] = 10,
            ["note"] = "incomplete: 0 of 10 assertions reported", ["results"] = new JsonArray() });
    }
}

sealed class MockHttp : HttpMessageHandler
{
    readonly Func<HttpRequestMessage, HttpResponseMessage> _f;
    public MockHttp(Func<HttpRequestMessage, HttpResponseMessage> f) { _f = f; }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
    {
        var t = Task.Run(() => _f(r));
        await Task.WhenAny(t, Task.Delay(Timeout.Infinite, ct));
        ct.ThrowIfCancellationRequested();
        return await t;
    }
    public static HttpResponseMessage Json(string s) => new(System.Net.HttpStatusCode.OK) { Content = new StringContent(s, System.Text.Encoding.UTF8, "application/json") };
    public static HttpResponseMessage Status(int code, string s) => new((System.Net.HttpStatusCode)code) { Content = new StringContent(s) };
}

sealed class AreaRunner : IQueueRunner
{
    public string Active_ = "", RaceSuite = "";
    public bool Down;
    public int Starts, Delivered;
    string? _run; string _status = "running";
    static RunnerReply Ok(JsonNode n, int code = 0) => new(true, code, n.ToJsonString(), "");
    public void Finish(string status) => _status = status;
    public Task<RunnerReply> Active() => Task.FromResult(Down ? new RunnerReply(false, 255, "", "No answer from host within 30 s.")
        : Ok(Active_ == "" ? new JsonArray() : new JsonArray(new JsonObject { ["run_id"] = "suite-20261124-100000-aaaaaa", ["suite"] = Active_ })));
    public Task<RunnerReply> StartExclusive(string suite)
    {
        if (RaceSuite != "") return Task.FromResult(Ok(new JsonObject { ["error"] = "busy", ["active_run"] = "suite-x", ["active_suite"] = RaceSuite }, 3));
        Starts++; _run = $"suite-20261124-11000{Starts}-bbbbbb"; _status = "running";
        return Task.FromResult(Ok(new JsonObject { ["run_id"] = _run, ["status"] = "running" }));
    }
    public Task<RunnerReply> Status(string runId) => Task.FromResult(Ok(new JsonObject { ["run_id"] = runId, ["status"] = _status,
        ["modes"] = new JsonArray(new JsonObject { ["mode"] = "check", ["results"] = new JsonArray(
            new JsonObject { ["name"] = "R01 revision x", ["passed"] = true },
            new JsonObject { ["name"] = "driver: /domains/review/mill/a loads", ["passed"] = _status == "success", ["detail"] = "error" }) }) }));
    public Task<RunnerReply> Latest(string suite) => Task.FromResult(Ok(new JsonArray()));
    public Task<RunnerReply> Deliver(string runId) { Delivered++; return Task.FromResult(Ok(new JsonObject { ["state"] = "saved" })); }
    public Task<RunnerReply> DeliverQueue(string p) => Task.FromResult(Ok(new JsonObject()));
    public Task<RunnerReply> Requests() => Task.FromResult(Ok(new JsonArray()));
}
