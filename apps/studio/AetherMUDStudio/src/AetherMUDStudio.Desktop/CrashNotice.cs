using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using AetherMUDStudio.Core;

namespace AetherMUDStudio.Desktop;

/// <summary>1.6.3: shown once at launch when the previous session did not close normally (StudioLog.LastEnd).
/// Open Crash Report, Send to Fedora (tools/studio/crash.sh), Close. 1.8.3: no Copy for Assistant.</summary>
public sealed class CrashNotice : Window
{
    public readonly TextBlock Status = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    public readonly Button OpenReport = new() { Content = "Open Crash Report" };
    public readonly Button Send = new() { Content = "Send to Fedora" };
    public readonly Button CloseButton = new() { Content = "Close" };
    public string ReportText { get; }

    public CrashNotice(MainWindow owner, StudioLog.PreviousEnd end)
    {
        Title = "AetherMUD Studio closed unexpectedly";
        Width = 620; SizeToContent = SizeToContent.Height; CanResize = false;
        ReportText = StudioLog.ReportText(end);
        var local = end.FlagUtc.ToLocalTime();
        var head = new TextBlock
        {
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            Text = $"Studio closed unexpectedly during the session started {local:yyyy-MM-dd HH:mm}. " +
                   (end.CrashFile != null
                       ? "A crash report was written: " + Path.GetFileName(end.CrashFile) + "."
                       : "No .NET error was recorded (the process ended from outside, for example sleep, an update restart or low memory); the last session log lines are kept instead.") +
                   " Tests already started on Fedora keep running there; open Tasks to see which remain.",
        };
        OpenReport.IsEnabled = end.CrashFile != null;
        OpenReport.Click += (_, _) =>
        {
            var target = end.CrashFile ?? StudioLog.LogDir;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true }); }
            catch (Exception e) { Status.Text = "Could not open it: " + e.Message; }
        };
        Send.Click += async (_, _) =>
        {
            Send.IsEnabled = false; Status.Text = "Sending...";
            var r = await owner.SendCrashReport(ReportText);
            var saved = r.Json()?["saved"]?.ToString();
            Status.Text = r.Ok && saved != null ? "Saved on Fedora: " + saved : "Not sent: " + (r.Message.Length > 0 ? r.Message : r.Stdout);
            Send.IsEnabled = !(r.Ok && saved != null);
        };
        CloseButton.Click += (_, _) => Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(OpenReport); buttons.Children.Add(Send); buttons.Children.Add(CloseButton);
        var root = new StackPanel { Margin = new Thickness(16), Spacing = 10 };
        root.Children.Add(head); root.Children.Add(buttons); root.Children.Add(Status);
        Content = root;
    }
}
