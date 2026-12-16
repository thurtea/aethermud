using System.Text.Json;

namespace AetherMUDStudio.Core;

/// <summary>Studio 1.0.0 shell pages: Tasks (always opened first), Area Editor, Advanced.</summary>
public enum Section { Ready, Area, Advanced, Client, Staff, Files, Help, Editor }

/// <summary>Pane sizes and the window bounds, kept in layout.json (never touches connection.json or the
/// test state). Studio always opens on Tasks.</summary>
public sealed class LayoutSettings
{
    public const double DefTestsLeft = 380, DefReviewLeft = 460, DefAreaSide = 400;
    public double TestsLeftWidth { get; set; } = DefTestsLeft;
    public double ReviewLeftWidth { get; set; } = DefReviewLeft;
    public double AreaSideWidth { get; set; } = DefAreaSide;
    public SavedWindow? Window { get; set; }
    /// <summary>1.3.1: last Area Editor draft, preselected on the start page (an area id or "").</summary>
    public string LastDraft { get; set; } = "";
    public int LayoutVersion { get; set; }
    public const int CurrentLayoutVersion = 3;

    static double Pane(double v, double def, double min, double max) => double.IsFinite(v) && v >= min && v <= max ? v : def;

    /// <summary>Replaces impossible values (hand edits, older files) with defaults.</summary>
    public LayoutSettings Sanitized()
    {
        TestsLeftWidth = Pane(TestsLeftWidth, DefTestsLeft, 200, 1200);
        ReviewLeftWidth = Pane(ReviewLeftWidth, DefReviewLeft, 200, 1200);
        AreaSideWidth = Pane(AreaSideWidth, DefAreaSide, 200, 1200);
        if (LastDraft == null || !SandboxRules.ValidArea(LastDraft)) LastDraft = "";
        LayoutVersion = CurrentLayoutVersion;
        return this;
    }
}

public sealed class LayoutStore
{
    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };
    public string FilePath { get; }
    public LayoutStore(string file) { FilePath = file; }

    public LayoutSettings Load()
    {
        try { return (JsonSerializer.Deserialize<LayoutSettings>(File.ReadAllText(FilePath)) ?? new()).Sanitized(); }
        catch { return new() { LayoutVersion = LayoutSettings.CurrentLayoutVersion }; }
    }

    public void Save(LayoutSettings s)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(s, Opt));
        File.Move(tmp, FilePath, overwrite: true);
    }

}

/// <summary>Saved normal (not maximized) window bounds. X and Y are physical pixels of the virtual
/// desktop; Width and Height are device-independent units; Scaling is the monitor scaling when saved.</summary>
public sealed class SavedWindow
{
    public int X { get; set; }
    public int Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public double Scaling { get; set; } = 1;
    public bool Maximized { get; set; }
}

public readonly record struct PxRect(int X, int Y, int W, int H)
{
    public int Right => X + W;
    public int Bottom => Y + H;
    public long Overlap(PxRect o)
    {
        long w = Math.Min(Right, o.Right) - Math.Max(X, o.X), h = Math.Min(Bottom, o.Bottom) - Math.Max(Y, o.Y);
        return w > 0 && h > 0 ? w * h : 0;
    }
}

/// <summary>A monitor as the platform reports it: working area (without the taskbar) in physical pixels.</summary>
public sealed record MonitorInfo(PxRect WorkArea, double Scaling, bool Primary);

/// <summary>Where and how big to open the window. MinWidth/MinHeight shrink on small displays so the
/// window always fits; Note says what was corrected (for the log and the checks).</summary>
public sealed record Placement(int X, int Y, double Width, double Height, bool Maximized, double MinWidth, double MinHeight, int Monitor, string Note);

public static class WindowPlacement
{
    public const double DefaultWidth = 1250, DefaultHeight = 820, MinWidth = 900, MinHeight = 600;
    /// <summary>At least this much of the saved window (physical pixels) must be on a monitor to count as visible.</summary>
    public const int VisibleW = 160, VisibleH = 60;

    static bool Finite(double v) => double.IsFinite(v);
    static double SafeScale(double s) => Finite(s) && s >= 0.5 && s <= 8 ? s : 1;

