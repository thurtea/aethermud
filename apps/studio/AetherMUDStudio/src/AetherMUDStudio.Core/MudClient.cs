using System.Text;

namespace AetherMUDStudio.Core;

/// <summary>1.7.0 client tab: the telnet layer, with no socket in it so it can be checked offline.
/// Feed() takes bytes from the game and returns the decoded text plus any negotiation replies to send.
/// Only ECHO is accepted (the game sends IAC WILL ECHO before a password prompt, driver comm.c:2201, and
/// IAC WONT ECHO after it); every other option is refused. Subnegotiations are skipped. UTF-8 is decoded
/// across reads. Nothing here stores or logs text.</summary>
public sealed class TelnetProtocol
{
    public const byte IAC = 255, DONT = 254, DO = 253, WONT = 252, WILL = 251, SB = 250, GA = 249, SE = 240, ECHO = 1;

    enum St { Data, Iac, Opt, Sb, SbIac }
    St _st = St.Data;
    byte _verb;
    readonly Decoder _utf8 = new UTF8Encoding(false, false).GetDecoder();

    /// <summary>True while the game has asked for no local echo (a password is being typed).</summary>
    public bool EchoOff { get; private set; }

    public sealed record Output(string Text, byte[] Reply, bool EchoChanged);

    public Output Feed(ReadOnlySpan<byte> data)
    {
        var text = new List<byte>(data.Length);
        var reply = new List<byte>();
        var echoChanged = false;
        foreach (var b in data)
        {
            switch (_st)
            {
                case St.Data:
                    if (b == IAC) _st = St.Iac; else text.Add(b);
                    break;
                case St.Iac:
                    if (b == IAC) { text.Add(IAC); _st = St.Data; }
                    else if (b is WILL or WONT or DO or DONT) { _verb = b; _st = St.Opt; }
                    else if (b == SB) _st = St.Sb;
                    else _st = St.Data;                      // GA, NOP and the other one-byte commands
                    break;
                case St.Opt:
                    _st = St.Data;
                    if (b == ECHO && _verb == WILL) { if (!EchoOff) { EchoOff = true; echoChanged = true; reply.AddRange(new[] { IAC, DO, ECHO }); } }
                    else if (b == ECHO && _verb == WONT) { if (EchoOff) { EchoOff = false; echoChanged = true; reply.AddRange(new[] { IAC, DONT, ECHO }); } }
                    else if (_verb == WILL) reply.AddRange(new[] { IAC, DONT, b });
                    else if (_verb == DO) reply.AddRange(new[] { IAC, WONT, b });
                    break;
                case St.Sb:
                    if (b == IAC) _st = St.SbIac;
                    break;
                case St.SbIac:
                    _st = b == SE ? St.Data : St.Sb;
                    break;
            }
        }
        var bytes = text.ToArray();
        var chars = new char[_utf8.GetCharCount(bytes, 0, bytes.Length, false)];
        _utf8.GetChars(bytes, 0, bytes.Length, chars, 0, false);
        return new Output(new string(chars), reply.ToArray(), echoChanged);
    }

    /// <summary>One typed line as bytes for the game: UTF-8, IAC doubled, CR LF at the end.</summary>
    public static byte[] EncodeLine(string line)
    {
        var raw = Encoding.UTF8.GetBytes(line);
        var o = new List<byte>(raw.Length + 2);
        foreach (var b in raw) { o.Add(b); if (b == IAC) o.Add(IAC); }
        o.Add((byte)'\r'); o.Add((byte)'\n');
        return o.ToArray();
    }
}

/// <summary>A piece of one display line: text with a foreground color index (-1 = default; 0-15 = the ANSI
/// colors, 8-15 bright) and bold.</summary>
public sealed record AnsiRun(string Text, int Color, bool Bold);

/// <summary>1.7.0: turns the game's text into display lines. ANSI SGR colors and bold are kept (reset 0, bold 1,
/// normal 22, colors 30-37 and 90-97, default 39); other escape sequences are dropped; CR is ignored; lines longer
/// than the wrap width are wrapped (at the last space when there is one); the oldest lines are dropped beyond the
/// scrollback limit.</summary>
public sealed class ClientScreen
{
    public int WrapColumns { get; }
    public int Scrollback { get; }
    public List<List<AnsiRun>> Lines { get; } = new();
    readonly List<AnsiRun> _partial = new();
    int _partialLen;
    int _color = -1; bool _bold;
    enum Esc { None, Esc, Csi }
    Esc _esc = Esc.None;
    readonly StringBuilder _csi = new();
    readonly StringBuilder _text = new();

    /// <summary>Raised for each line that is complete; the UI appends it.</summary>
    public event Action<List<AnsiRun>>? LineAdded;
    /// <summary>Raised when old lines are dropped (count).</summary>
    public event Action<int>? LinesDropped;

    public ClientScreen(int wrapColumns = 100, int scrollback = 100_000) { WrapColumns = wrapColumns; Scrollback = scrollback; }

    /// <summary>The unfinished last line (a prompt such as "> " or "Password: ").</summary>
    public IReadOnlyList<AnsiRun> Partial { get { FlushText(); return _partial; } }

