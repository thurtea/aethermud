using System.Collections.ObjectModel;
using Terminal.Gui;

namespace AetherMUDStudio.Tasks;

/// <summary>Studio Tasks 2.0.0 (owner 2026-12-11): the owner's game console on Fedora, for the simple workflow
/// (CLAUDE.md 2026-12-10: Claude edits the live lib, the owner updates or restarts). The installer queue, Ready to Test
/// batch and background runs of 1.x belonged to the old staged workflow and are no longer shown.
/// One list of actions on the left, their output on the right, the game's state at the bottom. Nothing starts by
/// itself; Restart asks for a typed y.</summary>
public sealed class OpsApp(string root, IProc proc, NextPrompt next)
{
    public const string Version = "2.0.0";
    readonly TextView _out = new() { ReadOnly = true, WordWrap = false, X = 0, Y = 0, Width = Dim.Fill(), Height = Dim.Fill() };
    readonly Label _game = new() { X = 0, Y = Pos.AnchorEnd(1), Width = Dim.Fill() };
    string Lib => Path.Combine(root, "nightmare3_fluffos_v2", "lib");
    bool _busy;

    (string Label, Func<Task> Run)[] Actions() =>
    [
        ("Game status", Status),
        ("Restart the game", Restart),
        ("Error log (log/errors)", Errors),
        ("Runtime log", () => Tail(Path.Combine(Lib, "log", "runtime"), 80)),
        ("Restarts and crashes", Crashes),
        ("Compile check a file", Compile),
        ("Studio crash reports", CrashReports),
        ("Staff requests", StaffRequests),
        ("Apply an approved file", ApplyFile),
        ("Next Prompt", NextPromptView),
        ("Quit", () => { Application.RequestStop(); return Task.CompletedTask; }),
    ];

    public void Run()
    {
        Application.Init();
        var top = Application.Top;
        var win = new Window($"AetherMUD Studio Tasks {Version}  {root}  -  Enter runs, Ctrl+Q quits") { X = 0, Y = 0, Width = Dim.Fill(), Height = Dim.Fill() };
        var acts = Actions();
        var left = new FrameView("Actions") { X = 0, Y = 0, Width = 30, Height = Dim.Fill(1) };
        var list = new ListView(new ObservableCollection<string>(acts.Select(a => a.Label)).ToList()) { X = 0, Y = 0, Width = Dim.Fill(), Height = Dim.Fill() };
        left.Add(list);
        var right = new FrameView("Output") { X = 30, Y = 0, Width = Dim.Fill(), Height = Dim.Fill(1) };
        right.Add(_out);
        list.OpenSelectedItem += e => _ = Do(acts[e.Item].Run);
        win.Add(left, right, _game);
        top.Add(win);
        _out.CanFocus = false;
        list.SetFocus();
        _ = Do(Status);
        Application.Run();
        Application.Shutdown();
    }

    async Task Do(Func<Task> f)
    {
        if (_busy) { _game.Text = "Busy: wait for the last action to finish."; return; }
        _busy = true;
        try { await f(); }
        catch (Exception e) { Show("Error: " + e); }
        finally { _busy = false; }
    }

    /// <summary>Set by PrintOnly: Show writes to the console instead of the window (tasks.sh --show).</summary>
    bool _console;

    void Show(string text)
    {
        if (_console) { Console.WriteLine(text); return; }
        Application.MainLoop.Invoke(() => { _out.Text = text.Replace("\r", ""); _out.TopRow = 0; });
    }

    /// <summary>tasks.sh --show status|errors|runtime|crashes|crash-reports|requests: the read-only actions, printed.</summary>
    public async Task<int> PrintOnly(string what)
    {
        _console = true;
        Func<Task>? f = what switch
        {
            "errors" => Errors, "runtime" => () => Tail(Path.Combine(Lib, "log", "runtime"), 80), "crashes" => Crashes,
            "crash-reports" => CrashReports, "requests" => StaffRequests, _ => null,
        };
        if (what == "status") { var (_, o) = await proc.Run(Path.Combine(root, "mud.sh"), ["status"], root, 30); Console.WriteLine(o); return 0; }
        if (f == null) { Console.WriteLine("--show status|errors|runtime|crashes|crash-reports|requests"); return 2; }
        await f();
        return 0;
    }

    async Task Status()
    {
        var (_, o) = await proc.Run(Path.Combine(root, "mud.sh"), ["status"], root, 30);
        Show(o);
        var line = o.Split('\n').FirstOrDefault(l => l.Contains("RUNNING") || l.Contains("STOPPED") || l.Contains("NOT")) ?? "";
        Application.MainLoop.Invoke(() => _game.Text = "Game: " + line.Replace("[mud]", "").Trim());
    }

