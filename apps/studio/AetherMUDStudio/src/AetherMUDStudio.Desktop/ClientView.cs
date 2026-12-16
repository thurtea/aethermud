using System.Collections.ObjectModel;
using System.Net.Sockets;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AetherMUDStudio.Core;

namespace AetherMUDStudio.Desktop;

/// <summary>1.7.0 Client tab: a plain MUD client (UTF-8 telnet, like Mudlet) to the game's own port.
/// The player types everything, the password included, on the one input line, into the game's own prompts.
/// When the game turns echo off (IAC WILL ECHO before a password prompt) the input line masks what is typed, and
/// that line is not shown, not kept in the input history and not logged anywhere. Studio stores no credentials;
/// client.json keeps only the host and port. The session log records connect and disconnect only, never text.
/// Display: Courier New 13, lines wrapped at 100 columns, 100000 lines of scrollback. 1.7.1: Mudlet-like layout
/// (black, no line gaps, the prompt in the text flow, typed commands echoed after the prompt).</summary>
public sealed class ClientView : UserControl
{
    public const int WrapColumns = 100, ScrollbackLines = 100_000;
    // 1.8.0: font and size come from client.json (ClientSettings.FontName and FontSize, chosen on this tab).
    FontFamily _mono = new("Courier New,Consolas,monospace");
    int _size = ClientSettings.DefaultSize;
    static FontFamily FamilyOf(string name) => new($"{name},Consolas,Courier New,monospace");
    static readonly IBrush DefaultFg = new SolidColorBrush(Color.Parse("#C0C0C0"));   // 1.7.1: Mudlet-like light grey on black
    static readonly IBrush Black = new SolidColorBrush(Color.Parse("#000000"));
    static readonly IBrush[] Ansi = new[]
    {
        "#4D4D4D", "#CD3131", "#0DBC79", "#E5E510", "#2472C8", "#BC3FBC", "#11A8CD", "#E5E5E5",
        "#808080", "#F14C4C", "#23D18B", "#F5F543", "#3B8EEA", "#D670D6", "#29B8DB", "#FFFFFF",
    }.Select(c => (IBrush)new SolidColorBrush(Color.Parse(c))).ToArray();

    readonly MainWindow _owner;
    readonly string _settingsPath;
    readonly ClientSettings _settings;
    readonly ObservableCollection<List<AnsiRun>> _lines = new();
    readonly List<string> _history = new();
    int _historyPos = -1;
    TelnetProtocol _telnet = new();
    ClientScreen _screen = null!;
    TcpClient? _tcp;
    NetworkStream? _stream;
    CancellationTokenSource? _cts;

    public readonly TextBox HostBox = new() { Width = 220, Watermark = "game host (Fedora name or IP)" };
    public readonly TextBox PortBox = new() { Width = 70 };
    public readonly Button ConnectButton = new() { Content = "Connect" };
    public readonly Button DisconnectButton = new() { Content = "Disconnect", IsEnabled = false };
    /// <summary>1.8.4: hides a revealed game address again (leaving the tab). Set by MainWindow.MaskedHost.</summary>
    public Action HideAddress { get; private set; } = () => { };
    /// <summary>1.8.4: the Show address / Hide address button beside the game host (self-test).</summary>
    public Button? RevealButton { get; private set; }
    public readonly TextBlock StatusLine = new() { VerticalAlignment = VerticalAlignment.Center, Foreground = Palette.Muted };
    // 1.7.1: a plain line list like Mudlet: no item padding, no selection or hover band, no gap between lines.
    // The unfinished last line (a prompt such as "What name do you wish? ") is shown as the last line of the display.
    public readonly ItemsControl Display = new();
    readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
    bool _hasPartial;
    public readonly TextBox Input = new() { AcceptsReturn = false };
    public readonly ComboBox FontBox = new() { Width = 170, ItemsSource = ClientSettings.Fonts };
    public readonly ComboBox SizeBox = new() { Width = 70, ItemsSource = Enumerable.Range(ClientSettings.MinSize, ClientSettings.MaxSize - ClientSettings.MinSize + 1).ToArray() };
    public string FontName => _settings.FontName;
    public int FontSizeSetting => _size;
    public int RowHeight => ClientSettings.LineHeight(_size);
    public IReadOnlyList<string> History => _history;
    public bool Masked => _telnet.EchoOff;
    public IReadOnlyList<List<AnsiRun>> Lines => _lines;
    /// <summary>The self-test replaces the socket write; production writes to the stream.</summary>
    public Func<byte[], Task>? SendOverride { get; set; }
    bool _testConnected;
    /// <summary>Self-test only: treat the client as connected without a socket.</summary>
    public bool TestConnected { get => _testConnected; set { _testConnected = value; ConnectionChanged?.Invoke(); } }
    /// <summary>True while the Client tab has a game connection. The self-test sets TestConnected.</summary>
    public bool IsConnected => _tcp != null || _testConnected;
    /// <summary>Connect and disconnect. Never carries session text.</summary>
    public event Action? ConnectionChanged;
    /// <summary>Plain text from the game, in memory only. Not written to a log or a settings file.</summary>
    public event Action<string>? GameText;

