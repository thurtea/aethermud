using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace AetherMUDStudio.Core;

/// <summary>One answer from the Fedora runner. ConnectionOk=false means Studio could not reach it
/// (SSH, host key, timeout): never a test result.</summary>
public sealed record RunnerReply(bool ConnectionOk, int ExitCode, string Stdout, string Message)
{
    public JsonNode? Json() { try { return JsonNode.Parse(Stdout); } catch { return null; } }
}

/// <summary>The fixed runner verbs the queue needs (tools/testsuite/run_suite.py).</summary>
public interface IQueueRunner
{
    Task<RunnerReply> StartExclusive(string suite);
    Task<RunnerReply> Status(string runId);
    Task<RunnerReply> Active();
    Task<RunnerReply> Latest(string suite);     // list <suite> 1
    /// <summary>0.9.0: save the review report of one finished run on Fedora (idempotent; never reruns).</summary>
    Task<RunnerReply> Deliver(string runId);
    /// <summary>0.9.0: save the combined report of this queue on Fedora (payload JSON on stdin).</summary>
    Task<RunnerReply> DeliverQueue(string payloadJson);
    /// <summary>1.0.0: the current test requests with the runner's computed states (verb "requests").</summary>
    Task<RunnerReply> Requests();
    /// <summary>1.8.0 Stop Now: the runner's existing verb "cancel <run_id>", which stops only that run's own
    /// processes and marks it cancelled. A runner without it answers "not reached", so nothing is assumed.</summary>
    Task<RunnerReply> Cancel(string runId) => Task.FromResult(new RunnerReply(false, -1, "", "this runner cannot cancel"));
}

/// <summary>Report delivery to Fedora (test-reports/), kept apart from the test result: a delivery
/// problem never changes a verdict.</summary>
public static class RState
{
    public const string None = "", Pending = "pending", Saved = "saved", Failed = "failed";
    public static string Words(string s, string? path, string note) => s switch
    {
        Saved => "Report saved on Fedora" + (path != null ? ": " + path : ""),
        Failed => "Report save FAILED" + (note != "" ? ": " + note : "") + " (the test result is unaffected; Retry Report Delivery)",
        Pending => "Report pending" + (note != "" ? ": " + note : ""),
        _ => "",
    };
}

public static class QState
{
    public const string Queued = "queued", Starting = "starting", Running = "running", Passed = "passed",
        Failed = "failed", SetupFailure = "setup failure", Timeout = "timeout", Cancelled = "cancelled",
        Incomplete = "incomplete", Blocked = "blocked", StartFailed = "could not start";
    public static bool Pending(string s) => s == Queued;
    public static bool Active(string s) => s == Starting || s == Running;
    public static bool Finished(string s) => !Pending(s) && !Active(s);
    /// <summary>1.8.0: what the owner sees. A cancelled run was stopped on purpose (Stop Now), so it reads STOPPED;
    /// the stored value stays "cancelled", the runner's own word.</summary>
    public static string Display(string s) => s == Cancelled ? "STOPPED" : s.ToUpperInvariant();
    public static string FromVerdict(string v) => v switch
    {
        "passed" => Passed, "failed" => Failed, "setup_failure" => SetupFailure, "timeout" => Timeout,
        "cancelled" => Cancelled, "running" => Running, _ => Incomplete,
    };
}

public sealed class QueueItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Suite { get; set; } = "";
    public string Title { get; set; } = "";
    public List<string> Requires { get; set; } = new();
    public int? EstimateS { get; set; }
    public string State { get; set; } = QState.Queued;
    public string? RunId { get; set; }
    public DateTime EnqueuedAt { get; set; }
    public DateTime? StartAttemptAt { get; set; }
    public string Note { get; set; } = "";
    /// <summary>Last status JSON from the runner (kept so the combined report survives a restart).</summary>
    public string? LastStatus { get; set; }
    /// <summary>0.9.0: the request this item satisfies (runlist.json id), when it came from a request.</summary>
    public string? RequestId { get; set; }
    public string ReportState { get; set; } = RState.None;
    public string? ReportPath { get; set; }
    public string ReportNote { get; set; } = "";
    public DateTime? ReportAttemptAt { get; set; }
    /// <summary>0.9.2: the queue session (QueueId) this item was added in. Null for items saved by 0.9.1 and older.</summary>
    public string? Session { get; set; }
    /// <summary>0.9.2: true once the runner confirmed this item's state in this Studio session. A state loaded
    /// from disk is only cached; it is never shown as a verified RUNNING.</summary>
    [JsonIgnore] public bool Verified { get; set; }
    public bool Cached => QState.Active(State) && !Verified;
    public string StateWord => Cached ? $"CACHED, LAST KNOWN {QState.Display(State)} (not verified)" : QState.Display(State);
    public string ReportText => RState.Words(ReportState, ReportPath, ReportNote);
    public override string ToString() =>
        $"{StateWord}  {(Title != "" ? Title : Suite)}" + (RunId != null ? $"  ({RunId})" : "") + (Note != "" ? $"\n  {Note}" : "") +
        (ReportState != RState.None ? $"\n  {ReportText}" : "");
}