    async Task Restart()
    {
        if (!Confirm("Restart the game", "This stops and starts the game. Everyone connected is disconnected.\n" +
                     "Is everyone logged out? Type y to restart.")) { Show("Not restarted."); return; }
        Show("Restarting...\n");
        var (code, o) = await proc.Run(Path.Combine(root, "mud.sh"), ["restart"], root, 300);
        Show($"./mud.sh restart exit {code}\n\n{o}");
        await Status();
        Show($"./mud.sh restart exit {code}\n\n{o}");
    }

    static bool Confirm(string title, string text)
    {
        var ok = false;
        var tf = new TextField("") { X = 1, Y = 4, Width = 5 };
        var yes = new Button("OK", true);
        var no = new Button("Cancel");
        var d = new Dialog(title, 70, 10, yes, no);
        d.Add(new Label(text) { X = 1, Y = 1 }, tf);
        yes.Clicked += () => { ok = tf.Text?.ToString()?.Trim().ToLowerInvariant() == "y"; Application.RequestStop(); };
        no.Clicked += () => Application.RequestStop();
        tf.SetFocus();
        Application.Run(d);
        return ok;
    }

    static string? Ask(string title, string prompt)
    {
        string? val = null;
        var tf = new TextField("") { X = 1, Y = 3, Width = Dim.Fill(1) };
        var ok = new Button("OK", true);
        var no = new Button("Cancel");
        var d = new Dialog(title, 76, 9, ok, no);
        d.Add(new Label(prompt) { X = 1, Y = 1 }, tf);
        ok.Clicked += () => { val = tf.Text?.ToString()?.Trim(); Application.RequestStop(); };
        no.Clicked += () => Application.RequestStop();
        tf.SetFocus();
        Application.Run(d);
        return string.IsNullOrEmpty(val) ? null : val;
    }

    Task Tail(string file, int lines)
    {
        if (!File.Exists(file)) { Show(file + ": no such file."); return Task.CompletedTask; }
        var all = File.ReadAllLines(file);
        Show($"{file} (last {Math.Min(lines, all.Length)} of {all.Length} lines)\n\n" + string.Join("\n", all.Skip(Math.Max(0, all.Length - lines))));
        return Task.CompletedTask;
    }

    Task Errors()
    {
        var dir = Path.Combine(Lib, "log", "errors");
        var files = Directory.Exists(dir)
            ? new DirectoryInfo(dir).GetFiles("*", SearchOption.AllDirectories).Where(f => f.Length > 0).OrderByDescending(f => f.LastWriteTime).ToList()
            : [];
        if (files.Count == 0) { Show("log/errors is empty: nothing failed to load."); return Task.CompletedTask; }
        var sb = new System.Text.StringBuilder($"{files.Count} error file(s), newest first:\n\n");
        foreach (var f in files.Take(6))
        {
            var lines = File.ReadAllLines(f.FullName);
            sb.Append($"== {Path.GetRelativePath(Lib, f.FullName)}  ({f.LastWriteTime:yyyy-MM-dd HH:mm})\n");
            sb.Append(string.Join("\n", lines.Skip(Math.Max(0, lines.Length - 15)))).Append("\n\n");
        }
        Show(sb.ToString());
        return Task.CompletedTask;
    }