    public static Placement Restore(SavedWindow? saved, IReadOnlyList<MonitorInfo> monitors)
    {
        var mons = monitors.Where(m => m.WorkArea.W > 0 && m.WorkArea.H > 0).ToList();
        if (mons.Count == 0)
            return new(0, 0, DefaultWidth, DefaultHeight, saved?.Maximized ?? false, MinWidth, MinHeight, -1, "no monitor reported: platform default position");
        var primary = mons.FindIndex(m => m.Primary); if (primary < 0) primary = 0;

        var notes = new List<string>();
        bool valid = saved != null && Finite(saved.Width) && Finite(saved.Height) && saved.Width > 0 && saved.Height > 0;
        if (saved != null && !valid) notes.Add("saved size invalid: default size");
        double w = valid ? saved!.Width : DefaultWidth, h = valid ? saved!.Height : DefaultHeight;
        double sScale = SafeScale(saved?.Scaling ?? 1);

        int target = primary; bool center = !valid;
        if (valid)
        {
            var r = new PxRect(saved!.X, saved.Y, (int)Math.Round(w * sScale), (int)Math.Round(h * sScale));
            var best = -1; long bestArea = 0;
            for (int i = 0; i < mons.Count; i++) { var a = r.Overlap(mons[i].WorkArea); if (a > bestArea) { bestArea = a; best = i; } }
            var ok = best >= 0 && VisibleOn(r, mons[best].WorkArea);
            if (ok) target = best;
            else { center = true; notes.Add("saved position off-screen: centered on the primary monitor"); }
        }

        var m = mons[target];
        var scale = SafeScale(m.Scaling);
        double maxW = m.WorkArea.W / scale, maxH = m.WorkArea.H / scale;
        double minW = Math.Min(MinWidth, maxW), minH = Math.Min(MinHeight, maxH);
        if (minW < MinWidth || minH < MinHeight) notes.Add("small display: minimum size reduced to fit");
        var cw = Math.Clamp(w, minW, maxW); var ch = Math.Clamp(h, minH, maxH);
        if (Math.Abs(cw - w) > 0.5 || Math.Abs(ch - h) > 0.5) notes.Add($"size clamped from {w:0}x{h:0} to {cw:0}x{ch:0}");
        int pw = (int)Math.Round(cw * scale), ph = (int)Math.Round(ch * scale);
        pw = Math.Min(pw, m.WorkArea.W); ph = Math.Min(ph, m.WorkArea.H);

        int x, y;
        if (center) { x = m.WorkArea.X + (m.WorkArea.W - pw) / 2; y = m.WorkArea.Y + (m.WorkArea.H - ph) / 2; }
        else
        {
            x = Math.Clamp(saved!.X, m.WorkArea.X, m.WorkArea.Right - pw);
            y = Math.Clamp(saved.Y, m.WorkArea.Y, m.WorkArea.Bottom - ph);
            if (x != saved.X || y != saved.Y) notes.Add("position moved fully onto the monitor");
        }
        return new(x, y, cw, ch, saved?.Maximized ?? false, minW, minH, target, notes.Count == 0 ? "restored as saved" : string.Join("; ", notes));
    }

    static bool VisibleOn(PxRect r, PxRect wa)
    {
        int w = Math.Min(r.Right, wa.Right) - Math.Max(r.X, wa.X), h = Math.Min(r.Bottom, wa.Bottom) - Math.Max(r.Y, wa.Y);
        // A sliver at an edge does not count; a mostly visible window stays on its monitor and is clamped.
        return w >= Math.Min(VisibleW, r.W) && h >= Math.Min(VisibleH, r.H);
    }

    /// <summary>True when a window (physical position, DIP size) lies fully inside some monitor's working area.</summary>
    public static bool FitsOnAny(int x, int y, double w, double h, IReadOnlyList<MonitorInfo> monitors) =>
        monitors.Select((m, i) => (m, i)).Any(t => Inside(new Placement(x, y, w, h, false, 0, 0, t.i, ""), monitors));

    /// <summary>True when the placement lies fully inside its monitor's working area (checks only).</summary>
    public static bool Inside(Placement p, IReadOnlyList<MonitorInfo> monitors)
    {
        var mons = monitors.Where(m => m.WorkArea.W > 0 && m.WorkArea.H > 0).ToList();
        if (p.Monitor < 0 || p.Monitor >= mons.Count) return false;
        var m = mons[p.Monitor]; var s = SafeScale(m.Scaling);
        int pw = (int)Math.Round(p.Width * s), ph = (int)Math.Round(p.Height * s);
        return p.X >= m.WorkArea.X && p.Y >= m.WorkArea.Y && p.X + Math.Min(pw, m.WorkArea.W) <= m.WorkArea.Right && p.Y + Math.Min(ph, m.WorkArea.H) <= m.WorkArea.Bottom
               && p.Width >= p.MinWidth && p.Height >= p.MinHeight;
    }
}
