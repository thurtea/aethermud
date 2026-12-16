using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AetherMUDStudio.Core;

/// <summary>1.1.1: one area test (suite studio-review) of one exact exported revision, run from the Area
/// Editor. One explicit request starts at most one run. It never runs beside another suite: if any run is
/// active it says so and, only if the owner chooses Run After It, waits and starts when the runner is free,
/// with the revision captured at the click (never a newer export). Reports are saved on Fedora by the runner.</summary>
public sealed class AreaTestController(IQueueRunner runner, Func<string, string, Task<(bool Ok, string Message)>> register, Func<DateTime>? clock = null)
{
    public enum Phase { Idle, Checking, Blocked, Waiting, Starting, Running, Passed, Failed, CouldNotRun }
    public const string Suite = SandboxService.ReviewCheckSuite;
    readonly Func<DateTime> _now = clock ?? (() => DateTime.UtcNow);

    public Phase State { get; private set; } = Phase.Idle;
    public string Area { get; private set; } = "";
    public string Revision { get; private set; } = "";
    public string? RunId { get; private set; }
    public string OtherSuite { get; private set; } = "";
    public string Message { get; private set; } = "";
    public DateTime? StartedAt { get; private set; }
    public JsonNode? Report { get; private set; }
    public string ReportSaved { get; private set; } = "";
    public int Starts { get; private set; }

    public bool Busy => State is Phase.Checking or Phase.Waiting or Phase.Starting or Phase.Running;
    public bool Finished => State is Phase.Passed or Phase.Failed or Phase.CouldNotRun;
    public string Word => State switch
    {
        Phase.Checking or Phase.Starting => "Starting", Phase.Blocked => "Another test is running", Phase.Waiting => "Waiting",
        Phase.Running => "Running", Phase.Passed => "Passed", Phase.Failed => "Failed", Phase.CouldNotRun => "Could not run", _ => "",
    };

    public string Elapsed()
    {
        if (StartedAt == null) return "";
        var s = (int)Math.Max(0, (_now() - StartedAt.Value).TotalSeconds);
        return s < 60 ? $"{s} s" : $"{s / 60} min {s % 60:D2} s";
    }

    static string ActiveSuite(RunnerReply r) =>
        (r.Json() as JsonArray)?.Select(x => x?["suite"]?.ToString() ?? x?["run_id"]?.ToString() ?? "").FirstOrDefault(x => x != "") ?? "";

    /// <summary>The owner pressed Test This Area. Returns what to show. A second press while a request is in
    /// progress does nothing.</summary>
    public async Task<string> Request(string area, string revision)
    {
        if (Busy) return Message = $"This area's test is already {Word.ToLowerInvariant()}; nothing else was started.";
        if (!SandboxRules.ValidArea(area) || !Regex.IsMatch(revision ?? "", "^[0-9a-f]{64}$")) return Fail("Export the area first: there is no exported revision to test.");
        Area = area; Revision = revision!; RunId = null; Report = null; ReportSaved = ""; StartedAt = null; OtherSuite = "";
        State = Phase.Checking;
        var a = await runner.Active();
        if (!a.ConnectionOk) return Fail("Not connected to Fedora: " + a.Message);
        var other = ActiveSuite(a);
        if (other != "")
        {
            State = Phase.Blocked; OtherSuite = other;
            return Message = $"Another test is running ({other}). Tests never run side by side. Press Run After It to test revision {Revision[..12]} when it finishes, or try later.";
        }
        return await StartNow(fromWaiting: false);
    }

    /// <summary>Only after Blocked: the owner chose to run this check after the other one.</summary>
    public string RunAfterOther()
    {
        if (State != Phase.Blocked) return Message;
        State = Phase.Waiting;
        return Message = $"Waiting for {OtherSuite} to finish; then revision {Revision[..12]} of /domains/review/{Area} is tested (newer exports are not picked up).";
    }

    public string Cancel()
    {
        if (State is not (Phase.Blocked or Phase.Waiting)) return Message;
        State = Phase.Idle;
        return Message = "Not started. Nothing is waiting.";
    }

    async Task<string> StartNow(bool fromWaiting)
    {
        State = Phase.Starting;
        var reg = await register(Area, Revision);
        if (!reg.Ok)
            return Fail(reg.Message.Contains("not the revision")
                ? $"Not started: the area on Fedora is no longer revision {Revision[..12]} (it changed after you asked). Nothing was tested; export and press Test This Area again."
                : "Not started: " + reg.Message);
        var r = await runner.StartExclusive(Suite);
        var j = r.Json();
        var id = j?["run_id"]?.ToString() ?? "";
        if (r.ConnectionOk && id != "" && r.ExitCode == 0)
        {
            Starts++; RunId = id; StartedAt = _now(); State = Phase.Running;
            return Message = $"Testing revision {Revision[..12]} of /domains/review/{Area} in an isolated test game ({id}).";
        }
        var busy = j?["active_suite"]?.ToString() ?? "";
        if (r.ConnectionOk && busy != "")
        {
            OtherSuite = busy;
            State = fromWaiting ? Phase.Waiting : Phase.Blocked;
            return Message = fromWaiting ? $"{busy} started first; still waiting." : $"Another test is running ({busy}). Press Run After It to test this revision when it finishes.";
        }
        return Fail("Could not start: " + (j?["error"]?.ToString() ?? r.Message));
    }