    public ClientView(MainWindow owner, string appDir)
    {
        _owner = owner;
        _settingsPath = Path.Combine(appDir, "client.json");
        _settings = ClientSettings.Load(_settingsPath);
        HostBox.Text = _settings.Host.Length > 0 ? _settings.Host : owner.ProfileHost;
        PortBox.Text = _settings.Port.ToString();
        NewScreen();

        Display.ItemsSource = _lines;
        Display.ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel());
        ApplyFont(_settings.FontName, _settings.FontSize, save: false);
        FontBox.SelectedItem = _settings.FontName; SizeBox.SelectedItem = _settings.FontSize;
        FontBox.SelectionChanged += (_, _) => { if (FontBox.SelectedItem is string f) ApplyFont(f, _size, save: true); };
        SizeBox.SelectionChanged += (_, _) => { if (SizeBox.SelectedItem is int s) ApplyFont(_settings.FontName, s, save: true); };
        Display.Padding = new Thickness(4, 2);
        _scroll.Content = Display;
        _scroll.Background = Black;
        ConnectButton.Click += async (_, _) => await Connect();
        DisconnectButton.Click += (_, _) => Disconnect("Disconnected.");
        Input.AddHandler(InputElement.KeyDownEvent, async (object? _, KeyEventArgs e) => await OnKey(e), Avalonia.Interactivity.RoutingStrategies.Tunnel);

