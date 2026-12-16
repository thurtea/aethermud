using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace AetherMUDStudio.Core;

/// <summary>1.0.1: the connection endpoint (the Host in Connection Settings) is never shown by default.
/// 1.8.4 (owner rule): only an address is hidden (ShouldMask); a host name such as aethermud.com stays visible.
/// On screen a masked address can be revealed with Show address; text that leaves the window (status lines,
/// logs, errors, copied text, uploads) never carries it.
/// Labels use a friendly name (the SSH alias, never resolved), or none. Connection-error text from the
/// OpenSSH client is scrubbed of the configured endpoint and of any IP address it contains. Only text
/// that describes the connection is scrubbed; runner output and gameplay text are left alone (the
/// configured endpoint literal is also removed from derived exports by Redactor).</summary>
public static class EndpointPrivacy
{
    public const string Hidden = "[server address hidden]";

    static readonly Regex V4 = new(@"^(?:25[0-5]|2[0-4]\d|1?\d?\d)(?:\.(?:25[0-5]|2[0-4]\d|1?\d?\d)){3}$");
    static readonly Regex Label = new(@"^[A-Za-z][A-Za-z0-9\-]{0,31}$");
    static readonly Regex EmbeddedV4 = new(@"\d{1,3}[\-.]\d{1,3}[\-.]\d{1,3}");
    static readonly Regex AnyV4 = new(@"(?<![0-9.])(?:25[0-5]|2[0-4]\d|1?\d?\d)(?:\.(?:25[0-5]|2[0-4]\d|1?\d?\d)){3}(?![0-9])");
    // A candidate IPv6 token (at least two colons); kept only when the framework parses it as IPv6.
    static readonly Regex V6Token = new(@"(?<![0-9A-Za-z:.])[0-9A-Fa-f]{0,4}(?::[0-9A-Fa-f]{0,4}){2,7}(?:%[0-9A-Za-z_.\-]+)?(?![0-9A-Za-z:])");

    /// <summary>True when the text is an IPv4 or IPv6 literal (brackets and a zone id allowed).</summary>
    public static bool IsIpLiteral(string? host)
    {
        var h = (host ?? "").Trim().TrimStart('[').TrimEnd(']');
        if (h == "") return false;
        if (V4.IsMatch(h)) return true;
        var z = h.IndexOf('%'); if (z >= 0) h = h[..z];
        return h.Contains(':') && IPAddress.TryParse(h, out var a) && a.AddressFamily == AddressFamily.InterNetworkV6;
    }

    /// <summary>A safe name to show for the endpoint. 1.8.4 owner rule: a host name stays visible, so a single
    /// label is shown capitalized ("fedora" -> "Fedora") and a dotted name exactly as typed ("aethermud.com").
    /// Null when there is none: empty, or address-like (ShouldMask: an IP literal, digits and dots, an IPv6
    /// shape, or a label that embeds an address such as "ip-10-0-0-5").</summary>
    public static string? FriendlyName(string? host)
    {
        var h = (host ?? "").Trim();
        if (h == "" || ShouldMask(h)) return null;
        if (h.Contains('.')) return HostName.IsMatch(h) ? h : null;
        if (!Label.IsMatch(h)) return null;
        return char.ToUpperInvariant(h[0]) + h[1..];
    }

    static readonly Regex HostName = new(@"^[A-Za-z0-9](?:[A-Za-z0-9\-]{0,62})(?:\.[A-Za-z0-9](?:[A-Za-z0-9\-]{0,62}))*\.?$");
    static readonly Regex PartialV4 = new(@"^[0-9.]+$");
    static readonly Regex PartialV6 = new(@"^\[?[0-9A-Fa-f]*:[0-9A-Fa-f:.]*\]?(?:%[0-9A-Za-z_.\-]*)?$");

    /// <summary>1.8.4 owner rule, the one test every display uses: true when the host is an address and must be
    /// masked (an IP literal, text of digits and dots such as an IPv4 address being typed, an IPv6 shape, or a
    /// name with a label that embeds an IPv4 address). False for host names such as aethermud.com or fedora,
    /// which stay visible.</summary>
    public static bool ShouldMask(string? host)
    {
        var h = (host ?? "").Trim();
        if (h == "") return false;
        if (IsIpLiteral(h) || PartialV4.IsMatch(h) || PartialV6.IsMatch(h)) return true;
        return EmbeddedV4.IsMatch(h);
    }

    public static string Connected(string? host) => FriendlyName(host) is { } n ? "Connected to " + n : "Connected";
    public static string Connecting(string? host) => FriendlyName(host) is { } n ? "Connecting to " + n + "..." : "Connecting...";
    public static string NotConnected(string? host) => FriendlyName(host) is { } n ? "Not connected to " + n : "Not connected";
    /// <summary>"Fedora" or "the server" inside a sentence.</summary>
    public static string Name(string? host) => FriendlyName(host) ?? "the server";

