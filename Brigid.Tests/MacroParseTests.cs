using Brigid.Data.Repositories;
using Xunit;

namespace Brigid.Tests;

// A new character has no Macro.cfg, and a file can be empty. The Options macro boxes take the parsed values as their
// text, and a null there crashed the client on the next update. Every slot must be a string, also with no lines.
public class MacroParseTests
{
    [Fact]
    public void ParseMacros_EmptyFile_GivesTwelveEmptySlots()
    {
        var macros = LocalPlayerSettingsRepository.ParseMacros([]);

        Assert.Equal(12, macros.Length);
        Assert.All(macros, m => Assert.Equal(string.Empty, m));
    }

    [Fact]
    public void ParseMacros_ShortFile_FillsTheRestWithEmptySlots()
    {
        var macros = LocalPlayerSettingsRepository.ParseMacros(["macro0: \"hello\"", "macro1: world"]);

        Assert.Equal("hello", macros[0]);
        Assert.Equal("world", macros[1]);
        Assert.All(macros[2..], m => Assert.Equal(string.Empty, m));
    }

    [Fact]
    public void FormatThenParse_ReturnsTheSameMacros()
    {
        string[] macros =
        [
            "hello",
            string.Empty,
            "/say time: now",
            "say \"hi\"",
            "  padded  ",
            "x",
            string.Empty,
            "a:b:c",
            "\"",
            "the 0 key",
            "the - key",
            "last"
        ];

        Assert.Equal(macros, LocalPlayerSettingsRepository.ParseMacros(LocalPlayerSettingsRepository.FormatMacros(macros)));
    }

    //BRIG-231: the retail client reads the first ten lines, in the order of the keys, and no line after them
    [Fact]
    public void FormatMacros_PutsTheTwoNewSlotsAfterTheTenOfRetail()
    {
        var lines = LocalPlayerSettingsRepository.FormatMacros(["a", "b"]);

        Assert.Equal(["Macro1: \"a\"", "Macro2: \"b\""], lines[..2]);
        Assert.Equal(["Macro0: \"\"", "Macro-: \"\"", "Macro=: \"\""], lines[9..]);
    }
}
