using Avalonia.Media;

namespace AetherMUDStudio.Desktop;

/// <summary>Colors drawn by Studio's own code on top of the Fluent dark theme (0.3.0).
/// Status colors are chosen to stay readable (contrast of at least 4.5:1) on the dark
/// window background; standard controls take their colors from the theme.</summary>
static class Palette
{
    static IBrush B(string hex) => new SolidColorBrush(Color.Parse(hex));
    public static readonly IBrush Window = B("#1E1E1E");
    public static readonly IBrush Text = B("#E6E6E6");
    public static readonly IBrush Muted = B("#A0A0A0");
    public static readonly IBrush Divider = B("#3C3C3C");
    public static readonly IBrush Ok = B("#6FCF6F");
    public static readonly IBrush Error = B("#FF6B6B");
    public static readonly IBrush Warn = B("#FFB347");
    public static readonly IBrush Info = B("#7DB8F0");
    // Area Editor
    public static readonly IBrush Canvas = B("#181818");
    public static readonly IBrush EmptyCell = B("#4A4A4A");
    public static readonly IBrush Room = B("#2D2D30");
    public static readonly IBrush RoomNew = B("#1F3A24");
    public static readonly IBrush RoomStaged = B("#3D3A1E");
    public static readonly IBrush RoomReadOnly = B("#3A3A3A");
    public static readonly IBrush RoomBorder = B("#8A8A8A");
    public static readonly IBrush Selected = B("#5B9BFF");
    public static readonly IBrush Link = B("#B0B0B0");
}
