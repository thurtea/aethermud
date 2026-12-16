using System.Diagnostics;

namespace AetherMUDStudio.Core;

public sealed record DriverValidationResult(bool Passed, string Summary, string RuntimeLog, IReadOnlyList<string> ErrorLogs);
public sealed record DriverValidationTarget(RoomDocument Room, string StagedPath);
public sealed record BatchDriverValidationResult(bool Passed, string Summary, IReadOnlyList<DriverValidationResult> Rooms);

public sealed class DriverValidator(StudioWorkspace workspace)
{
    public async Task<DriverValidationResult> ValidateAsync(RoomDocument room, string stagedPath, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var batch = await ValidateAsync([new DriverValidationTarget(room, stagedPath)], timeout, cancellationToken);
        return batch.Rooms[0];
    }

    public async Task<BatchDriverValidationResult> ValidateAsync(
        IReadOnlyList<DriverValidationTarget> targets, TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (targets.Count == 0) throw new InvalidOperationException("No staged rooms were supplied for driver validation.");
        var runRoot = Path.Combine(SandboxBase(), Guid.NewGuid().ToString("N")[..8]);
        var sandboxLib = Path.Combine(runRoot, "lib");
        Directory.CreateDirectory(runRoot);

        try
        {
            await CopyLibAsync(workspace.LibRoot, sandboxLib, cancellationToken);
            foreach (var target in targets)
            {
                var destination = Path.Combine(sandboxLib, workspace.RelativeToLib(target.Room.SourcePath));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);   // new rooms may add a directory
                File.Copy(target.StagedPath, destination, true);
            }

            var config = Path.Combine(runRoot, "mudos.cfg");
            var targetObjects = targets.Select(target => ObjectPath(target.Room)).ToList();
            var configText = BuildConfig(File.ReadAllText(workspace.DriverConfigPath), sandboxLib, targetObjects);
            var tooLong = configText.Split('\n').FirstOrDefault(line => line.Length + 1 > DriverConfigLineLimit);
            if (tooLong is not null)
                throw new InvalidOperationException($"Sandbox config line exceeds the driver limit of {DriverConfigLineLimit} characters: {tooLong}");
            File.WriteAllText(config, configText);

            using var process = new Process
            {
                StartInfo = new ProcessStartInfo(workspace.DriverPath, config)
                {
                    WorkingDirectory = Path.GetDirectoryName(workspace.DriverPath)!,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                },
            };
            process.Start();
            var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderr = process.StandardError.ReadToEndAsync(cancellationToken);
            var exitTask = process.WaitForExitAsync(cancellationToken);
            var exitedEarly = await Task.WhenAny(exitTask, Task.Delay(timeout, cancellationToken)) == exitTask;
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);
            if (exitedEarly)
            {
                var output = (await stdout + await stderr).Trim();
                var early = targetObjects.Select(targetObject => new DriverValidationResult(false,
                    $"The driver exited before the timeout (exit code {process.ExitCode}): {output}", output, [])).ToList();
                return new BatchDriverValidationResult(false, $"0/{early.Count} staged room(s) validated: the driver exited early.", early);
            }

