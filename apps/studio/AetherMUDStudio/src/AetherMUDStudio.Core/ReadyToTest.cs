namespace AetherMUDStudio.Core;

/// <summary>Studio 1.0.0 "Tasks": the one testing workflow. Claude keeps the current batch in
/// tools/testsuite/runlist.json on Fedora; this model loads it, shows each test with a simple status and
/// runs one test (Run This) or every test that still needs a result (Run All), one at a time, through
/// the existing runner (TestQueue: start-exclusive, reconciliation, automatic report delivery).
/// Statuses come from the runner, which counts only runs of the current code, so older attempts never
/// decide what is shown. Pressing Run This or Run All is the owner's authorization for exactly the tests
/// in the plan; a prerequisite outside the batch is only run after the owner approves it.</summary>
public enum ReadyStatus { NotRun, Running, Passed, Failed, CouldNotRun, Unknown, Stopped }

public sealed class ReadyItem
{
    public required TestRequest Req { get; init; }
    public string Id => Req.Id;
    public string Name => Req.Name;
    public string Summary => Req.Summary;
    public ReadyStatus Status { get; init; }
    /// <summary>One plain sentence: why this status, what happens next, or why it cannot run now.</summary>
    public string Explanation { get; init; } = "";
    public bool CanRun { get; init; }
    /// <summary>Planned in the current run and waiting its turn.</summary>
    public bool Queued { get; init; }
    public string RunLabel { get; init; } = "Run This";
    /// <summary>The run whose result View Result shows (current code only), if any.</summary>
    public string? ResultRunId { get; init; }
    public static string Word(ReadyStatus s) => s switch
    {
        ReadyStatus.NotRun => "Not run", ReadyStatus.Running => "Running", ReadyStatus.Passed => "Passed",
        ReadyStatus.Failed => "Failed", ReadyStatus.CouldNotRun => "Could not run", ReadyStatus.Stopped => "Stopped", _ => "Status unknown",
    };
    public string StatusWord => Word(Status);
    /// <summary>1.5.1: the estimated run time shown on every card, with a warning for runs over 30 minutes.</summary>
    public string TimeLine => "Estimated run time: " + Req.DurationText + "." + (Req.LongRun ? " WARNING: long run, over 30 minutes." : "") +
                              (Req.Manual ? " Optional, manual only: Run All never starts it." : "");
}

/// <summary>What pressing Run This or Run All will do, decided before anything starts.</summary>
public sealed class RunPlan
{
    /// <summary>Tests to run, in order (prerequisites first).</summary>
    public List<TestRequest> Run { get; } = new();
    /// <summary>Prerequisites outside the current batch that must pass first: shown to the owner for approval.</summary>
    public List<TestRequest> NeedsApproval { get; } = new();
    /// <summary>Requests that cannot run now, each with one sentence.</summary>
    public List<(TestRequest Req, string Why)> Skipped { get; } = new();
    public int EstimateS => Run.Sum(r => r.EstimateS ?? 0);
    public bool Empty => Run.Count == 0;

    public string ApprovalText() =>
        string.Join(" ", NeedsApproval.Select(p => $"'{p.Name}' must pass first ({p.DurationText}). It is not in the current batch.")) +
        " Run it first, then the selected test(s)?";
}

public sealed class ReadyToTest
{
    readonly IQueueRunner _r;
    readonly Func<DateTime> _now;
    public TestQueue Queue { get; }
    List<TestRequest> _all = new();
    string _sig = "";
    public bool Loaded { get; private set; }
    public string? LoadError { get; private set; }
    public DateTime? LoadedAt { get; private set; }

    public ReadyToTest(IQueueRunner runner, string? queueFile = null, Func<DateTime>? now = null)
    {
        _r = runner; _now = now ?? (() => DateTime.UtcNow);
        Queue = new TestQueue(runner, queueFile, _now);
        DropUnstartedItems();          // a queue saved by a closed Studio never runs on its own
    }

    public IReadOnlyList<TestRequest> AllRequests => _all;
    public bool Disconnected => Queue.ConnectionProblem != null;
    public bool Running => Queue.Data.Running || Queue.Current != null;
    public bool StopRequested => Queue.Data.StopAfterCurrent;

