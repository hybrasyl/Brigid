#region
using System.Reflection;
using Brigid.Networking;
#endregion

namespace Brigid.Utilities;

/// <summary>
///     The text files that ship in the client as embedded resources: the main menu's About and Story
///     (<c>Resources/MainMenu</c>) and the Help topics (<c>Resources/Help</c>). The project gives each folder a name prefix
///     (<c>Brigid.MainMenu.</c>, <c>Brigid.Help.</c>).
/// </summary>
internal static class EmbeddedText
{
    private static readonly Assembly Client = typeof(EmbeddedText).Assembly;

    /// <summary>The names of the embedded files whose name starts with <paramref name="prefix" />, in name order.</summary>
    public static IEnumerable<string> Names(string prefix)
        => Client.GetManifestResourceNames().Where(name => name.StartsWith(prefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal);

    /// <summary>The text of the embedded file <paramref name="name" />. Empty, and logged, when it is absent.</summary>
    public static string Read(string name)
    {
        using var stream = Client.GetManifestResourceStream(name);

        if (stream is null)
        {
            NoticeDebugLog.Write($"[resources] embedded text '{name}' is missing");

            return string.Empty;
        }

        using var reader = new StreamReader(stream);

        return reader.ReadToEnd();
    }
}
