using System.Xml;
using System.Xml.Linq;

namespace Brigid.SmokeTests;

/// <summary>
///     The world files of the smoke tests (BRIG-248), which <see cref="SmokeServer" /> copies over the pinned
///     <c>ceridwen</c> commit, and the names in them that the specs use.
/// </summary>
internal static class TestWorld
{
    public const string BOOTS = "Boots";
    public const string SAUSAGES = "Sausages";
    public const string STRIKE = "Smoke Strike";
    public const string LESSON = "Smoke Lesson";
    public const string BOLT = "Smoke Bolt";
    public const string CHANT = "Smoke Chant";

    public static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "World");

    /// <summary>
    ///     What an error line of the server can name: each file, each script with no extension, and the scripts and the
    ///     objects that the XML files define or use. An item is not in the set, because the items are ceridwen's.
    /// </summary>
    public static IReadOnlySet<string> Names()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in Directory.EnumerateFiles(Folder, "*", SearchOption.AllDirectories))
        {
            names.Add(Path.GetFileName(file));

            if (Path.GetExtension(file) == ".xml")
                names.UnionWith(NamesIn(file));
            else
                names.Add(Path.GetFileNameWithoutExtension(file));
        }

        return names;
    }

    private static IEnumerable<string> NamesIn(string file)
    {
        try
        {
            var root = XDocument.Load(file).Root!;

            return
            [
                .. root.Descendants().Where(element => element.Name.LocalName is "Name" or "Script").Select(element => element.Value),
                .. root.DescendantsAndSelf().Where(element => element.Name.LocalName != "Item").Attributes("Name").Select(name => name.Value)
            ];
        } catch (XmlException ex)
        {
            throw new InvalidOperationException($"the test world file {file} is not valid XML: {ex.Message}", ex);
        }
    }
}