    // ------------------------------------------------------------------ loading
    /// <summary>Reads the current requests from Fedora. Runs already in progress there are followed (never
    /// restarted). Nothing is started. Returns an error sentence or null.</summary>
    public async Task<string?> Refresh()
    {
        var r = await _r.Requests();
        if (!r.ConnectionOk) { LoadError = "Could not connect to Fedora: " + r.Message; return LoadError; }
        var list = TestRequest.ParseAll(r.Stdout, out var err);
        if (err != null) { LoadError = "Could not read the tests from Fedora: " + err; return LoadError; }
        _all = list; Loaded = true; LoadError = null; LoadedAt = _now();
        foreach (var q in _all.Where(q => q.State == "running" && q.ActiveRunId != null && Relevant(q)))
            if (!Queue.Data.Items.Any(i => i.RunId == q.ActiveRunId))
                await Queue.AttachRun(q.ActiveRunId!, q.Id, q.Name);
        Queue.ReconnectedDeliveryCheck();
        return null;
    }

    /// <summary>A request in the batch, or one a batch request needs first.</summary>
    bool Relevant(TestRequest q) => q.InBatch || Batch().Any(b => Closure(b).Contains(q.Id));
    IEnumerable<TestRequest> Batch() => _all.Where(q => q.InBatch);
    TestRequest? ById(string id) => _all.FirstOrDefault(q => q.Id == id);

    HashSet<string> Closure(TestRequest q, int depth = 0)
    {
        var s = new HashSet<string>();
        if (depth > 10) return s;
        foreach (var p in q.Requires) { s.Add(p); if (ById(p) is { } pq) s.UnionWith(Closure(pq, depth + 1)); }
        return s;
    }

    // ------------------------------------------------------------------ what the page shows
    QueueItem? ItemOf(TestRequest q) =>
        Queue.Data.Items.LastOrDefault(i => i.RequestId == q.Id || (q.ActiveRunId != null && i.RunId == q.ActiveRunId) || (i.RequestId == null && i.Suite == q.Suite));

    public IReadOnlyList<ReadyItem> Items => Batch().Select(Describe).ToList();

    public ReadyItem Describe(TestRequest q)
    {
        var it = ItemOf(q);
        if (it != null && QState.Active(it.State))
        {
            if (it.Cached || Disconnected)
                return new ReadyItem { Req = q, Status = ReadyStatus.Unknown, Explanation = "Disconnected. Test status will update when reconnected.", ResultRunId = it.RunId };
            return new ReadyItem { Req = q, Status = ReadyStatus.Running, Explanation = it.State == QState.Starting ? "Starting on Fedora." : "Running on Fedora now.", ResultRunId = it.RunId };
        }
        if (it != null && QState.Pending(it.State))
        {
            var next = Queue.Data.Items.FirstOrDefault(i => QState.Pending(i.State)) == it;
            return new ReadyItem { Req = q, Status = ReadyStatus.NotRun, Queued = true, Explanation = next && Queue.Current == null ? "Starting next." : next ? "Runs next." : "Waiting its turn in this run." };
        }
        var dep = it != null && it.State == QState.Blocked && it.RunId == null && q.State is "ready" or "waiting" ? it.Note : null;
        switch (q.State)
        {
            case "running":
                return new ReadyItem { Req = q, Status = Disconnected ? ReadyStatus.Unknown : ReadyStatus.Running,
                    Explanation = Disconnected ? "Disconnected. Test status will update when reconnected." : "Running on Fedora now.", ResultRunId = q.ActiveRunId };
            case "passed":
                return new ReadyItem { Req = q, Status = ReadyStatus.Passed, ResultRunId = q.SatisfiedByRunId,
                    Explanation = "Passed on the current version" + (q.LatestCounts != "" ? $" ({q.LatestCounts})" : "") + ". It is skipped by Run All." };
            case "failed":
                return new ReadyItem { Req = q, Status = ReadyStatus.Failed, CanRun = true, RunLabel = "Run Again", ResultRunId = q.LatestRunId,
                    Explanation = "Failed on the current version" + (q.LatestCounts != "" ? $" ({q.LatestCounts})" : "") + ". View Result shows the failed checks." };
            case "needs_review" when q.LatestVerdict == "cancelled":
                return new ReadyItem { Req = q, Status = ReadyStatus.Stopped, CanRun = true, RunLabel = "Run Again", ResultRunId = q.LatestRunId,
                    Explanation = "Stopped with Stop Now before it gave a result, so there is no pass or fail. Run Again starts it from the beginning." };
            case "needs_review":
                return new ReadyItem { Req = q, Status = ReadyStatus.CouldNotRun, CanRun = true, RunLabel = "Run Again", ResultRunId = q.LatestRunId,
                    Explanation = "The last run stopped before giving a result (setup problem or time limit), so there is no pass or fail." };
            case "blocked":
                return new ReadyItem { Req = q, Status = ReadyStatus.NotRun, CanRun = false,
                    Explanation = "Waiting on Claude: " + (q.StateDetail != "" ? q.StateDetail : "not ready to run yet") + "." };
            case "waiting":
                {
                    var names = string.Join(" and ", q.WaitingOn.Select(w => ById(w)?.Name ?? w));
                    return new ReadyItem { Req = q, Status = ReadyStatus.NotRun, CanRun = true,
                        Explanation = dep != null ? $"Did not run: {names} did not pass." : $"Needs {names} to pass first; Run This runs it first." };
                }
            default:
                return new ReadyItem { Req = q, Status = ReadyStatus.NotRun, CanRun = true,
                    Explanation = dep != null ? "Did not run: a test it needs did not pass." : "Not run on the current version yet." };
        }
    }