public sealed class QueueData
{
    public List<QueueItem> Items { get; set; } = new();
    public bool Running { get; set; }
    public bool StopAfterCurrent { get; set; }
    /// <summary>0.9.0: one id per queue session (q-YYYYMMDD-HHMMSS-hex); combined reports are saved under it.</summary>
    public string? QueueId { get; set; }
    public string CombinedState { get; set; } = RState.None;
    public string? CombinedPath { get; set; }
    /// <summary>1.8.3: the revision folder on Fedora (test-reports/queues/&lt;queue id&gt;/rev-NN) of the last upload.</summary>
    public string? CombinedFolder { get; set; }
    public string CombinedNote { get; set; } = "";
    public string CombinedEvent { get; set; } = "";
    public DateTime? CombinedAttemptAt { get; set; }
    /// <summary>0.9.2: finished items of earlier queue sessions. Kept (newest first) so their reports are still
    /// delivered and they stay visible, but they are never part of the current queue or its combined report.</summary>
    public List<QueueItem> History { get; set; } = new();
}

/// <summary>Sequential test queue: one suite at a time through the existing runner. The runner's
/// start-exclusive refuses while any run is active, so two Studio instances cannot run two suites
/// at once or launch the same item twice; a refused start attaches to the active run of the same
/// suite. Loading a saved queue never starts anything: Running is cleared until Resume.</summary>
public sealed class TestQueue
{
    public QueueData Data { get; private set; } = new();
    readonly IQueueRunner _r;
    readonly Func<DateTime> _now;
    readonly string? _file;
    public string? ConnectionProblem { get; private set; }
    public DateTime? LastRefreshOk { get; private set; }
    public List<string> Events { get; } = new();

    public TestQueue(IQueueRunner runner, string? file = null, Func<DateTime>? now = null)
    {
        _r = runner; _file = file; _now = now ?? (() => DateTime.UtcNow);
        if (_file != null && File.Exists(_file))
        {
            try { Data = JsonSerializer.Deserialize<QueueData>(File.ReadAllText(_file)) ?? new(); } catch { Data = new(); }
            if (Data.Running) Note("Queue loaded after a restart: paused. Press Resume Queue to continue.");
            Data.Running = false;                // never launch queued work on startup
            foreach (var it in Data.Items.Where(i => i.Session != null && i.Session != Data.QueueId && QState.Finished(i.State)).ToList()) ToHistory(it);
            foreach (var it in Data.Items.Where(i => QState.Active(i.State)))
                Note($"{it.RunId ?? it.Suite}: {it.State} is cached from the last Studio session; checked against the runner on connection");
            Save();
        }
    }

