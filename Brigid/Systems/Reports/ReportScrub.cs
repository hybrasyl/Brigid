#region
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Brigid.Collections;
#endregion

namespace Brigid.Systems.Reports;

/// <summary>
///     What the scrub takes out by its value: the home folder and the account name of the computer, and the names of the
///     player's characters. <paramref name="ServerHost" /> stays as it is, also when a name is a part of it.
/// </summary>
internal sealed record ScrubFacts(string? HomeFolder, string? AccountName, IReadOnlyCollection<string> CharacterNames, string? ServerHost)
{
    /// <summary>The facts of this computer, with each character that logged in since the client started.</summary>
    public static ScrubFacts OfThisComputer(string? serverHost)
        => new(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.UserName,
            WorldState.CharacterNames,
            serverHost);
}

/// <summary>
///     Takes the names, the addresses and the folders of the player out of a report block, and the names of the
///     characters. The order counts: the exact home folder goes before the path rules, because they keep the last part of a path,
///     and that part can be the player's name.
/// </summary>
internal static partial class ReportScrub
{
    //a shorter name is a part of too many plain words
    private const int NAME_MIN = 3;

    //a name matches in each letter case, also on a system whose language has its own rule for the letter I
    private const RegexOptions NAME_CASE = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    //the end of a folder name that is known: a dot at the end of a sentence is not a part of it
    private const string FOLDER_END = @"(?!\.?[\p{L}\p{N}_-])";

    public static string Scrub(string text, ScrubFacts facts)
    {
        text = Email().Replace(text, "<email>");
        text = Ipv4().Replace(text, "<ip>");
        text = MaybeIpv6().Replace(text, static match => IPAddress.TryParse(match.Value, out _) ? "<ip>" : match.Value);
        text = ScrubHomeFolder(text, facts.HomeFolder, facts.AccountName);
        text = DeepHomePath().Replace(text, "…/");
        text = DeepWindowsPath().Replace(text, "…/");
        text = DeepPosixPath().Replace(text, "…/");
        text = ScrubAccountFolder(text, facts.AccountName);

        //the home folder can have another name than the account, and that name can be in other paths. The longer name goes
        //first, because the shorter one can be a part of it
        foreach (var name in ((string?[]) [facts.HomeFolder?.TrimEnd('/', '\\').Split('/', '\\')[^1], facts.AccountName]).OrderByDescending(name => name?.Length))
            text = ScrubName(text, name, "<user>", @"(?![\p{L}\p{N}_])", facts.ServerHost);

        //a journal is named by the character and the time, with nothing between them
        foreach (var name in facts.CharacterNames)
            text = ScrubName(text, name, "<character>", @"(?![\p{L}_])", facts.ServerHost);

        return text;
    }

    //NAME_CASE keeps İ and i apart, and in Turkish they are one letter. So the forms of the system's language match too
    private static string NamePattern(string name)
        => $"(?:{string.Join('|', new[] { name, name.ToLower(CultureInfo.CurrentCulture), name.ToUpper(CultureInfo.CurrentCulture) }.Distinct().Select(Regex.Escape))})";

    private static string ScrubHomeFolder(string text, string? homeFolder, string? accountName)
    {
        homeFolder = homeFolder?.TrimEnd('/', '\\');

        if (homeFolder is not { Length: >= NAME_MIN })
            return text;

        //a path in JSON has each separator two times
        var names = homeFolder.Split('/', '\\');
        var parts = names.Select(NamePattern).ToArray();

        //a folder beside the home can have the whole account name, and the name of the home can be only its first word: the
        //longer name goes first, so no word of it stays
        if (accountName?.Trim() is { Length: > 0 } account && (account.Length > names[^1].Length))
            parts[^1] = $"(?:{NamePattern(account)}|{parts[^1]})";

        var pattern = string.Join(@"[\\/]+", parts);

        return Regex.Replace(text, $@"(?<![\w.]){pattern}{FOLDER_END}", "<home>", NAME_CASE);
    }

    //the known name goes first, because an account name can have a space, and a rule cannot tell where such a name ends
    private static string ScrubAccountFolder(string text, string? accountName)
    {
        var known = string.IsNullOrWhiteSpace(accountName) ? string.Empty : $"{NamePattern(accountName)}{FOLDER_END}|";

        return Regex.Replace(
            text,
            $@"((?:(?<![A-Za-z])[A-Za-z]:[\\/]+Users|(?<![\w.])/(?:home|Users))[\\/]+)(?:{known}[^\\/\s""'<>|:]+)",
            "$1<user>",
            NAME_CASE);
    }

    private static string ScrubName(string text, string? name, string mark, string nameEnd, string? serverHost)
    {
        name = name?.Trim();

        if (name is not { Length: >= NAME_MIN })
            return text;

        //a web address, the server's name and the mark of an earlier rule match first and stay
        var host = string.IsNullOrWhiteSpace(serverHost) ? string.Empty : $@"|(?<![\w.-]){Regex.Escape(serverHost)}(?![\w-])";

        return Regex.Replace(
            text,
            $@"(?<keep>https?://[^\s]+|<(?:email|ip|home|user|character)>{host})|(?<![\p{{L}}\p{{N}}_]){NamePattern(name)}{nameEnd}",
            match => match.Groups["keep"].Success ? match.Value : mark,
            NAME_CASE);
    }

    [GeneratedRegex(@"(?<![\w.+-])[\w.+-]+@[\w-]+(?:\.[\w-]+)+")]
    private static partial Regex Email();

    //the version of an assembly in an exception has the form of an address
    [GeneratedRegex(@"(?<![\w.])(?<!Version=)(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)(?![\w]|\.\d)")]
    private static partial Regex Ipv4();

    //a time of day has this form too, so the caller parses each match. A::B in code is an address by its form: an address
    //with no digit counts only when it starts as a local or a multicast one (fc00 to ffff) or holds an IPv4 one (::ffff:); a
    //public one starts with 2 or 3
    [GeneratedRegex(@"(?<![\w:.])(?=[A-Fa-f:]*\d|[Ff][C-Fc-f][A-Fa-f]{2}:|::[Ff]{4}:[0-9A-Fa-f])[0-9A-Fa-f]{0,4}(?::[0-9A-Fa-f]{0,4}){2,8}(?<=[0-9A-Fa-f]|::)(?:%\w+)?(?!\w|:[0-9A-Fa-f:])")]
    private static partial Regex MaybeIpv6();

    [GeneratedRegex(@"<home>(?:[\\/]+[^\\/:*?""<>|\r\n]+)*[\\/]+")]
    private static partial Regex DeepHomePath();

    //three parts or more after the drive or the share; a folder can have spaces in its name
    [GeneratedRegex(@"(?:(?<![A-Za-z])[A-Za-z]:|(?<![\\\w:])\\\\[^\\/\s]+)(?:[\\/]+[^\\/:*?""<>|\r\n]+){2,}[\\/]+")]
    private static partial Regex DeepWindowsPath();

    //the characters before the first separator keep a web address whole. A separator after a space, a quote, a bracket,
    //a comma or = starts another path of the same line, so the text between two paths stays.
    [GeneratedRegex(@"(?<![\w:/.~>…-])(?:/[^/:""<>|\r\n]*[^/:""<>|\s=(\[,']){2,}/")]
    private static partial Regex DeepPosixPath();
}