    /// <summary>True when the configured Host itself must not be shown. 1.8.4: only an address (ShouldMask);
    /// a host name, dotted or not, is shown.</summary>
    public static bool HostIsPrivate(string? host) => ShouldMask(host);

    /// <summary>Removes the configured endpoint (when it is private) from any text, matched exactly as a
    /// whole token, case-insensitive. Returns the number of replacements through <paramref name="n"/>.</summary>
    public static string ScrubEndpoint(string text, string? host, out int n)
    {
        n = 0;
        var h = (host ?? "").Trim();
        if (text == "" || !HostIsPrivate(h)) return text;
        var c = 0;
        var re = new Regex(@"(?<![A-Za-z0-9\-:.])\[?" + Regex.Escape(h.TrimStart('[').TrimEnd(']')) + @"\]?(?![A-Za-z0-9\-]|:[0-9A-Fa-f]*:)", RegexOptions.IgnoreCase);
        text = re.Replace(text, _ => { c++; return Hidden; });
        n = c;
        return text;
    }

    /// <summary>Connection-error text only (OpenSSH client messages, timeouts, start failures): the
    /// configured endpoint and every IPv4/IPv6 address are replaced. Error type and explanation stay.</summary>
    public static string ScrubConnectionText(string? text, string? host)
    {
        var t = ScrubEndpoint(text ?? "", host, out _);
        t = AnyV4.Replace(t, Hidden);
        t = V6Token.Replace(t, m =>
        {
            var s = m.Value; var z = s.IndexOf('%'); var core = z >= 0 ? s[..z] : s;
            return IPAddress.TryParse(core, out var a) && a.AddressFamily == AddressFamily.InterNetworkV6 ? Hidden : s;
        });
        return t;
    }

    /// <summary>The masked form of the Host field.</summary>
    public static string Masked(string? host) => string.IsNullOrEmpty(host) ? "" : new string('●', Math.Min(12, Math.Max(6, host.Length)));
}

public enum SshProblem { Connection, HostKeyChanged, HostKeyUnknown, Auth }

/// <summary>The OpenSSH client invocation and the reading of its exit-255 errors, kept in Core so the
/// offline checks can verify them. The arguments are exactly those Studio 1.0.0 used: BatchMode,
/// StrictHostKeyChecking=yes (an unknown or changed host key is refused, never accepted), the user's
/// own known_hosts. The real Host is passed to ssh unchanged; only displayed text hides it.</summary>
public static class SshInvocation
{
    public static string[] Args(string host, string user, int port, string remote) => new[] {
        "-o", "BatchMode=yes", "-o", "StrictHostKeyChecking=yes", "-o", "ConnectTimeout=10",
        "-o", "ServerAliveInterval=15", "-o", "ServerAliveCountMax=2", "-T",
        "-p", port.ToString(), "-l", user, "--", host, remote };

    /// <summary>Exit status 255 (ssh itself failed): what kind of problem, and an owner-facing message
    /// that never contains the endpoint or any address.</summary>
    public static (SshProblem Kind, string Message) Explain255(string stderr, string stdout, string host, string user)
    {
        var e = stderr ?? "";
        var name = EndpointPrivacy.Name(host);
        const string HowTo = " (the address is in Connection Settings; press Show address there to see it)";
        if (e.Contains("REMOTE HOST IDENTIFICATION HAS CHANGED"))
            return (SshProblem.HostKeyChanged,
                "The host key of " + name + " has CHANGED since you last connected. Studio refuses to continue. Check with the machine's owner before fixing known_hosts.");
        if (e.Contains("Host key verification failed") || e.Contains("No ED25519 host key is known") || e.Contains("host key is known"))
            return (SshProblem.HostKeyUnknown,
                "This computer does not know " + name + "'s host key yet. Open a Windows terminal once, run  ssh " + user + "@<address>" + HowTo +
                ", check the fingerprint, answer yes, then press Check Connection again. Studio never accepts host keys itself.");
        if (e.Contains("Permission denied"))
            return (SshProblem.Auth,
                "SSH login was refused. Studio uses your existing SSH key (or ssh-agent) and never asks for a password. Make sure  ssh " + user + "@<address>" + HowTo + "  works without a password prompt.");
        return (SshProblem.Connection, "Could not connect: " + EndpointPrivacy.ScrubConnectionText(FirstLine(e, "ssh exit 255"), host));
    }

    public static string FirstLine(string a, string b)
    {
        var s = (string.IsNullOrWhiteSpace(a) ? b : a).Trim();
        var i = s.IndexOf('\n');
        return i < 0 ? s : s[..i].Trim();
    }
}