    public void Write(string s)
    {
        foreach (var c in s)
        {
            switch (_esc)
            {
                case Esc.Esc:
                    if (c == '[') { _esc = Esc.Csi; _csi.Clear(); } else _esc = Esc.None;
                    continue;
                case Esc.Csi:
                    if (c >= '@' && c <= '~') { if (c == 'm') { FlushText(); ApplySgr(_csi.ToString()); } _esc = Esc.None; }
                    else _csi.Append(c);
                    continue;
            }
            if (c == '\x1b') { _esc = Esc.Esc; continue; }
            if (c == '\r') continue;
            if (c == '\n') { EndLine(); continue; }
            if (c < ' ' && c != '\t') continue;
            _text.Append(c == '\t' ? ' ' : c);
            if (_partialLen + _text.Length > WrapColumns) WrapNow();
        }
    }

    /// <summary>A line typed by the player, shown in the display like a MUD client does (never for a masked line).</summary>
    public void Echo(string line)
    {
        FlushText();
        _partial.Add(new AnsiRun(line, 11, false));
        _partialLen += line.Length;
        EndLine();
    }

    void ApplySgr(string p)
    {
        var parts = p.Length == 0 ? new[] { "0" } : p.Split(';');
        foreach (var x in parts)
        {
            if (!int.TryParse(x, out var n)) continue;
            if (n == 0) { _color = -1; _bold = false; }
            else if (n == 1) _bold = true;
            else if (n == 22) _bold = false;
            else if (n >= 30 && n <= 37) _color = n - 30;
            else if (n >= 90 && n <= 97) _color = n - 90 + 8;
            else if (n == 39) _color = -1;
        }
    }

    void FlushText()
    {
        if (_text.Length == 0) return;
        _partial.Add(new AnsiRun(_text.ToString(), _color, _bold));
        _partialLen += _text.Length;
        _text.Clear();
    }

    void WrapNow()
    {
        FlushText();
        // find the last space in the partial line; break there, else break hard at the width
        var full = string.Concat(_partial.Select(r => r.Text));
        var cut = full.LastIndexOf(' ', Math.Min(full.Length - 1, WrapColumns - 1));
        if (cut <= 0) cut = WrapColumns;
        var head = new List<AnsiRun>(); var tail = new List<AnsiRun>();
        var pos = 0;
        foreach (var r in _partial)
        {
            var end = pos + r.Text.Length;
            if (end <= cut) head.Add(r);
            else if (pos >= cut) tail.Add(r);
            else { head.Add(r with { Text = r.Text[..(cut - pos)] }); tail.Add(r with { Text = r.Text[(cut - pos)..] }); }
            pos = end;
        }
        if (tail.Count > 0 && tail[0].Text.StartsWith(' ')) tail[0] = tail[0] with { Text = tail[0].Text[1..] };
        _partial.Clear(); _partialLen = 0;
        Push(head);
        foreach (var r in tail) if (r.Text.Length > 0) { _partial.Add(r); _partialLen += r.Text.Length; }
    }

    void EndLine()
    {
        FlushText();
        var line = new List<AnsiRun>(_partial);
        _partial.Clear(); _partialLen = 0;
        Push(line);
    }

    void Push(List<AnsiRun> line)
    {
        Lines.Add(line);
        LineAdded?.Invoke(line);
        if (Lines.Count > Scrollback)
        {
            var drop = Lines.Count - Scrollback;
            Lines.RemoveRange(0, drop);
            LinesDropped?.Invoke(drop);
        }
    }
}

/// <summary>1.7.0: the client tab's saved settings (no credentials): the game host and port.</summary>
public sealed class ClientSettings
{
    public string Host { get; set; } = "";
    public int Port { get; set; } = 1122;
    /// <summary>1.8.0: the Client tab's font, one of Fonts (monospace only, so the game's columns line up).</summary>
    public string FontName { get; set; } = DefaultFont;
    /// <summary>1.8.0: font size in points, MinSize to MaxSize; the line height scales with it (LineHeight).</summary>
    public int FontSize { get; set; } = DefaultSize;

    public const string DefaultFont = "Courier New";
    public const int DefaultSize = 13, MinSize = 8, MaxSize = 32;
    public static readonly string[] Fonts = { "Courier New", "Consolas", "Cascadia Mono", "Lucida Console", "DejaVu Sans Mono" };
    /// <summary>Row height for a size: 15 px at 13 (the 1.7.1 Mudlet-like spacing), scaled in proportion.</summary>
    public static int LineHeight(int size) => (int)Math.Round(Math.Clamp(size, MinSize, MaxSize) * 15.0 / 13.0);

    /// <summary>An unknown font becomes the default; a size outside the range is clamped.</summary>
    public ClientSettings Normalize()
    {
        if (Array.IndexOf(Fonts, FontName) < 0) FontName = DefaultFont;
        FontSize = Math.Clamp(FontSize, MinSize, MaxSize);
        return this;
    }

    public static ClientSettings Load(string path)
    {
        try { return (System.Text.Json.JsonSerializer.Deserialize<ClientSettings>(File.ReadAllText(path)) ?? new()).Normalize(); }
        catch { return new(); }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(this));
    }
}