    void Note(string e) { Events.Add($"{_now():HH:mm:ss} {e}"); if (Events.Count > 200) Events.RemoveAt(0); }
    public void Save()
    {
        if (_file == null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        var tmp = _file + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(Data, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, _file, true);
    }

    public QueueItem? Current => Data.Items.FirstOrDefault(i => QState.Active(i.State));
    public int Position(QueueItem it) => Data.Items.IndexOf(it) + 1;

    // ------------------------------------------------------------ editing
    public string? Add(string suite, string title, IEnumerable<string>? requires = null, int? estimate = null, string? requestId = null)
    {
        if (Data.Items.Any(i => (i.Suite == suite || (requestId != null && i.RequestId == requestId)) && (QState.Pending(i.State) || QState.Active(i.State))))
            return $"'{title}' is already queued or running.";
        EnsureQueueId();
        Data.Items.Add(new QueueItem { Suite = suite, Title = title, Requires = requires?.ToList() ?? new(), EstimateS = estimate, EnqueuedAt = _now(), RequestId = requestId, Session = Data.QueueId });
        Note($"queued {suite}"); Save(); return null;
    }

    /// <summary>A new queue session id when the queue holds nothing unfinished and its last combined
    /// report is saved (or there is none), so each session's combined report stands on its own.</summary>
    void EnsureQueueId()
    {
        // A cached (unverified) active item does not keep an old session open: it is reconciled on connection
        // and, being from an earlier session, goes to history when it turns out to be finished.
        var live = Data.Items.Any(i => QState.Pending(i.State) || (QState.Active(i.State) && i.Verified));
        if (Data.QueueId != null && (live || Data.Items.Count > 0 && Data.CombinedState != RState.Saved)) return;
        foreach (var it in Data.Items.Where(i => QState.Finished(i.State)).ToList()) ToHistory(it);
        var t = _now();
        Data.QueueId = $"q-{t:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}";
        Data.CombinedState = RState.None; Data.CombinedPath = null; Data.CombinedNote = ""; Data.CombinedEvent = ""; Data.CombinedAttemptAt = null;
    }

    /// <summary>Removes a pending or finished item. The running item cannot be removed (use Stop
    /// After Current, or Cancel on the Tests tab).</summary>
    public string? Remove(string id)
    {
        var it = Data.Items.FirstOrDefault(i => i.Id == id);
        if (it == null) return "not found";
        if (QState.Active(it.State)) return "The running item cannot be removed; it keeps running.";
        Data.Items.Remove(it); Note($"removed {it.Suite}"); Save(); return null;
    }

    public void Move(string id, int delta)
    {
        var it = Data.Items.FirstOrDefault(i => i.Id == id);
        if (it == null || !QState.Pending(it.State)) return;
        var i = Data.Items.IndexOf(it); var j = i + delta;
        if (j < 0 || j >= Data.Items.Count || !QState.Pending(Data.Items[j].State)) return;
        Data.Items[i] = Data.Items[j]; Data.Items[j] = it; Save();
    }

    void ToHistory(QueueItem it)
    {
        Data.Items.Remove(it); Data.History.Insert(0, it);
        if (Data.History.Count > 100) Data.History.RemoveRange(100, Data.History.Count - 100);
    }

    /// <summary>True when a finished item does not belong to the current queue session: it was added in an
    /// earlier session, or (items saved by 0.9.1 and older) its run started before this session began.</summary>
    bool EarlierSession(QueueItem it, JsonNode? status)
    {
        if (Data.QueueId == null) return true;
        if (it.Session != null) return it.Session != Data.QueueId;
        var q = Data.QueueId;
        if (q.Length < 17 || !DateTime.TryParseExact(q.Substring(2, 15), "yyyyMMdd-HHmmss", null,
                System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var created)) return false;
        return DateTime.TryParse(S(status, "started"), null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var st)
               && st < created;
    }

    public void ClearFinished() { Data.Items.RemoveAll(i => QState.Finished(i.State)); if (Data.Items.Count == 0) Data.QueueId = null; Save(); }
    public void Start() { Data.Running = true; Data.StopAfterCurrent = false; Note("queue started"); Save(); }
    public void StopAfterCurrent()
    {
        if (Current == null) { Data.Running = false; Note("queue stopped"); MarkCombined("stopped"); }
        else { Data.StopAfterCurrent = true; Note("queue will stop after the current run"); }
        Save();
    }

    /// <summary>Adds every run the runner reports active that the queue does not know yet, as a
    /// running item at the head of the pending part. Nothing is started.</summary>
    public async Task<string> AttachActive()
    {
        var r = await _r.Active();
        if (!r.ConnectionOk) { ConnectionProblem = r.Message; return "Could not reach the runner: " + r.Message; }
        if (r.Json() is not JsonArray arr) return "The runner did not answer the active-run query.";
        var added = 0;
        foreach (var n in arr)
        {
            var id = S(n, "run_id");
            if (id == "" || Data.Items.Any(i => i.RunId == id)) continue;
            var existing = Data.Items.FirstOrDefault(i => i.Suite == S(n, "suite") && QState.Pending(i.State));
            var it = existing ?? new QueueItem { Suite = S(n, "suite"), Title = S(n, "title"), EnqueuedAt = _now(), Session = Data.QueueId };
            it.Verified = true; it.RunId = id; it.State = QState.Running; it.Note = "attached to an existing run"; it.LastStatus = n!.ToJsonString();
            if (existing == null)
            {
                var at = Data.Items.FindIndex(i => QState.Pending(i.State));
                Data.Items.Insert(at < 0 ? Data.Items.Count : at, it);
            }
            added++; Note($"attached to {id} ({it.Suite})");
        }
        Save();
        return added == 0 ? "No active run to attach to." : $"Attached to {added} active run(s).";
    }

    /// <summary>Adopts one existing run (running or finished) by id, for example the last run of a
    /// requested test taken from history. Nothing is started or rerun.</summary>
    public async Task<string> AttachRun(string runId, string? requestId = null, string? title = null)
    {
        if (Data.Items.Any(i => i.RunId == runId)) return $"{runId} is already in the queue.";
        var r = await _r.Status(runId);
        if (!r.ConnectionOk) { ConnectionProblem = r.Message; return "Could not reach the runner: " + r.Message; }
        var j = r.Json();
        if (j == null || S(j, "run_id") != runId) return "The runner has no report for " + runId + ".";
        var v = S(j, "verdict");
        var it = new QueueItem { Suite = S(j, "suite"), Title = title ?? S(j, "title"), RunId = runId, EnqueuedAt = _now(),
            State = v == "" || v == "running" ? QState.Running : QState.FromVerdict(v), LastStatus = j.ToJsonString(),
            Note = v == "" || v == "running" ? "attached to the run already in progress; not restarted" : "added from history; not rerun",
            RequestId = requestId, Verified = true };
        if (QState.Finished(it.State)) it.ReportState = RState.Pending;
        if (QState.Active(it.State) && Current != null) return $"Another run ({Current.RunId}) is already being followed.";
        EnsureQueueId();
        it.Session = Data.QueueId;
        var pending = Data.Items.FirstOrDefault(i => (i.Suite == it.Suite || (requestId != null && i.RequestId == requestId)) && QState.Pending(i.State));
        if (pending != null) Data.Items.Remove(pending);           // the queued copy would only rerun it
        var at = Data.Items.FindIndex(i => QState.Pending(i.State));
        Data.Items.Insert(at < 0 ? Data.Items.Count : at, it);
        Note($"added {runId} ({it.Suite}) from history: {it.State}"); Save();
        return QState.Active(it.State) ? $"Attached to {it.Title}, already running as {runId}; not restarted."
                                       : $"Added {runId} ({it.Suite}, {it.State}) from history. Nothing was rerun.";
    }

    /// <summary>1.0.0: the runner's report of one run (for View Result), or null when unreachable.</summary>
    public async Task<JsonNode?> StatusOf(string runId)
    {
        var r = await _r.Status(runId);
        if (!r.ConnectionOk) return null;
        var j = r.Json();
        return j != null && S(j, "run_id") == runId ? j : null;
    }

    // ------------------------------------------------------------ Stop Now (1.8.0)
    /// <summary>Ends the running task now through the runner's "cancel <run_id>" and stops Run All: nothing
    /// further starts. Never starts or reruns anything. The cancelled task ends as Cancelled (shown as Stopped),
    /// never Passed or Failed; its report is delivered like any finished run.</summary>
    public async Task<string> StopNow()
    {
        var cur = Current;
        if (cur == null) return "Nothing is running.";
        if (cur.RunId == null) return "The task is still starting on Fedora. Press Stop Now again in a few seconds.";
        Data.Running = false; Data.StopAfterCurrent = false;          // Run All goes no further, whatever cancel answers
        Note($"stop now requested for {cur.Suite} {cur.RunId}"); Save();
        var r = await _r.Cancel(cur.RunId);
        if (!r.ConnectionOk)
            return $"Could not reach the runner ({r.Message}). Nothing more will start, but {cur.Title} may still be running: press Stop Now again.";
        var j = r.Json();
        var st = S(j, "status");
        if (S(j, "run_id") != cur.RunId || st == "")
            return $"The runner gave no clear answer for {cur.RunId}. Nothing more will start; press Stop Now again to retry.";
        await Reconcile(cur);                                           // the runner's own report decides the state
        if (cur.State == QState.Running)                                // report not updated yet: the cancel answer is authoritative
        {
            cur.State = st == "cancelled" ? QState.Cancelled : QState.FromVerdict(st);
            cur.ReportState = RState.Pending; cur.ReportAttemptAt = null;
        }
        if (cur.State == QState.Cancelled) cur.Note = "stopped by the owner (Stop Now)";
        MarkCombined("stopped");
        Note($"{cur.Suite} {cur.RunId}: {QState.Display(cur.State).ToLowerInvariant()} after Stop Now");
        Save();
        return cur.State == QState.Cancelled
            ? $"Stopped {cur.Title}. It has no result; nothing more will start."
            : $"{cur.Title} had already finished ({QState.Display(cur.State).ToLowerInvariant()}); its result stands. Nothing more will start.";
    }

    // ------------------------------------------------------------ the loop (call every few seconds)
    public async Task Tick()
    {
        await Step();
        await DeliverReports();          // after the state update, so a just-finished queue saves its report at once
    }

    async Task Step()
    {
        var cur = Current;
        if (cur != null) { await Reconcile(cur); return; }
        if (!Data.Running) return;
        if (Data.StopAfterCurrent) { Data.Running = false; Data.StopAfterCurrent = false; Note("queue stopped after the current run"); MarkCombined("stopped"); Save(); return; }
        foreach (var it in Data.Items.Where(i => QState.Pending(i.State)).ToList())
        {
            var dep = await DependencyState(it);
            if (dep == "wait") continue;
            if (dep != "ok") { it.State = QState.Blocked; it.Note = dep; Note($"blocked {it.Suite}: {dep}"); Save(); continue; }
            await Launch(it);
            return;
        }
        if (!Data.Items.Any(i => QState.Pending(i.State) || QState.Active(i.State)))
        { Data.Running = false; Note("queue finished"); MarkCombined("finished"); Save(); }
    }

    // ------------------------------------------------------------ report delivery (0.9.0)
    public static readonly TimeSpan RetryEvery = TimeSpan.FromSeconds(60);
    /// <summary>1.8.3: the app name and version sent with each upload (recorded in manifest.json on Fedora).</summary>
    public string Client { get; set; } = "AetherMUD Studio";

    void MarkCombined(string ev)
    {
        if (Data.Items.Count == 0 || Data.QueueId == null) return;
        Data.CombinedState = RState.Pending; Data.CombinedEvent = ev; Data.CombinedNote = ""; Data.CombinedAttemptAt = null;
    }

    /// <summary>Retry Report Delivery: every unsaved report is tried again at the next refresh. No test is
    /// started or rerun by this.</summary>
    public void RetryReports()
    {
        foreach (var i in Data.Items.Concat(Data.History).Where(i => i.RunId != null && QState.Finished(i.State) && i.ReportState != RState.Saved))
        { i.ReportState = RState.Pending; i.ReportAttemptAt = null; }
        if (Data.CombinedState == RState.Failed || (Data.CombinedState == RState.None && Data.QueueId != null && Data.Items.Count > 0 && Current == null && !Data.Running))
            MarkCombined(Data.CombinedEvent == "" ? "manual" : Data.CombinedEvent);
        Data.CombinedAttemptAt = null;
        Note("report delivery retry requested"); Save();
    }

    /// <summary>After a (re)connection: pending deliveries are due at once instead of after the retry
    /// interval, so reports missed while disconnected or closed are saved promptly. Failed ones wait for
    /// Retry Report Delivery.</summary>
    public void ReconnectedDeliveryCheck()
    {
        foreach (var i in Data.Items.Concat(Data.History).Where(i => i.ReportState is RState.Pending or RState.None && i.RunId != null && QState.Finished(i.State))) i.ReportAttemptAt = null;
        if (Data.CombinedState == RState.Pending) Data.CombinedAttemptAt = null;
        Save();
    }

    bool Due(DateTime? last) => last == null || _now() - last.Value >= RetryEvery;

    /// <summary>Saves unsaved reports on Fedora: each finished run once, then the combined report when the
    /// queue has finished or stopped. Runs after a reconnect or app restart as well. Never changes a
    /// test state and never starts a run.</summary>
    public async Task DeliverReports()
    {
        foreach (var it in Data.Items.Concat(Data.History).Where(i => i.RunId != null && QState.Finished(i.State) && i.ReportState != RState.Saved).ToList())
        {
            if (it.ReportState == RState.None) it.ReportState = RState.Pending;
            if (!Due(it.ReportAttemptAt)) continue;
            it.ReportAttemptAt = _now();
            var r = await _r.Deliver(it.RunId!);
            if (!r.ConnectionOk) { it.ReportState = RState.Pending; it.ReportNote = "waiting for the connection; retried automatically"; Save(); return; }
            var j = r.Json();
            switch (S(j, "state"))
            {
                case "saved": it.ReportState = RState.Saved; it.ReportPath = S(j, "path"); it.ReportNote = ""; Note($"report of {it.RunId} saved"); break;
                case "pending": it.ReportState = RState.Pending; it.ReportNote = S(j, "detail"); break;
                default:
                    it.ReportState = RState.Failed;
                    it.ReportNote = S(j, "detail") is { Length: > 0 } d ? d : (r.Message != "" ? r.Message : "the runner gave no answer (is it up to date?)");
                    Note($"report of {it.RunId} not saved: {it.ReportNote}"); break;
            }
            Save();
        }
        // 1.8.3: uploads also while the next run is going (a 'progress' revision after each run), and a failed upload
        // is retried automatically every RetryEvery while the status line stays loud (ReadyToTest.Report).
        if (Data.CombinedState is RState.Pending or RState.Failed && Data.QueueId != null && Due(Data.CombinedAttemptAt))
        {
            Data.CombinedAttemptAt = _now();
            var r = await _r.DeliverQueue(CombinedPayload());
            if (!r.ConnectionOk) { Data.CombinedNote = "waiting for the connection; retried automatically"; Save(); return; }
            var j = r.Json();
            if (S(j, "state") == "saved")
            {
                Data.CombinedState = RState.Saved; Data.CombinedPath = S(j, "path"); Data.CombinedNote = S(j, "already") == "true" ? "already saved" : "";
                Data.CombinedFolder = S(j, "folder") is { Length: > 0 } fo ? fo : Data.CombinedPath is { } cp && cp.LastIndexOf('/') > 0 ? cp[..cp.LastIndexOf('/')] : null;
                foreach (var id in (j?["runs_saved"] as JsonArray ?? new JsonArray()).Select(x => x?.ToString()))
                    foreach (var it in Data.Items.Where(i => i.RunId == id && i.ReportState != RState.Saved)) { it.ReportState = RState.Saved; it.ReportNote = ""; }
                Note($"combined report saved: {Data.CombinedPath}");
            }
            else
            {
                Data.CombinedState = RState.Failed;
                Data.CombinedNote = S(j, "detail") is { Length: > 0 } d ? d : (r.Message != "" ? r.Message : "the runner gave no answer (is it up to date?)");
                Note($"combined report not saved: {Data.CombinedNote}");
            }
            Save();
        }
    }

    /// <summary>The queue as the runner's deliver-queue verb expects it. Studio's state is only used by the
    /// runner for items that never got a run; run facts come from the runner's own reports.</summary>
    public string CombinedPayload() => new JsonObject
    {
        ["queue_id"] = Data.QueueId, ["event"] = Data.CombinedEvent == "" ? "manual" : Data.CombinedEvent, ["client"] = Client,
        ["items"] = new JsonArray(Data.Items.Take(60).Select(i => (JsonNode)new JsonObject
        {
            ["request_id"] = i.RequestId ?? "", ["suite"] = i.Suite, ["run_id"] = i.RunId, ["state"] = i.State,
            ["note"] = i.Note.Length > 300 ? i.Note[..300] : i.Note,
        }).ToArray()),
    }.ToJsonString();

    /// <summary>"ok", "wait" (a required suite is still queued or running earlier), or a block reason.</summary>
    async Task<string> DependencyState(QueueItem it)
    {
        foreach (var req in it.Requires)
        {
            var mine = Data.Items.IndexOf(it);
            var inQueue = Data.Items.Where(i => i.Suite == req).ToList();
            var before = inQueue.Where(i => Data.Items.IndexOf(i) < mine).ToList();
            if (before.Any(i => QState.Pending(i.State) || QState.Active(i.State))) return "wait";
            var last = before.LastOrDefault();
            if (last != null)
            {
                if (last.State != QState.Passed) return $"requires '{req}', whose candidate result was {last.State}";
                continue;
            }
            if (inQueue.Any()) return $"requires '{req}', which is queued after it; move '{req}' up";
            var r = await _r.Latest(req);
            if (!r.ConnectionOk) { ConnectionProblem = r.Message; return "wait"; }
            var v = (r.Json() as JsonArray)?.FirstOrDefault();
            if (v == null) return $"requires '{req}', which has never been run";
            if (S(v, "verdict") != "passed") return $"requires '{req}', whose latest run {S(v, "run_id")} is {S(v, "verdict")}";
        }
        return "ok";
    }

    async Task Launch(QueueItem it)
    {
        it.State = QState.Starting; it.StartAttemptAt = _now(); it.Note = "starting"; Save();   // saved BEFORE asking
        var r = await _r.StartExclusive(it.Suite);
        if (!r.ConnectionOk)
        {
            ConnectionProblem = r.Message;
            it.Note = "start not confirmed (connection lost); checking the runner before doing anything else";
            Note($"start of {it.Suite} not confirmed: {r.Message}"); Save(); return;
        }
        ConnectionProblem = null; LastRefreshOk = _now();
        var j = r.Json();
        var id = S(j, "run_id");
        if (r.ExitCode == 0 && id != "")
        { it.RunId = id; it.State = QState.Running; it.Verified = true; it.Note = ""; Note($"started {it.Suite} as {id}"); Save(); return; }
        var active = S(j, "active_run");
        if (active != "")
        {
            if (S(j, "active_suite") == it.Suite)
            { it.RunId = active; it.State = QState.Running; it.Verified = true; it.Note = "attached: this suite was already running"; Note($"attached {it.Suite} to {active}"); }
            else
            { it.State = QState.Queued; it.StartAttemptAt = null; it.Note = $"waiting: {S(j, "active_suite")} ({active}) is running"; }
            Save(); return;
        }
        it.State = QState.StartFailed; it.Note = S(j, "error") != "" ? S(j, "error") : r.Message;
        Note($"could not start {it.Suite}: {it.Note}"); Save();
    }

    async Task Reconcile(QueueItem it)
    {
        if (it.RunId == null)
        {
            // A start whose answer was lost: look for the run before ever starting again.
            var a = await _r.Active();
            if (!a.ConnectionOk) { ConnectionProblem = a.Message; return; }
            ConnectionProblem = null; LastRefreshOk = _now();
            var found = (a.Json() as JsonArray)?.FirstOrDefault(n => S(n, "suite") == it.Suite);
            if (found == null)
            {
                var l = await _r.Latest(it.Suite);
                var last = (l.Json() as JsonArray)?.FirstOrDefault();
                if (last != null && it.StartAttemptAt != null && DateTime.TryParse(S(last, "started"), null,
                        System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var st)
                    && st >= it.StartAttemptAt.Value.AddSeconds(-30))
                    found = last;
            }
            if (found != null) { it.RunId = S(found, "run_id"); it.State = QState.Running; it.Verified = true; it.Note = "attached after an unconfirmed start"; Note($"attached {it.Suite} to {it.RunId}"); }
            else { it.State = QState.Queued; it.StartAttemptAt = null; it.Note = "the start never reached the runner; queued again"; }
            Save(); return;
        }
        var r = await _r.Status(it.RunId);
        if (!r.ConnectionOk) { ConnectionProblem = r.Message; return; }       // not a test result
        var j = r.Json();
        if (j == null || S(j, "run_id") == "") { ConnectionProblem = "The runner answered without a report: " + r.Message; return; }
        ConnectionProblem = null; LastRefreshOk = _now();
        if (S(j, "run_id") != it.RunId) { ConnectionProblem = $"The runner answered for {S(j, "run_id")}, not {it.RunId}"; return; }
        it.LastStatus = j.ToJsonString();
        it.Verified = true;                   // the runner's own report for this exact run id
        var v = S(j, "verdict");
        if (v == "" || v == "running") { it.State = QState.Running; return; }
        it.State = QState.FromVerdict(v);
        it.Note = S(j, "status_detail");
        it.ReportState = RState.Pending; it.ReportAttemptAt = null;
        if (EarlierSession(it, j))
        {
            // A cached run from an earlier queue session that has finished: history, never an active item of
            // this queue and never part of its combined report. Nothing is started or repeated.
            it.Note = (it.Note == "" ? "" : it.Note + "; ") + "from an earlier queue session; moved to history";
            ToHistory(it);
            Note($"{it.Suite} {it.RunId} (earlier session) finished: {it.State}; moved to history");
            if (Data.StopAfterCurrent) { Data.Running = false; Data.StopAfterCurrent = false; Note("queue stopped after the current run"); }
            Save(); return;
        }
        Note($"{it.Suite} {it.RunId} finished: {it.State}");
        if (Data.StopAfterCurrent) { Data.Running = false; Data.StopAfterCurrent = false; Note("queue stopped after the current run"); MarkCombined("stopped"); }
        else if (!Data.Running && !Data.Items.Any(i => QState.Pending(i.State) || QState.Active(i.State))) MarkCombined("finished");
        else MarkCombined("progress");      // 1.8.3: upload after every run, not only when the queue ends
        Save();
    }

    // ------------------------------------------------------------ combined report
    public string CombinedReport()
    {
        var items = Data.Items;
        var sb = new StringBuilder();
        int passed = items.Count(i => i.State == QState.Passed);
        var notPassed = items.Where(i => i.State != QState.Passed).ToList();
        sb.AppendLine($"# Combined test handoff ({items.Count} suite(s))");
        sb.AppendLine();
        if (items.Count > 0 && notPassed.Count == 0) sb.AppendLine($"Overall: all {passed} queued suite(s) passed on their candidate modes.");
        else
        {
            sb.AppendLine($"Overall: {passed} of {items.Count} passed. NOT all suites passed.");
            foreach (var g in notPassed.GroupBy(i => i.State))
                sb.AppendLine($"  {g.Key}: {string.Join(", ", g.Select(i => i.Suite))}");
        }
        sb.AppendLine("Comparison (unpatched/baseline) modes are shown separately and never count as candidate failures.");
        foreach (var it in items)
        {
            sb.AppendLine();
            sb.AppendLine($"## {it.Suite}: {it.State.ToUpperInvariant()}" + (it.RunId != null ? $"   run {it.RunId}" : "   (no run)"));
            if (it.Note != "") sb.AppendLine($"Note: {it.Note}");
            JsonNode? j = null; try { if (it.LastStatus != null) j = JsonNode.Parse(it.LastStatus); } catch { }
            if (j == null) { if (it.State == QState.Blocked || it.State == QState.Queued) sb.AppendLine("Not run."); continue; }
            sb.AppendLine($"Candidate: {S(j, "candidate")}   harness version {S(j, "suite_version")}   started {S(j, "started")}   elapsed {S(j, "elapsed_s")} s");
            if (it.State == QState.Timeout)
                sb.AppendLine("TIMEOUT: a time limit stopped the run. This is not an assertion failure and not a gameplay verdict.");
            sb.AppendLine("Tested files:");
            foreach (var m in j["modes"] as JsonArray ?? new JsonArray())
            {
                var ovs = m?["overlays"] as JsonArray;
                if (ovs != null && ovs.Count > 0)
                {
                    sb.AppendLine($"  mode {S(m, "mode")}: {ovs.Count} overlaid file(s), hashed by the harness after copying");
                    foreach (var g in ovs.GroupBy(o => S(o, "batch")))
                    {
                        sb.AppendLine($"    {g.Key}");
                        foreach (var o in g) sb.AppendLine($"      {Short(S(o, "sha256"))}  {S(o, "file")}");
                    }
                }
                else if (S(m, "mode") is "unpatched" or "baseline") sb.AppendLine($"  mode {S(m, "mode")}: copy of the live library, no overlay recorded");
                else sb.AppendLine($"  mode {S(m, "mode")}: overlay provenance NOT recorded by this run's harness");
            }
            if (j["candidate_hashes"] is JsonObject ch && ch.Count > 0)
                sb.AppendLine("  Runner hashes from the worktree at run start (not proof of what a mode loaded): " +
                              string.Join(", ", ch.Select(kv => $"{kv.Key} {Short(kv.Value?.ToString() ?? "")}")));
            var baseline = new HashSet<string> { "unpatched", "baseline" };
            foreach (var m in j["modes"] as JsonArray ?? new JsonArray())
            {
                var isBase = baseline.Contains(S(m, "mode"));
                var line = $"{(isBase ? "Comparison" : "Candidate")} mode {S(m, "mode")}: {S(m, "status")}, {S(m, "passed")}/{S(m, "expected")} passed";
                if (isBase)
                {
                    var b = (j["baseline"] as JsonArray)?.FirstOrDefault(x => S(x, "mode") == S(m, "mode"));
                    if (b != null && S(b, "expected_pass") != "") line += $" (expected {S(b, "expected_pass")} for the old behavior: {(S(b, "matches") == "true" ? "as expected" : "DIFFERS from the expectation")})";
                    sb.AppendLine(line);
                    if (S(m, "status") == "setup_failure") sb.AppendLine($"  SETUP FAILURE: {S(m, "note")}");
                    continue;
                }
                sb.AppendLine(line);
                if (S(m, "status") is "setup_failure" or "timeout") sb.AppendLine($"  {S(m, "status").ToUpperInvariant()} (not a gameplay result): {S(m, "note")}");
                foreach (var res in m!["results"] as JsonArray ?? new JsonArray())
                    if (S(res, "passed") != "true") sb.AppendLine($"  FAIL {S(res, "name")}\n       {S(res, "detail")}");
            }
        }
        sb.AppendLine();
        sb.AppendLine("## Prompt (paste to the assistant)");
        sb.AppendLine("The combined results above come from the Studio test queue. For each suite report briefly: pass or fail");
        sb.AppendLine("of the candidate against its stated expectation; which assertions matter; whether a failure is a setup");
        sb.AppendLine("or harness failure rather than gameplay; any real code defect with file and line; blocked or unfinished");
        sb.AppendLine("suites and what they need; the next bounded change. Do not start or poll any suite.");
        return Redactor.Redact(sb.ToString(), new());      // assertion details can name private save paths
    }

    static string Short(string h) => h.Length > 16 ? h[..16] : h;

    public static string S(JsonNode? n, string k)
    {
        try
        {
            var v = n?[k];
            if (v == null) return "";
            return v is JsonValue jv && jv.TryGetValue<bool>(out var b) ? (b ? "true" : "false") : v.ToString();
        }
        catch { return ""; }
    }
}