    string Fail(string why) { State = Phase.CouldNotRun; return Message = why; }

    /// <summary>Called by the page timer. Waiting: starts when no run is active. Running: follows the run.</summary>
    public async Task Tick()
    {
        if (State == Phase.Waiting)
        {
            var a = await runner.Active();
            if (!a.ConnectionOk) { Message = "Waiting; the connection to Fedora is down (nothing is started meanwhile)."; return; }
            var other = ActiveSuite(a);
            if (other == "") await StartNow(fromWaiting: true); else OtherSuite = other;
            return;
        }
        if (State != Phase.Running || RunId == null) return;
        var s = await runner.Status(RunId);
        var j = s.Json();
        if (!s.ConnectionOk || j == null) { Message = "Running; the connection to Fedora is down. The test continues on Fedora."; return; }
        Report = j;
        var status = j["status"]?.ToString() ?? "";
        if (status == "running") { Message = $"Running for {Elapsed()}." + Progress(); return; }
        State = status == "success" ? Phase.Passed : status == "assertion_failure" ? Phase.Failed : Phase.CouldNotRun;
        Message = State switch
        {
            Phase.Passed => $"Passed: revision {Revision[..12]} loads in the isolated test game.",
            Phase.Failed => $"Failed: {Failures().Count} check(s) failed for revision {Revision[..12]}.",
            _ => $"Could not run ({status.Replace('_', ' ')}). This is not a pass or a fail.",
        };
        var d = await runner.Deliver(RunId);
        ReportSaved = d.ConnectionOk && d.Json()?["state"]?.ToString() == "saved" ? "Report saved to Fedora." : "The runner saves the report on Fedora; Studio could not confirm it yet.";
    }

    string Progress()
    {
        var modes = Report?["modes"] as JsonArray;
        var done = modes?.Sum(m => (m?["results"] as JsonArray)?.Count ?? 0) ?? 0;
        return done > 0 ? $" {done} check(s) reported so far." : "";
    }

    public List<(string Name, string Detail)> Failures() =>
        (Report?["modes"] as JsonArray ?? new JsonArray())
            .SelectMany(m => (m?["results"] as JsonArray) ?? new JsonArray())
            .Where(x => x?["passed"]?.ToString() != "true")
            .Select(x => (x?["name"]?.ToString() ?? "", x?["detail"]?.ToString() ?? "")).ToList();
}

/// <summary>1.1.1: the one next action the Area Editor suggests, from the project and the area test.</summary>
public static class AreaHints
{
    public static string Next(AreaDraft d, SandboxRoom? selected, AreaTestController? test, string? lastTestedRevision)
    {
        var m = d.Model;
        if (m.Rooms.Count == 0) return "Click or drag on the grid to create rooms (Paint Rooms is selected).";
        if (test is { State: AreaTestController.Phase.Running or AreaTestController.Phase.Waiting or AreaTestController.Phase.Starting or AreaTestController.Phase.Checking })
            return "The area test is " + test.Word.ToLowerInvariant() + "; the result appears below. You can keep editing; the test uses the exported revision.";
        var issues = d.Issues().Where(i => i.Blocking).ToList();
        var testedOld = lastTestedRevision != null && (d.HasUnexported || lastTestedRevision != m.Revision);
        if (testedOld && issues.Count == 0 && d.HasUnexported) return "The last test applies to an older revision. Export to Fedora, then Test This Area.";
        if (selected != null && !selected.ReadOnly && issues.Any(i => i.Key == selected.Key))
            return $"Describe {selected.Id} in the panel on the right (short and long description, items, exits).";
        if (issues.Count > 0)
            return $"Select a room to describe it, or use Connect to link rooms. {issues.Count} item(s) still to finish (review summary).";
        if (d.HasUnexported || m.Revision == "")
            return m.Revision == "" ? "Ready: Export to Fedora. Review areas are not access-restricted; export only writes files, the test uses an isolated game."
                                    : "Ready: Export to Fedora (the draft has changes that are not on Fedora).";
        if (testedOld) return $"The last test applies to an older revision. Press Test This Area to test revision {m.Revision[..12]}.";
        if (test != null && test.Revision == m.Revision && test.State == AreaTestController.Phase.Failed)
            return $"The test of revision {m.Revision[..12]} failed (see below). Fix the rooms, export again, then Test This Area.";
        if (test != null && test.Revision == m.Revision && test.State == AreaTestController.Phase.CouldNotRun)
            return "The area test could not run (see below). Press Test This Area again when ready.";
        if (lastTestedRevision == null) return $"Exported revision {m.Revision[..12]} is not tested: press Test This Area.";
        return $"Revision {m.Revision[..12]} is exported and its last test finished (see the test line). Keep editing, or export again after changes.";
    }
}
