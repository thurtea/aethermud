using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AetherMUDStudio.Core;

namespace AetherMUDStudio.Desktop;

/// <summary>Studio 1.8.6: staff login lives on this tab. Logged out, a card asks for the character and the
/// one-time code. Logged in, that card collapses to one line and the rank's own forms stay below it.
/// The tab is named after the rank the GAME returned. It shows only the operations the server listed,
/// sends them through staff.sh (the server re-checks rank and path on every request), and puts each
/// in-game command into the Client tab's input line WITHOUT sending it.
/// No remote eval, no wizard password, no second window. The one-time code stays in memory.</summary>
public sealed class StaffView : UserControl
{
    readonly MainWindow _owner;
    public readonly TextBlock Header = new() { FontSize = 20, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    public const string InstructionText = "In the Client tab, type studio login.";
    public const string NotInstalledText = "Staff login is not installed on this game yet, so studio login does nothing. Ask the owner to run scripts/apply-studiostaff-20261126.sh.";
    public readonly TextBox NameBox = new() { Watermark = "character", Width = 220 };
    public readonly TextBox CodeBox = new() { Watermark = "XXXXX-XXXXX", Width = 220 };
    public readonly Button LoginButton = new() { Content = "Log in" };
    public readonly Button GetCodeButton = new() { Content = "Get code", IsEnabled = false };
    public readonly Button LogoutButton = new() { Content = "Log out" };
    public readonly TextBlock InstructionBlock = new() { Text = InstructionText, TextWrapping = TextWrapping.Wrap };
    public readonly Border LoginCard;
    public readonly StackPanel SessionBar;
    public bool? GameHasLogin { get; private set; }
    string _codeWait = "";
    bool _awaitingCode;
    // Names the 1.6 self-test already used for the login window, now this tab.
    public TextBlock RankText => Header;
    public Border GrantPanel => Requests;
    public Border DomainPanel => DomainReset;
    public TextBlock StatusText => Status;
    public Button ListButton => ListPending;
    public Button ApproveButton => Approve;
    public TextBox RequestIdBox => RequestId;
    readonly TextBlock _note = new() { TextWrapping = TextWrapping.Wrap, Foreground = Palette.Muted, FontSize = 12,
        Text = "The game decides what this character may do, and checks again when a request is applied. Studio only shows what the game returned." };
    public readonly TextBlock Status = new() { TextWrapping = TextWrapping.Wrap, Foreground = Palette.Info };

    // requests (skill.grant, language.grant, occ.assign)
    public readonly Border Requests;
    readonly StackPanel _requestsBody = Body("Requests for a character");
    readonly TextBox _target = new() { Watermark = "character", Width = 220 };
    readonly TextBox _skill = new() { Watermark = "skill, e.g. swimming", Width = 220 };
    readonly TextBox _language = new() { Watermark = "language, e.g. American", Width = 220 };
    readonly TextBox _occ = new() { Watermark = "OCC, e.g. wilderness scout", Width = 220 };
    readonly TextBox _pct = new() { Watermark = "1-98", Width = 90 };
    public readonly Button GrantSkill = new() { Content = "Request skill grant" };
    public readonly Button GrantLanguage = new() { Content = "Request language grant" };
    public readonly Button AssignOcc = new() { Content = "Request OCC" };

    // domain reset
    public readonly Border DomainReset;
    readonly StackPanel _domainBody = Body("Domain reset");
    public readonly ComboBox DomainBox = new() { Width = 220 };
    readonly TextBox _domainText = new() { Watermark = "domain directory name, e.g. Praxis", Width = 220 };
    public readonly Button ResetDomain = new() { Content = "Request domain reset" };

    // admin review
    public readonly Border Review;
    readonly StackPanel _reviewBody = Body("Review requests (admin)");
    public readonly Button ListPending = new() { Content = "List pending" };
    public readonly TextBox Pending = new() { IsReadOnly = true, AcceptsReturn = true, FontFamily = new FontFamily("Consolas,Cascadia Mono,DejaVu Sans Mono,monospace"), FontSize = 12, MinHeight = 60 };
    public readonly TextBox RequestId = new() { Watermark = "request id", Width = 220 };
    public readonly Button Approve = new() { Content = "Approve" }, Reject = new() { Content = "Reject" };
    public readonly Button ViewFile = new() { Content = "View file change" };   // 2.0.0: diff of a file.write request

    // areas (admin, coding: they hold the staff of creation)
    public readonly Border Areas;
    readonly StackPanel _areasBody = Body("Areas");
    public readonly Button OpenAreaEditor = new() { Content = "Open the Area Editor" };

    // 1.8.5: per-rank command reference (read only, from the server: staff.sh commands)
    public readonly Border MyCommands;
    readonly StackPanel _myCommandsBody = Body("My commands");
    public readonly Button ShowCommands = new() { Content = "Show my commands" };
    public readonly TextBox CommandList = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas,Cascadia Mono,DejaVu Sans Mono,monospace"), FontSize = 12, MinHeight = 60, MaxHeight = 360 };

    // test in game through the Client tab
    public readonly Border InGame;
    readonly StackPanel _inGameBody = Body("Test it in the game");
    public readonly TextBox Command = new() { IsReadOnly = true, Width = 360, FontFamily = new FontFamily("Consolas,Cascadia Mono,DejaVu Sans Mono,monospace") };
    public readonly Button PutInClient = new() { Content = "Put in Client input", IsEnabled = false };

    public StaffView(MainWindow owner)
    {
        _owner = owner;
        Requests = Box(_requestsBody); DomainReset = Box(_domainBody); Review = Box(_reviewBody); Areas = Box(_areasBody); InGame = Box(_inGameBody); MyCommands = Box(_myCommandsBody);
        _requestsBody.Children.Add(Text("An admin reviews the request first. The character then uses the command in the game."));
        _requestsBody.Children.Add(Row(Label("Character"), _target));
        _requestsBody.Children.Add(Row(Label("Skill"), _skill, Label("Percent"), _pct));
        _requestsBody.Children.Add(Row(Label("Language"), _language));
        _requestsBody.Children.Add(Row(Label("OCC"), _occ));
        _requestsBody.Children.Add(Row(GrantSkill, GrantLanguage, AssignOcc));
        _domainBody.Children.Add(Text("Only a domain this character is allowed to change."));
        _domainBody.Children.Add(Row(Label("Domain"), DomainBox, _domainText, ResetDomain));
        _reviewBody.Children.Add(Text("Each line shows the request, who sent it, their rank, and what they asked for."));
        _reviewBody.Children.Add(Row(ListPending));
        _reviewBody.Children.Add(Pending);
        _reviewBody.Children.Add(Row(Label("Request"), RequestId, ViewFile, Approve, Reject));
        _areasBody.Children.Add(Text("Open the Area Editor to copy, edit, and export an area, then test it."));
        _areasBody.Children.Add(Row(OpenAreaEditor));
        _inGameBody.Children.Add(Text("Copies the command above into the Client tab. Nothing is sent until you press Enter there."));
        _inGameBody.Children.Add(Row(Command, PutInClient));
        _myCommandsBody.Children.Add(Text("Shows the commands your rank can use. Nothing is run."));
        _myCommandsBody.Children.Add(Row(ShowCommands));
        _myCommandsBody.Children.Add(CommandList);

        GrantSkill.Click += async (_, _) => await Submit("skill.grant", new() { ["target"] = T(_target), ["skill"] = T(_skill), ["pct"] = T(_pct) });
        GrantLanguage.Click += async (_, _) => await Submit("language.grant", new() { ["target"] = T(_target), ["language"] = T(_language), ["pct"] = T(_pct) });
        AssignOcc.Click += async (_, _) => await Submit("occ.assign", new() { ["target"] = T(_target), ["occ"] = T(_occ) });
        ResetDomain.Click += async (_, _) => await Submit("domain.reset", new() { ["domain"] = DomainBox.SelectedItem as string ?? T(_domainText) });
        ListPending.Click += async (_, _) => await ListReview();
        ShowCommands.Click += async (_, _) => await LoadCommands();
        Approve.Click += async (_, _) => await Decide("approve");
        ViewFile.Click += async (_, _) => await ViewFileChange();
        Reject.Click += async (_, _) => await Decide("reject");
        OpenAreaEditor.Click += (_, _) => _owner.ShowSection(AetherMUDStudio.Core.Section.Area);
        PutInClient.Click += (_, _) => { if (Command.Text is { Length: > 0 } c) _owner.PutInClient(c); };
        LoginButton.Click += async (_, _) => await LogIn();
        LogoutButton.Click += (_, _) => { _owner.Staff = null; CodeBox.Text = ""; _awaitingCode = false; _codeWait = ""; _owner.NoteStaff(); };
        GetCodeButton.Click += async (_, _) => await GetCode();
        if (_owner.Client is { } client)
        {
            client.GameText += OnGameText;
            client.ConnectionChanged += () => GetCodeButton.IsEnabled = CanGetCode;
        }

        var card = new StackPanel { Spacing = 8 };
        card.Children.Add(new TextBlock { Text = "Not logged in.", FontWeight = FontWeight.SemiBold });
        card.Children.Add(InstructionBlock);
        card.Children.Add(Row(Label("Character"), NameBox));
        card.Children.Add(Row(Label("Code"), CodeBox));
        card.Children.Add(Row(LoginButton, GetCodeButton));
        LoginCard = Box(card);
        SessionBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        SessionBar.Children.Add(Header); SessionBar.Children.Add(LogoutButton);

        var root = new StackPanel { Spacing = 10, Margin = new Thickness(16, 12) };
        root.Children.Add(LoginCard); root.Children.Add(SessionBar); root.Children.Add(_note); root.Children.Add(Status);
        root.Children.Add(InGame); root.Children.Add(Requests); root.Children.Add(DomainReset); root.Children.Add(Review); root.Children.Add(Areas); root.Children.Add(MyCommands);
        Content = new ScrollViewer { Content = root };
        Refresh();
    }

    static string T(TextBox b) => (b.Text ?? "").Trim();
    static TextBlock Text(string t) => new() { Text = t, TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Palette.Muted };
    static TextBlock Label(string t) => new() { Text = t, VerticalAlignment = VerticalAlignment.Center, MinWidth = 70 };
    static WrapPanel Row(params Control[] c) { var p = new WrapPanel(); foreach (var x in c) { x.Margin = new Thickness(0, 2, 8, 2); p.Children.Add(x); } return p; }
    static StackPanel Body(string title)
    {
        var body = new StackPanel { Spacing = 6 };
        body.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeight.SemiBold });
        return body;
    }
    static Border Box(StackPanel body) =>
        new() { Child = body, Padding = new Thickness(12, 10), BorderBrush = Palette.Divider, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4) };

    /// <summary>The tab's label: the rank the game returned, e.g. "Admin Wizard". Logged out, the tab stays "Staff".</summary>
    public static string TabLabel(StaffSession s) => string.Join(" ", s.RankLabel.Split(' ').Select(w => w.Length > 0 ? char.ToUpperInvariant(w[0]) + w[1..] : w));

    public void FocusCode() { if (LoginCard.IsVisible) CodeBox.Focus(); }

    bool CanGetCode => _owner.Client is { IsConnected: true } && LoginButton.IsEnabled && LoginCard.IsVisible;

    /// <summary>Asks Fedora whether the game has the staff login. When it is missing, says so and disables Log in.</summary>
    public async Task CheckGameLogin()
    {
        var r = await _owner.CallStaff("status", "{}");
        var installed = r.Json()?["installed"];
        if (!r.Ok || installed == null) return;
        ApplyLoginAvailability(installed.GetValue<bool>());
    }

    void ApplyLoginAvailability(bool installed)
    {
        GameHasLogin = installed;
        AetherMUDStudio.Core.StudioLog.Info($"staff login available in game: {installed}");
        InstructionBlock.Text = installed ? InstructionText : NotInstalledText;
        LoginButton.IsEnabled = installed;
        GetCodeButton.IsEnabled = CanGetCode;
    }

    async Task LogIn()
    {
        var payload = JsonSerializer.Serialize(new { character = (NameBox.Text ?? "").Trim(), code = (CodeBox.Text ?? "").Trim() });
        var r = await _owner.CallStaff("redeem", payload);
        var error = "";
        if (r.ExitCode != 0 || !TrySession(r.Stdout, out var session, out error))
        {
            _owner.Staff = null;
            if (error == "not installed") ApplyLoginAvailability(false);
            Status.Text = error == "not installed" ? NotInstalledText : error.Length > 0 ? error : r.Message;
            _owner.NoteStaff();
            return;
        }
        _owner.Staff = session;
        CodeBox.Text = "";
        _awaitingCode = false;
        _codeWait = "";
        Status.Text = "Logged in. This screen does not decide what you may do.";
        _owner.NoteStaff();
    }

    static bool TrySession(string json, out StaffSession? session, out string error)
    {
        session = null; error = "";
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("ok", out var ok) || !ok.GetBoolean())
            {
                error = root.TryGetProperty("error", out var e) ? e.GetString() ?? "refused" : "refused";
                return false;
            }
            session = new StaffSession
            {
                Character = root.GetProperty("character").GetString() ?? "",
                Position = root.GetProperty("position").GetString() ?? "",
                Role = root.GetProperty("role").GetString() ?? "",
                Token = root.GetProperty("token").GetString() ?? "",
                Domains = Strings(root, "domains"),
                Operations = Strings(root, "operations"),
            };
            return session.Character.Length > 0 && session.Token.Length > 0;
        }
        catch (Exception ex) { error = ex.Message; return false; }
    }

    static string[] Strings(JsonElement root, string name) =>
        root.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array
            ? a.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToArray()
            : Array.Empty<string>();

    async Task GetCode()
    {
        var client = _owner.Client;
        if (client == null || !client.IsConnected) { Status.Text = "Connect the Client tab first."; return; }
        _codeWait = "";
        _awaitingCode = true;
        await client.SendGameLine("studio login");
    }

    void OnGameText(string text)
    {
        if (!_awaitingCode || text.Length == 0) return;
        _codeWait += text;
        if (_codeWait.Length > 400) _codeWait = _codeWait[^400..];
        var m = System.Text.RegularExpressions.Regex.Match(_codeWait, @"Studio code: ([A-Z0-9]{5}-[A-Z0-9]{5})");
        if (!m.Success) return;
        CodeBox.Text = m.Groups[1].Value;
        _awaitingCode = false;
        _codeWait = "";
    }

    /// <summary>Shows only the parts the server's operations for this session allow.</summary>
    public void Refresh()
    {
        var s = _owner.Staff;
        LoginCard.IsVisible = s == null;
        SessionBar.IsVisible = s != null;
        _note.IsVisible = s != null;
        Header.Text = s == null ? "Not logged in." : $"Logged in as {s.Character} ({s.RankLabel})";
        GetCodeButton.IsEnabled = CanGetCode;
        var ops = s?.Operations ?? Array.Empty<string>();
        Requests.IsVisible = ops.Contains("skill.grant") || ops.Contains("language.grant") || ops.Contains("occ.assign");
        GrantSkill.IsVisible = ops.Contains("skill.grant"); GrantLanguage.IsVisible = ops.Contains("language.grant"); AssignOcc.IsVisible = ops.Contains("occ.assign");
        DomainReset.IsVisible = ops.Contains("domain.reset");
        DomainBox.ItemsSource = s?.Domains.ToArray() ?? Array.Empty<string>();
        DomainBox.IsVisible = (s?.Domains.Count ?? 0) > 0;
        _domainText.IsVisible = s?.Role == "admin";          // admin may name any domain; the server still checks
        Review.IsVisible = s?.Role == "admin";
        Areas.IsVisible = s?.AllowsCreation == true;
        MyCommands.IsVisible = s != null;
        if (s == null) { Command.Text = ""; PutInClient.IsEnabled = false; Status.Text = ""; Pending.Text = ""; CommandList.Text = ""; }
    }

    void Produced(string command)
    {
        Command.Text = command;
        PutInClient.IsEnabled = command.Length > 0;
    }

    async Task Submit(string op, Dictionary<string, string> args)
    {
        var s = _owner.Staff;
        if (s == null || !s.Allows(op)) { Status.Text = "That operation is not open for this rank."; return; }
        var r = await _owner.CallStaff("submit", JsonSerializer.Serialize(new { token = s.Token, op, args }));
        var (ok, id, msg) = Outcome(r);
        Status.Text = ok ? $"Request {id} recorded. After an admin approves it, the character types the command below in game." : msg;
        if (ok) Produced("studio apply " + id);
    }

    async Task ListReview()
    {
        var s = _owner.Staff;
        if (s?.Role != "admin") { Status.Text = "Only an admin wizard reviews requests."; return; }
        var r = await _owner.CallStaff("review", JsonSerializer.Serialize(new { token = s.Token }));
        if (r.ExitCode != 0) { Status.Text = r.Message; return; }
        try
        {
            using var doc = JsonDocument.Parse(r.Stdout);
            var lines = doc.RootElement.GetProperty("pending").EnumerateArray()
                .Select(i => $"{i.GetProperty("id").GetString()}  {i.GetProperty("requester").GetString()}  {i.GetProperty("rank").GetString()}  {i.GetProperty("op").GetString()}" +
                    (i.GetProperty("op").GetString() == "file.write" && i.TryGetProperty("args", out var a) && a.TryGetProperty("path", out var fp) ? "  /" + fp.GetString() : "")).ToList();
            Pending.Text = lines.Count == 0 ? "(none)" : string.Join("\n", lines);
            Status.Text = "Pending requests listed.";
        }
        catch (Exception ex) { Status.Text = ex.Message; }
    }

    /// <summary>1.8.5: asks the server for this session's command reference and shows it.</summary>
    public async Task LoadCommands()
    {
        var s = _owner.Staff;
        if (s == null) { Status.Text = "Log in first."; return; }
        var r = await _owner.CallStaff("commands", JsonSerializer.Serialize(new { token = s.Token }));
        var (ok, text) = r.Stdout.Length > 0 ? AetherMUDStudio.Core.StaffCommandReference.Format(r.Stdout) : (false, r.Message);
        if (ok) { CommandList.Text = text; Status.Text = "Your commands, as the game lists them."; }
        else Status.Text = text.Length > 0 ? text : "Could not get the command list.";
    }

    /// <summary>2.0.0: shows a file write request as a diff against the live file, before approving it.</summary>
    async Task ViewFileChange()
    {
        var s = _owner.Staff;
        if (s?.Role != "admin") { Status.Text = "Only an admin wizard reviews requests."; return; }
        var r = await _owner.CallStaff("file-view", JsonSerializer.Serialize(new { token = s.Token, id = T(RequestId) }));
        try
        {
            using var doc = JsonDocument.Parse(r.Stdout);
            var root = doc.RootElement;
            if (!root.GetProperty("ok").GetBoolean()) { Status.Text = root.TryGetProperty("error", out var e) ? e.GetString() : "refused"; return; }
            Pending.Text = $"/{root.GetProperty("path").GetString()}  from {root.GetProperty("requester").GetString()}" +
                           (root.GetProperty("note").GetString() is { Length: > 0 } n ? $"  note: {n}" : "") + "\n\n" + root.GetProperty("diff").GetString();
            Status.Text = "File change shown: live (-) against the request (+).";
        }
        catch (Exception ex) { Status.Text = r.Message.Length > 0 ? r.Message : ex.Message; }
    }

    async Task Decide(string verb)
    {
        var s = _owner.Staff;
        if (s?.Role != "admin") { Status.Text = "Only an admin wizard can do that."; return; }
        var r = await _owner.CallStaff(verb, JsonSerializer.Serialize(new { token = s.Token, id = T(RequestId) }));
        var (ok, id, msg) = Outcome(r);
        if (ok && r.Stdout.Contains("\"file.write\""))
        {
            Status.Text = verb == "approve" ? $"Approved file change {id}. The owner puts it live on Fedora (Tasks, Staff requests)." : $"Rejected {id}.";
            await ListReview();
            Status.Text = verb == "approve" ? $"Approved file change {id}. The owner puts it live on Fedora (Tasks, Staff requests)." : $"Rejected {id}.";
            return;
        }
        if (ok && verb == "approve") { Status.Text = $"Approved {id}. The character types the command below in game."; Produced("studio apply " + id); }
        else Status.Text = ok ? $"Rejected {id}." : msg;
        if (ok) await ListReview();
        if (ok) Status.Text = verb == "approve" ? $"Approved {id}. The character types the command below in game." : $"Rejected {id}.";
    }

    static (bool Ok, string Id, string Message) Outcome(RemoteResult r)
    {
        if (r.ExitCode != 0 && r.Stdout.Length == 0) return (false, "", r.Message);
        try
        {
            using var doc = JsonDocument.Parse(r.Stdout);
            var root = doc.RootElement;
            if (!root.TryGetProperty("ok", out var ok) || !ok.GetBoolean())
                return (false, "", root.TryGetProperty("error", out var e) ? e.GetString() ?? "refused" : "refused");
            var id = root.TryGetProperty("id", out var i) ? i.GetString() ?? "" : "";
            // the id goes into a game command line: only the characters the server's ids use
            return System.Text.RegularExpressions.Regex.IsMatch(id, "^[A-Za-z0-9_-]{1,40}$") ? (true, id, "") : (false, "", "The server returned an unexpected request id.");
        }
        catch (Exception ex) { return (false, "", ex.Message); }
    }
}