            var runtime = ReadIfPresent(Path.Combine(sandboxLib, "log", "runtime")) + await stdout + await stderr;
            var errors = Directory.Exists(Path.Combine(sandboxLib, "log", "errors"))
                ? Directory.EnumerateFiles(Path.Combine(sandboxLib, "log", "errors"), "*", SearchOption.AllDirectories)
                    .Select(ReadIfPresent).Where(text => text.Length > 0).ToList()
                : [];
            var preloadFinished = runtime.Contains("Initializations complete", StringComparison.Ordinal);
            var results = targetObjects.Select(targetObject =>
            {
                var targetErrors = errors.Where(log => log.Contains(targetObject, StringComparison.Ordinal)).ToList();
                var targetMentioned = preloadFinished || runtime.Contains(targetObject, StringComparison.Ordinal) || targetErrors.Count > 0;
                var failed = targetErrors.Count > 0;
                return new DriverValidationResult(targetMentioned && !failed,
                    targetMentioned
                        ? failed ? $"Driver reported a load failure for {targetObject}." : $"Driver attempted to preload {targetObject} without a matching error log."
                        : $"The driver started but did not report an attempt to load {targetObject} within {timeout.TotalSeconds:0} seconds.",
                    runtime, targetErrors);
            }).ToList();
            var passed = results.All(result => result.Passed);
            return new BatchDriverValidationResult(passed,
                $"{results.Count(result => result.Passed)}/{results.Count} staged room(s) loaded without matching driver errors.",
                results);
        }
        finally
        {
            if (Directory.Exists(runRoot)) Directory.Delete(runRoot, true);
        }
    }

    const int DriverConfigLineLimit = 120;

    /// <summary>Optional sandbox parent (e.g. a test-runner fixture directory). Default: /tmp/aethermud-studio.</summary>
    public string? SandboxParent { get; init; }

    string SandboxBase() => SandboxParent ??
        (!OperatingSystem.IsWindows() && Directory.Exists("/tmp")
            ? Path.Combine("/tmp", "aethermud-studio")
            : Path.Combine(Path.GetTempPath(), "aethermud-studio"));

    static readonly string[] ExcludedFromSandbox = ["secure/save/users", "secure/save/postal", "log"];

    static async Task CopyLibAsync(string source, string destination, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo("rsync")
        {
            UseShellExecute = false,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add("-a");
        foreach (var excluded in ExcludedFromSandbox)
            start.ArgumentList.Add("--exclude=/" + excluded + "/");
        start.ArgumentList.Add(Path.TrimEndingDirectorySeparator(source) + "/");
        start.ArgumentList.Add(Path.TrimEndingDirectorySeparator(destination) + "/");
        using var copy = Process.Start(start) ?? throw new InvalidOperationException("Could not start rsync for the isolated validation lib.");
        await copy.WaitForExitAsync(cancellationToken);
        if (copy.ExitCode != 0) throw new InvalidOperationException("Could not copy the isolated validation lib: " + await copy.StandardError.ReadToEndAsync(cancellationToken));
        foreach (var excluded in ExcludedFromSandbox)
            Directory.CreateDirectory(Path.Combine(destination, excluded));
        var logSource = Path.Combine(source, "log");
        if (Directory.Exists(logSource))
            foreach (var directory in Directory.EnumerateDirectories(logSource, "*", SearchOption.AllDirectories))
                Directory.CreateDirectory(Path.Combine(destination, "log", Path.GetRelativePath(logSource, directory)));
    }

    string ObjectPath(RoomDocument room) =>
        "/" + Path.ChangeExtension(workspace.RelativeToLib(room.SourcePath), null)!.Replace(Path.DirectorySeparatorChar, '/');

    static string BuildConfig(string original, string sandboxLib, IReadOnlyList<string> targetObjects)
    {
        var lines = original.Replace("\r\n", "\n").Split('\n').ToList();
        Replace(lines, "mudlib directory", sandboxLib);
        Replace(lines, "port number", "21222");
        Replace(lines, "address server port", "21299");
        var preload = Path.Combine(sandboxLib, "secure", "cfg", "preload.cfg");
        var preloadLines = File.ReadAllLines(preload)
            .Select(line => line.Trim() == "/daemon/intermud" ? "#/daemon/intermud" : line);
        File.WriteAllLines(preload, preloadLines);
        File.AppendAllText(preload, "\n# AetherMUD Studio isolated validation targets\n" + string.Join('\n', targetObjects) + "\n");
        return string.Join('\n', lines);
    }

    static void Replace(List<string> lines, string key, string value)
    {
        var index = lines.FindIndex(line => line.TrimStart().StartsWith(key + " :", StringComparison.Ordinal));
        if (index < 0) throw new InvalidOperationException($"Driver configuration is missing '{key} :'.");
        lines[index] = $"{key} : {value}";
    }

    static string ReadIfPresent(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path) : ""; }
        catch (IOException) { return ""; }
    }
}