    Task Crashes()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var n in new[] { "restarts", "crashes" })
        {
            var f = Path.Combine(Lib, "log", n);
            if (!File.Exists(f)) continue;
            var l = File.ReadAllLines(f);
            sb.Append($"== log/{n} (last 15)\n").Append(string.Join("\n", l.Skip(Math.Max(0, l.Length - 15)))).Append("\n\n");
        }
        Show(sb.Length > 0 ? sb.ToString() : "No restart or crash log yet.");
        return Task.CompletedTask;
    }

    async Task Compile()
    {
        var f = Ask("Compile check", "Lib file to check, e.g. daemon/rifts_spells_d.c (space-separated for several):");
        if (f == null) { Show("Nothing checked."); return; }
        var files = f.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => x.TrimStart('/')).ToList();
        var bad = files.Where(x => !x.EndsWith(".c") || x.Contains("..") || !File.Exists(Path.Combine(Lib, x))).ToList();
        if (bad.Count > 0) { Show("Not a .c file in the lib: " + string.Join(", ", bad)); return; }
        Show("Compiling in a throwaway copy of the lib (about a minute)...\n");
        var args = new List<string> { "-rn", "bash", "-c", "ip link set lo up && exec python3 -I \"$0\" \"$@\"",
            Path.Combine(root, "tools", "compile_check", "compile_check.py"), Path.Combine(root, "run", "cc-tasks") };
        args.AddRange(files);
        var (code, o) = await proc.Run("unshare", args, root, 300);
        Show((code == 0 ? "PASS\n\n" : $"FAIL (exit {code})\n\n") + o);
    }

    Task CrashReports() => ListFolder(Path.Combine(root, "apps", "studio", "staging", "crash"), "Studio crash reports");
    string StaffStaging => Path.Combine(root, "apps", "studio", "staging", "staff");

    /// <summary>File write requests from the Studio editor, by state, newest first; the log tail after them.</summary>
    Task StaffRequests()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var which in new[] { "approved", "pending", "done" })
        {
            var dir = Path.Combine(StaffStaging, "files", which);
            var rows = Directory.Exists(dir) ? new DirectoryInfo(dir).GetFiles("*.json").OrderByDescending(f => f.LastWriteTime).Take(20).ToList() : [];
            sb.Append($"== {which} file changes: {rows.Count}{(which == "approved" ? "  (Apply an approved file puts one live)" : "")}\n");
            foreach (var f in rows)
            {
                try
                {
                    var j = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(f.FullName))!;
                    sb.Append($"  {j["id"]}  /{j["path"]}  from {j["requester"]} ({j["rank"]})" +
                              (j["approved_by"] is { } ab ? $", approved by {ab}" : "") + (j["outcome"] is { } oc ? $", {oc}" : "") +
                              (j["note"]?.ToString() is { Length: > 0 } n ? $"  note: {n}" : "") + "\n");
                }
                catch { sb.Append("  (unreadable) " + f.Name + "\n"); }
            }
            sb.Append('\n');
        }
        var log = Path.Combine(StaffStaging, "requests.log");
        if (File.Exists(log)) { var l = File.ReadAllLines(log); sb.Append("== requests.log (last 15)\n").Append(string.Join("\n", l.Skip(Math.Max(0, l.Length - 15)))); }
        Show(sb.ToString());
        return Task.CompletedTask;
    }

    /// <summary>Owner only: an approved file request goes into the live lib (staff_endpoint.py apply backs up the old
    /// file to backups/edits-&lt;date&gt;/studio/). The update command is shown; nothing is updated or restarted.</summary>
    async Task ApplyFile()
    {
        await StaffRequests();
        var id = Ask("Apply an approved file", "Request id from the approved list (16 letters and digits):");
        if (id == null) { Show("Nothing applied."); return; }
        if (!System.Text.RegularExpressions.Regex.IsMatch(id, "^[0-9a-f]{16}$")) { Show("Not a request id: " + id); return; }
        var pj = Path.Combine(StaffStaging, "files", "approved", id + ".json");
        if (!File.Exists(pj)) { Show("No approved request " + id + "."); return; }
        var path = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(pj))?["path"]?.ToString() ?? "?";
        if (!Confirm("Apply " + id, $"Put /{path} live? The current file is backed up first.\nType y to apply.")) { Show("Nothing applied."); return; }
        var (code, o) = await proc.Run("python3", ["-I", Path.Combine(root, "tools", "studio", "staff_endpoint.py"),
            "--lib", Lib, "--staging", StaffStaging, "apply"], root, 60, stdin: System.Text.Json.JsonSerializer.Serialize(new { id }));
        string msg;
        try
        {
            var j = System.Text.Json.Nodes.JsonNode.Parse(o)!;
            msg = j["ok"]?.GetValue<bool>() == true
                ? $"Applied: /{j["path"]} is live.\nBackup: {(j["backup"]?.ToString() is { Length: > 0 } b ? b : "none (new file)")}\n" +
                  (j["update"]?.ToString() is { Length: > 0 } u ? $"\nIn the game, as a wizard: {u}\n(a /std/ or /secure/ file needs ./mud.sh restart instead)" : "")
                : "Not applied: " + j["error"];
        }
        catch { msg = $"apply exit {code}:\n{o}"; }
        Show(msg);
    }

    Task ListFolder(string dir, string what)
    {
        if (!Directory.Exists(dir)) { Show($"{what}: none yet ({dir})."); return Task.CompletedTask; }
        var files = new DirectoryInfo(dir).GetFiles("*", SearchOption.AllDirectories).OrderByDescending(f => f.LastWriteTime).ToList();
        if (files.Count == 0) { Show($"{what}: none."); return Task.CompletedTask; }
        var sb = new System.Text.StringBuilder($"{what}: {files.Count}, newest first ({dir})\n\n");
        foreach (var f in files.Take(30)) sb.Append($"{f.LastWriteTime:yyyy-MM-dd HH:mm}  {Path.GetRelativePath(dir, f.FullName)}  {f.Length} bytes\n");
        var newest = files[0];
        if (newest.Length < 64_000) sb.Append($"\n== newest: {newest.Name}\n").Append(File.ReadAllText(newest.FullName));
        Show(sb.ToString());
        return Task.CompletedTask;
    }

    async Task NextPromptView()
    {
        var (ok, text) = await next.Generate();
        if (!ok) { Show(text); return; }
        var r = next.Save(text);
        Show(r.Message + "\n\n" + text);
    }
}