    /// <summary>The test running now and the one after it, for the page header.</summary>
    public (QueueItem? Current, QueueItem? Next) NowAndNext() =>
        (Queue.Current, Queue.Data.Items.FirstOrDefault(i => QState.Pending(i.State)));

    // ------------------------------------------------------------------ planning
    /// <summary>Needs a result: never run on the current version, or the last run gave no verdict.
    /// Passed, failed (has a result; Run This reruns it), blocked and running tests are not included.</summary>
    static bool NeedsResult(TestRequest q) => q.State is "ready" or "waiting" or "needs_review";

    public RunPlan PlanRunThis(string id)
    {
        var p = new RunPlan();
        var q = ById(id);
        if (q == null || !q.InBatch) { return p; }
        Add(p, q, explicitTarget: true);
        return p;
    }

    public RunPlan PlanRunAll()
    {
        var p = new RunPlan();
        foreach (var q in Batch())
        {
            if (q.Manual) { p.Skipped.Add((q, "Optional, manual only (" + q.DurationText + "): Run All never starts it. Use Run This on its card.")); continue; }
            if (NeedsResult(q)) Add(p, q, explicitTarget: false);
            else if (q.State == "blocked") p.Skipped.Add((q, Describe(q).Explanation));
        }
        return p;
    }

    void Add(RunPlan p, TestRequest q, bool explicitTarget, int depth = 0)
    {
        if (p.Run.Contains(q) || p.Skipped.Any(s => s.Req == q) || depth > 10) return;
        var it = ItemOf(q);
        if (it != null && (QState.Pending(it.State) || QState.Active(it.State))) return;          // already going
        switch (q.State)
        {
            case "passed": if (explicitTarget) p.Skipped.Add((q, "Already passed on the current version.")); return;
            case "running": return;
            case "blocked": p.Skipped.Add((q, "Waiting on Claude: " + q.StateDetail + ".")); return;
        }
        // prerequisites first
        foreach (var pid in q.Requires)
        {
            var pq = ById(pid);
            if (pq == null) { p.Skipped.Add((q, $"It needs '{pid}', which Fedora does not list.")); return; }
            if (pq.State == "passed") continue;
            if (pq.State == "running" || ItemOf(pq) is { } pit && (QState.Pending(pit.State) || QState.Active(pit.State))) continue;
            if (pq.State is "blocked" or "failed")
            { p.Skipped.Add((q, $"It needs '{pq.Name}' to pass first, and that test is {(pq.State == "failed" ? "failed" : "waiting on Claude")}.")); return; }
            if (!pq.InBatch && !p.NeedsApproval.Contains(pq)) p.NeedsApproval.Add(pq);
            Add(p, pq, explicitTarget: false, depth + 1);
            if (!p.Run.Contains(pq)) { p.Skipped.Add((q, $"It needs '{pq.Name}' to pass first.")); return; }
        }
        p.Run.Add(q);
    }

