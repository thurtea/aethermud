using AetherMUDStudio.Core;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;

namespace AetherMUDStudio.Desktop;

public sealed class App : Application
{
    public override void Initialize()
    {
        // Dark by default (0.3.0), whatever the Windows theme is.
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        Styles.Add(new Avalonia.Markup.Xaml.Styling.StyleInclude(new Uri("avares://AetherMUDStudio.Desktop/"))
            { Source = new Uri("avares://AvaloniaEdit/Themes/Fluent/AvaloniaEdit.xaml") });   // 2.0.0 editor
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // 1.6.3: an exception on the UI thread is written to a crash file first; Avalonia's behavior is unchanged.
        Avalonia.Threading.Dispatcher.UIThread.UnhandledException += (_, e) => StudioLog.WriteCrash(e.Exception, "UI thread exception");
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d)
        {
            var w = new MainWindow();
            d.MainWindow = w;
            var a = d.Args ?? Array.Empty<string>();
            w.SelfTesting = a.Any(x => x.StartsWith("--selftest"));      // self-tests connect only where they say so
            // --selftest-shell <png folder> <transcript file>: offline application shell check (0.7.0). No SSH.
            var sh = Array.IndexOf(a, "--selftest-shell");
            if (sh >= 0 && a.Length >= sh + 3)
                w.Opened += async (_, _) =>
                {
                    var dir = a[sh + 1];
                    Directory.CreateDirectory(dir);
                    var t = await w.SelfTestShell(async name =>
                    {
                        await Task.Delay(300);
                        var size = new Avalonia.PixelSize(Math.Max(1, (int)w.Bounds.Width), Math.Max(1, (int)w.Bounds.Height));
                        using var bmp = new Avalonia.Media.Imaging.RenderTargetBitmap(size);
                        bmp.Render(w);
                        bmp.Save(Path.Combine(dir, name + ".png"));
                    });
                    await File.WriteAllTextAsync(a[sh + 2], t + "\nclosing the window normally (Close)\n");
                    w.Close();
                };
            var i = Array.IndexOf(a, "--selftest");
            // --selftest <host> <transcript file> <cancel after seconds, 0 = run to the end> <screenshot command>
            if (sh < 0 && i >= 0 && a.Length >= i + 5)
                w.Opened += async (_, _) =>
                {
                    await w.SelfTest(a[i + 1], a[i + 2], int.Parse(a[i + 3]), async name =>
                    {
                        await Task.Delay(800);
                        try { System.Diagnostics.Process.Start(a[i + 4], name)?.WaitForExit(15000); } catch { }
                    });
                    d.Shutdown();
                };
        }
        base.OnFrameworkInitializationCompleted();
    }
}

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // 1.6.3: crash files and a session log (Core/StudioLog.cs), set up before anything else can fail.
        var appDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "AetherMUDStudio");
        StudioLog.Init(appDir, MainWindow.StudioVersion);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) StudioLog.WriteCrash(ex, e.IsTerminating ? "unhandled exception (process ending)" : "unhandled exception");
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            StudioLog.WriteCrash(e.Exception, "unobserved background task exception");
            e.SetObserved();
        };
        var b = AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont();
        // AETHERMUD_STUDIO_LOG=1: Avalonia warnings (layout/render problems) to stderr, for diagnosis.
        if (Environment.GetEnvironmentVariable("AETHERMUD_STUDIO_LOG") == "1")
        {
            System.Diagnostics.Trace.Listeners.Add(new System.Diagnostics.TextWriterTraceListener(Console.Error));
            System.Diagnostics.Trace.AutoFlush = true;
            b = b.LogToTrace(Avalonia.Logging.LogEventLevel.Warning);
        }
        else b = b.LogToTrace();
        b.StartWithClassicDesktopLifetime(args);
        StudioLog.CleanExit();
    }
}
