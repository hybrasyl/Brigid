namespace Brigid.SmokeTests;

/// <summary>
///     The names in ceridwen's "Smoke Test Realm" that the specs use (BRIG-248), and the folder of the world files that
///     <see cref="SmokeServer" /> copies over the pinned <c>ceridwen</c> commit.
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
}