    // ------------------------------------------------------------------ actions
    /// <summary>Starts the plan: the tests are queued in order and the queue runs them one at a time.
    /// Tests already queued or running are not added twice; a second press changes nothing. A plan that
    /// needs approval is refused unless approved is true.</summary>
    public string Start(RunPlan p, bool approved = false)
    {
        if (p.NeedsApproval.Count > 0 && !approved) return "Not started: " + p.ApprovalText();
        if (p.Empty) return p.Skipped.Count > 0 ? string.Join(" ", p.Skipped.Select(s => $"{s.Req.Name}: {s.Why}")) : "Nothing to run: every test has a result.";
        var added = 0;
        foreach (var q in p.Run)
        {
            var gates = q.Requires.Select(ById).Where(x => x != null && x.State != "passed" && (p.Run.Contains(x) || ItemOf(x) is { } xi && !QState.Finished(xi.State)))
                                  .Select(x => x!.Suite).ToList();
            if (Queue.Add(q.Suite, q.Name, gates, q.EstimateS, q.Id) == null) added++;
        }
        if (!Queue.Data.Running) Queue.Start();
        return added == 0 ? "Already running." : $"Started {added} test(s), about {Math.Max(1, (p.EstimateS + 30) / 60)} min.";
    }

    public string StopAfterCurrent()
    {
        if (!Running) return "Nothing is running.";
        Queue.StopAfterCurrent();
        return Queue.Current != null ? $"{Queue.Current.Title} finishes; nothing more starts." : "Stopped.";
    }

    /// <summary>1.8.0 Stop Now: ends the running task at once (runner "cancel") and starts nothing more.</summary>
    public async Task<string> StopNow()
    {
        if (Queue.Current == null) return "Nothing is running.";
        var msg = await Queue.StopNow();
        DropUnstartedItems();
        await Refresh();
        return msg;
    }

    /// <summary>Call every few seconds while connected: follows the run, starts the next planned test,
    /// saves reports, and reloads the statuses when a run starts or ends.</summary>
    public async Task Tick()
    {
        await Queue.Tick();
        DropUnstartedItems();
        var sig = string.Join(",", Queue.Data.Items.Select(i => i.Id + i.State));
        if (sig != _sig) { _sig = sig; await Refresh(); }
    }

    /// <summary>Tests that were planned but not started when the queue stopped (Stop After Current, or a
    /// restart of Studio) are dropped, so a later Run This runs only what was pressed.</summary>
    void DropUnstartedItems()
    {
        if (Queue.Data.Running) return;
        foreach (var i in Queue.Data.Items.Where(i => QState.Pending(i.State)).ToList()) Queue.Remove(i.Id);
    }

    // ------------------------------------------------------------------ reports
    public enum ReportState { None, Saving, Saved, Failed }

    /// <summary>Saved when every finished run of this session (and the session report) is saved on Fedora.</summary>
    public (ReportState State, string Text) Report()
    {
        var d = Queue.Data;
        var runs = d.Items.Concat(d.History).Where(i => i.RunId != null && QState.Finished(i.State)).ToList();
        // 1.8.3 (owner rule 2026-11-30): results reach Fedora with no manual step; a failure is loud, never silent.
        var failedRun = runs.FirstOrDefault(i => i.ReportState == RState.Failed);
        if (failedRun != null || d.CombinedState == RState.Failed)
            return (ReportState.Failed, "UPLOAD TO FEDORA FAILED: " + (d.CombinedState == RState.Failed ? d.CombinedNote : failedRun!.ReportNote) +
                ". These results are NOT on Fedora yet. Studio retries every minute; Retry tries now.");
        if (runs.Any(i => i.ReportState is RState.Pending or RState.None) || d.CombinedState == RState.Pending)
            return (ReportState.Saving, "Uploading the results to Fedora..." + (d.CombinedNote != "" ? " (" + d.CombinedNote + ")" : ""));
        if (runs.Count > 0) return (ReportState.Saved, "Uploaded to Fedora: " + (d.CombinedState == RState.Saved && d.CombinedFolder != null ? d.CombinedFolder : "test-reports/runs/"));
        return (ReportState.None, "Every finished test is uploaded to Fedora (test-reports/queues/) automatically.");
    }

    /// <summary>Tries the unsaved reports again. Never starts or reruns a test.</summary>
    public void RetryReports() => Queue.RetryReports();

    /// <summary>Runs whose results belong to the current batch (View Report is enabled when there is one).</summary>
    public IReadOnlyList<string> BatchRuns() => Items.Select(i => i.ResultRunId).Where(x => x != null).Select(x => x!).Distinct().ToList();
}
