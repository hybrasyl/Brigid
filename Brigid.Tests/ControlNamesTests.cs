using System.Runtime.CompilerServices;
using Brigid.UiPrimitivesReport;
using Xunit;

namespace Brigid.Tests;

// BRIG-79: each control that the client makes has a name, so that a layout override and a smoke test can address it. The
// first test reads the source of the client; the others prove that the scan finds a control with no name.
public sealed class ControlNamesTests
{
    private const string BASES =
        """
        class UIElement { public string Name { get; init; } }
        class UIPanel : UIElement { }
        class UILabel : UIElement { }
        class Box : UIPanel { public Box(string name) { Name = name; } }
        """;

    private static IReadOnlyList<ChildControl> Scan(string source) => ControlScan.Run([("Bases.cs", BASES), ("Panel.cs", source)]);

    private static string?[] NamesIn(string body) => Scan($"class Panel : UIPanel {{ {body} }}").Select(child => child.Name).ToArray();

    [Fact]
    public void EachControlOfTheClientHasAGoodName()
    {
        var children = ControlScan.OfClient(Path.GetDirectoryName(SourceFolder())!);

        Assert.True(children.Count > 900, $"the scan found only {children.Count} controls");

        var problems = children.Where(child => child.Problem is not null).Select(child => child.Describe()).ToList();
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Theory]
    [InlineData("UILabel Title = new UILabel();")]
    [InlineData("UILabel Title = new();")]
    [InlineData("UILabel Title; void Make() { Title = new(); }")]
    [InlineData("void Make() { var title = new UILabel { X = 1 }; }")]
    [InlineData("void Make() { AddChild(new UILabel()); }")]
    [InlineData("UILabel[] Rows = [new()];")]
    [InlineData("void Make() { AddChild(new UILabel { Name = \"\" }); }")]
    public void AControlWithNoNameIsAProblem(string body)
    {
        var child = Assert.Single(Scan($"class Panel : UIPanel {{ {body} }}"));

        Assert.Null(child.Name);
        Assert.StartsWith("Panel.cs:1 UILabel in Panel has no Name", child.Describe());
    }

    [Fact]
    public void ADecorativeCommentExcusesAControl()
    {
        var child = Assert.Single(Scan("class Panel : UIPanel { void Make() {\n//decorative: a line\nAddChild(new UILabel()); } }"));

        Assert.Null(child.Problem);
    }

    [Theory]
    [InlineData("Title", false)]
    [InlineData("title-row", false)]
    [InlineData("title_row2", true)]
    public void ANameHasLowercaseLettersDigitsAndUnderscores(string name, bool good)
        => Assert.Equal(good, Assert.Single(Scan($"class Panel : UIPanel {{ UILabel A = new() {{ Name = \"{name}\" }}; }}")).Problem is null);

    [Fact]
    public void ANameComesFromTheInitializerTheConstructorOrABaseClass()
    {
        Assert.Equal(["title"], NamesIn("UILabel A = new() { Name = \"title\" };"));
        Assert.Equal(["map"], NamesIn("Box A = new(\"map\");"));
        Assert.Equal(["row_*"], NamesIn("void Make(int i) { var a = new UILabel { Name = $\"row_{i}\" }; }"));
        Assert.Equal(["kept"], NamesIn("const string KEPT = \"kept\"; UILabel A = new() { Name = KEPT };"));

        Assert.Equal(["shop"], Scan("class Shop : Box { public Shop() : base(\"shop\") { } } class P { Shop A = new Shop(); }").Select(child => child.Name));
        Assert.Equal(["shop"], Scan("class Shop(string name) : Box(name); class P { Shop A = new Shop(\"shop\"); }").Select(child => child.Name));

        Assert.Equal(
            ["shop"],
            Scan("class Shop : Box { public Shop(string name) : this(name, 1) { } Shop(string name, int x) : base(name) { } } class P { Shop A = new(\"shop\"); }")
                .Select(child => child.Name));
    }

    [Fact]
    public void AControlOfAHelperBelongsToEachClassThatCallsIt()
    {
        const string SOURCE = """
                              static class Text { public static UILabel Label(string name) => new UILabel { Name = name }; }
                              class First : UIPanel { UILabel A = Text.Label("title"); }
                              class Second : UIPanel { UILabel A = Text.Label("gold"); UILabel B = Text.Label(""); }
                              """;

        Assert.Equal(["first.title", "second.gold", null], Scan(SOURCE).Select(child => child.Reference));
        Assert.Single(Scan(SOURCE), child => child.Problem is not null);
    }

    //a record Row in one panel is not the control Row of another
    [Fact]
    public void ANestedClassHidesAClassWithTheSameName()
        => Assert.Empty(Scan("class Row : UIPanel { } class Panel : UIPanel { record Row(int X); object Make() => new Row(1); }"));

    private static string SourceFolder([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
}
