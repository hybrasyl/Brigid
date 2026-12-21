using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Brigid.Data;

/// <summary>
///     Resolves the stable, filesystem-safe key that scopes a character's config to the server it belongs to
///     (<c>profiles/{serverKey}/{character}</c>). This is the single home for "which server is this" classification —
///     do not re-derive retail/Hybrasyl detection elsewhere; route it through here.
/// </summary>
/// <remarks>
///     v0 relies on the ad-hoc signals available today (connected host, server name). The proper structured
///     server-identity model (a future <c>ConnectionManager.ServerType</c>/id) will supersede this aliasing; when it
///     lands, this resolver is the one place to update.
/// </remarks>
public static class ServerProfileKey
{
    public const string RetailKey = "kru";
    public const string HybrasylKey = "hybrasyl";
    private const string UnknownKey = "unknown";
    private const int MaxSlugLength = 64;

    //the first character of a key that is not the slug of a plain host; a slug never has it
    private const char EscapedKeyMark = '~';

    /// <summary>
    ///     The longest folder name that a key gives (<see cref="Bounded" />). Each character of a key is one byte, and a
    ///     file system takes 255 bytes in a name.
    /// </summary>
    internal const int MaxKeyLength = 120;

    //the character before the hash of a key that was cut; an escaped name and a key never have it
    private const char CutKeyMark = '=';

    //the hex digits of the hash after a cut key
    private const int CutHashLength = 16;

    /// <summary>
    ///     True when the host belongs to retail Dark Ages (KRU-operated: <c>kru.com</c> or any <c>*.kru.com</c>), in its
    ///     <see cref="HostForm" /> (<c>da0.kru.com.</c> is retail).
    /// </summary>
    public static bool IsRetail(string? host) => IsUnderDomain(HostForm(host), "kru.com");

    /// <summary>
    ///     The one form of a host, for a comparison and the server type: no outer spaces and no trailing dot
    ///     (<c>da0.kru.com.</c> is <c>da0.kru.com</c>). A typed server takes this form; a saved server keeps a trailing dot,
    ///     because a certificate is saved under its host.
    /// </summary>
    public static string HostForm(string? host)
    {
        var clean = host?.Trim() ?? string.Empty;

        return clean.EndsWith('.') ? clean[..^1] : clean;
    }

    /// <summary>
    ///     The host in its <see cref="HostForm" /> and in lower case: the one form of a host in the keys of a server
    ///     (<see cref="Resolve" />, <see cref="ServerEndpoint" />).
    /// </summary>
    public static string KeyForm(string? host) => HostForm(host).ToLowerInvariant();

    /// <summary>
    ///     Resolves the profile key for the connected server from the host that the player picked (BRIG-58), so each host
    ///     outside the Hybrasyl and retail families has a key of its own. A plain DNS or IPv4 host of at most 64 characters
    ///     keeps the slug of the earlier clients (<c>play.example.org</c> → <c>play_example_org</c>), so its files stay where
    ///     they are; the files of another host stay in its earlier folder, which this key does not name. A server sends the name
    ///     that it wants, so the server name picks no key, except on a loopback host (<see cref="IsHybrasylHost" />).
    /// </summary>
    public static string Resolve(string? host, string? serverName)
    {
        if (IsRetail(host))
            return RetailKey;

        if (IsHybrasylHost(host, serverName))
            return HybrasylKey;

        var form = KeyForm(host);

        if (form.Length == 0)
            return UnknownKey;

        var slug = form.Replace('.', '_');

        return IsPlainHost(form) && (form.Length <= MaxSlugLength) && !IsReservedKey(slug) && FileNames.IsSafeName(slug)
            ? slug
            : Bounded(EscapedKeyMark + EscapeName(form));
    }

    /// <summary>
    ///     <paramref name="key" />, or for a key longer than <see cref="MaxKeyLength" /> its start, <c>=</c> and 16 hex
    ///     digits of its SHA-256 hash, <see cref="MaxKeyLength" /> characters in all. A long host or world name thus
    ///     gives a folder name that a file system takes. No key that is not cut has <c>=</c>, so a cut key is never the
    ///     key of another name.
    /// </summary>
    internal static string Bounded(string key)
    {
        if (key.Length <= MaxKeyLength)
            return key;

        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)), 0, CutHashLength / 2);

        return key[..(MaxKeyLength - CutHashLength - 1)] + CutKeyMark + hash;
    }

    /// <summary>
    ///     True for a host whose characters share the Hybrasyl profile (BRIG-58): <c>hybrasyl.com</c>, each host under
    ///     <c>.hybrasyl.com</c>, and a loopback host (<c>localhost</c>, any <c>127.x.x.x</c>, <c>::1</c>) whose server name
    ///     contains "hybrasyl", the developer's own server. A host or a server name that only contains "hybrasyl" is not
    ///     one, because any server can have such a name.
    /// </summary>
    public static bool IsHybrasylHost(string? host, string? serverName)
    {
        var form = HostForm(host);

        return IsUnderDomain(form, "hybrasyl.com")
               || (IsLoopback(form) && Contains(serverName, "hybrasyl"));
    }

    /// <summary>
    ///     A host or a name in a file name, with no two in one name: <c>a</c> to <c>z</c>, <c>0</c> to <c>9</c>, <c>.</c> and
    ///     <c>-</c> stay, and each other character (also <c>_</c>, and a last <c>.</c>, which Windows removes) is <c>_</c>
    ///     and its four hex digits. Give it in lower case; a capital letter is escaped.
    /// </summary>
    public static string EscapeName(string name)
    {
        var escaped = new StringBuilder(name.Length);

        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];

            if (IsHostCharacter(c) && !((c == '.') && (i == name.Length - 1)))
                escaped.Append(c);
            else
                escaped.Append('_').Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
        }

        return escaped.ToString();
    }

    /// <summary>
    ///     True for a Hybrasyl server: a host or a server name that contains "hybrasyl". It picks Hybrasyl behaviour only;
    ///     a server can send any name, so the folders of the player's data use <see cref="IsHybrasylHost" />.
    /// </summary>
    public static bool IsHybrasyl(string? host, string? serverName) =>
        Contains(host, "hybrasyl") || Contains(serverName, "hybrasyl");

    private static bool Contains(string? value, string term) =>
        !string.IsNullOrEmpty(value) && value.Contains(term, StringComparison.OrdinalIgnoreCase);

    //the domain, or a host under it (not a host that only ends with its letters, as notkru.com)
    private static bool IsUnderDomain(string form, string domain) =>
        form.Equals(domain, StringComparison.OrdinalIgnoreCase) || form.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);

    private static bool IsLoopback(string form) =>
        form.Equals("localhost", StringComparison.OrdinalIgnoreCase) || (IPAddress.TryParse(form, out var address) && IPAddress.IsLoopback(address));

    private static bool IsHostCharacter(char c) => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '-';

    //labels of a-z, 0-9 and '-' between single dots: its slug ('.' to '_') is the host's alone
    private static bool IsPlainHost(string form) =>
        form.All(IsHostCharacter) && !form.StartsWith('.') && !form.EndsWith('.') && !form.Contains("..", StringComparison.Ordinal);

    private static bool IsReservedKey(string slug) => slug is RetailKey or HybrasylKey or UnknownKey;
}
