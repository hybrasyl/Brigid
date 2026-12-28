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

    /// <summary>A spell that needs boots on.</summary>
    public const string SHOD = "Smoke Shod";

    /// <summary>A spell that needs boots off.</summary>
    public const string BAREFOOT = "Smoke Barefoot";

    public static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "World");
}