        var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(10, 8) };
        top.Children.Add(new TextBlock { Text = "Game", VerticalAlignment = VerticalAlignment.Center });
        var hostField = MainWindow.MaskedHost(HostBox, out var hideAddress);   // 1.8.4: an IP is masked, a host name is shown
        HideAddress = hideAddress;
        RevealButton = ((Panel)hostField).Children.OfType<Button>().FirstOrDefault();
        top.Children.Add(hostField);
        top.Children.Add(new TextBlock { Text = "Port", VerticalAlignment = VerticalAlignment.Center });
        top.Children.Add(PortBox); top.Children.Add(ConnectButton); top.Children.Add(DisconnectButton);
        top.Children.Add(new TextBlock { Text = "Font", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) });
        top.Children.Add(FontBox);
        top.Children.Add(new TextBlock { Text = "Size", VerticalAlignment = VerticalAlignment.Center });
        top.Children.Add(SizeBox); top.Children.Add(StatusLine);
        var bottom = new DockPanel { Margin = new Thickness(10, 4, 10, 10) };
        Input.Background = Black;
        bottom.Children.Add(Input);
        var root = new DockPanel();
        DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
        DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);
        root.Children.Add(_scroll);
        Content = root;
        StatusLine.Text = "Not connected. Plain telnet, like Mudlet: use it on your own network.";
    }

    void NewScreen()
    {
        _screen = new ClientScreen(WrapColumns, ScrollbackLines);
        _hasPartial = false;
        _screen.LineAdded += l =>
        {
            if (_hasPartial && _lines.Count > 0) { _lines[^1] = l; _hasPartial = false; }   // the prompt line completed
            else _lines.Add(l);
            ScrollToEnd();
        };
        _screen.LinesDropped += n => { for (var i = 0; i < n && _lines.Count > 0; i++) _lines.RemoveAt(0); };
    }

    /// <summary>1.8.0: puts a command into the input line for the player to check and send with Enter. Nothing is sent.</summary>
    public void PutInInput(string command)
    {
        Input.Text = command.Replace("\r", "").Replace("\n", " ");
        Input.CaretIndex = Input.Text.Length;
        Input.Focus();
    }

    /// <summary>1.8.0: sets the display and input font and size, redraws every line with the new row height
    /// (ClientSettings.LineHeight) and, when chosen by the owner, saves them in client.json.</summary>
    public void ApplyFont(string name, int size, bool save)
    {
        _settings.FontName = name; _settings.FontSize = size; _settings.Normalize();
        _size = _settings.FontSize; _mono = FamilyOf(_settings.FontName);
        Input.FontFamily = _mono; Input.FontSize = _size;
        Display.ItemTemplate = new FuncDataTemplate<List<AnsiRun>>((line, _) => LineBlock(line), true);
        Display.ItemsSource = null; Display.ItemsSource = _lines;          // rebuild the rows with the new template
        if (save) { try { _settings.Save(_settingsPath); } catch { } }
    }

    TextBlock LineBlock(List<AnsiRun> line)
    {
        var tb = new TextBlock { FontFamily = _mono, FontSize = _size, TextWrapping = TextWrapping.NoWrap, Foreground = DefaultFg,
                                 Margin = new Thickness(0), Padding = new Thickness(0), LineHeight = ClientSettings.LineHeight(_size) };
        tb.Inlines ??= new InlineCollection();
        foreach (var r in line)
        {
            var c = r.Color < 0 ? (r.Bold ? -2 : -1) : (r.Bold && r.Color < 8 ? r.Color + 8 : r.Color);
            tb.Inlines.Add(new Run(r.Text)
            {
                Foreground = c >= 0 ? Ansi[c] : c == -2 ? Brushes.White : DefaultFg,
                FontWeight = r.Bold ? FontWeight.Bold : FontWeight.Normal,
            });
        }
        if (line.Count == 0) tb.Text = " ";
        return tb;
    }

    void ScrollToEnd()
    {
        Dispatcher.UIThread.Post(() => _scroll.ScrollToEnd(), DispatcherPriority.Background);
    }

    void ShowPartial()
    {
        var p = _screen.Partial.ToList();
        if (p.Count > 0)
        {
            if (_hasPartial && _lines.Count > 0) _lines[^1] = p; else { _lines.Add(p); _hasPartial = true; }
            ScrollToEnd();
        }
        else if (_hasPartial && _lines.Count > 0) { _lines.RemoveAt(_lines.Count - 1); _hasPartial = false; }
    }

    /// <summary>Text from the game (production: the read loop; self-test: direct).</summary>
    public async Task Receive(byte[] data, int count)
    {
        var o = _telnet.Feed(data.AsSpan(0, count));
        if (o.Reply.Length > 0) await Send(o.Reply);
        if (o.Text.Length > 0) { _screen.Write(o.Text); ShowPartial(); GameText?.Invoke(o.Text); }
        if (o.EchoChanged) ApplyMask();
    }

    void ApplyMask()
    {
        Input.PasswordChar = _telnet.EchoOff ? '*' : default;
        Input.RevealPassword = false;
        Input.Watermark = _telnet.EchoOff ? "hidden input (the game asked for no echo)" : "";
    }

    async Task OnKey(KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            var line = Input.Text ?? "";
            Input.Text = "";
            if (_telnet.EchoOff)
            {
                await Send(TelnetProtocol.EncodeLine(line));              // never shown, kept or logged
                return;
            }
            _screen.Echo(line); ShowPartial();
            if (line.Length > 0 && (_history.Count == 0 || _history[^1] != line)) { _history.Add(line); if (_history.Count > 500) _history.RemoveAt(0); }
            _historyPos = -1;
            await Send(TelnetProtocol.EncodeLine(line));
        }
        else if ((e.Key == Key.Up || e.Key == Key.Down) && !_telnet.EchoOff && _history.Count > 0)
        {
            e.Handled = true;
            _historyPos = e.Key == Key.Up ? (_historyPos < 0 ? _history.Count - 1 : Math.Max(0, _historyPos - 1))
                                          : (_historyPos < 0 ? -1 : _historyPos + 1);
            if (_historyPos >= _history.Count) _historyPos = -1;
            Input.Text = _historyPos < 0 ? "" : _history[_historyPos];
            Input.CaretIndex = Input.Text.Length;
        }
    }

    /// <summary>The self-test sends a typed line through the same path as the Enter key.</summary>
    public Task TypeLine(string line) { Input.Text = line; return OnKey(new KeyEventArgs { Key = Key.Enter }); }

    /// <summary>Sends one line to the connected game. The text is not written to a log or a settings file.</summary>
    public async Task SendGameLine(string line)
    {
        if (!IsConnected && SendOverride == null) return;
        if (!_telnet.EchoOff) { _screen.Echo(line); ShowPartial(); }
        await Send(TelnetProtocol.EncodeLine(line));
    }

    async Task Send(byte[] bytes)
    {
        if (SendOverride != null) { await SendOverride(bytes); return; }
        var s = _stream;
        if (s == null) return;
        try { await s.WriteAsync(bytes); await s.FlushAsync(); }
        catch (Exception e) { Disconnect("Connection lost: " + e.GetType().Name); }
    }

    async Task Connect()
    {
        var host = (HostBox.Text ?? "").Trim();
        if (host.Length == 0 || !int.TryParse(PortBox.Text, out var port) || port < 1 || port > 65535)
        {
            StatusLine.Text = "Enter the game host and a port (1122)."; return;
        }
        _settings.Host = host; _settings.Port = port;
        try { _settings.Save(_settingsPath); } catch { }
        Disconnect(null);
        _telnet = new TelnetProtocol(); ApplyMask();
        StatusLine.Text = "Connecting...";
        ConnectButton.IsEnabled = false;
        var tcp = new TcpClient();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await tcp.ConnectAsync(host, port, timeout.Token);
        }
        catch (Exception e)
        {
            tcp.Dispose();
            ConnectButton.IsEnabled = true;
            // 1.8.4: the error text never carries the address (the configured host when it is one, or any IP in it)
            StatusLine.Text = "Could not connect: " + (e is OperationCanceledException ? "no answer within 10 s" : EndpointPrivacy.ScrubConnectionText(e.Message, host));
            StudioLog.Info("client: connect failed (" + e.GetType().Name + ")");
            return;
        }
        _tcp = tcp; _stream = tcp.GetStream(); _cts = new CancellationTokenSource();
        DisconnectButton.IsEnabled = true;
        StatusLine.Text = "Connected.";
        StudioLog.Info("client: connected");
        ConnectionChanged?.Invoke();
        Input.Focus();
        _ = ReadLoop(_stream, _cts.Token);
    }

    async Task ReadLoop(NetworkStream s, CancellationToken ct)
    {
        var buf = new byte[8192];
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var n = await s.ReadAsync(buf, ct);
                if (n <= 0) break;
                var copy = buf[..n];
                await Dispatcher.UIThread.InvokeAsync(() => Receive(copy, copy.Length));
            }
            await Dispatcher.UIThread.InvokeAsync(() => Disconnect("The game closed the connection."));
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { await Dispatcher.UIThread.InvokeAsync(() => Disconnect("Connection lost: " + e.GetType().Name)); }
    }

    void Disconnect(string? why)
    {
        var had = _tcp != null;
        try { _cts?.Cancel(); } catch { }
        try { _stream?.Dispose(); } catch { }
        try { _tcp?.Dispose(); } catch { }
        _cts = null; _stream = null; _tcp = null;
        _telnet = new TelnetProtocol(); ApplyMask();
        ConnectButton.IsEnabled = true; DisconnectButton.IsEnabled = false;
        if (why != null) StatusLine.Text = why;
        if (had) StudioLog.Info("client: disconnected");
        ConnectionChanged?.Invoke();
    }
}
