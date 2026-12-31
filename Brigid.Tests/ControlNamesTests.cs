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

    private static IEnumerable<string?> NamesIn(string body) => Scan($"class Panel : UIPanel {{ {body} }}").Select(child => child.Name);

    [Fact]
    public void EachControlOfTheClientHasAGoodName()
    {
        var children = ControlScan.OfClient(SourceTree.Root);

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
    [InlineData("UILabel? Kept; UILabel Make() { return Kept ?? new() { X = 1 }; }")]
    [InlineData("UILabel Title { get { return new(); } }")]
    [InlineData("void Make() { UILabel One() { return new(); } }")]
    [InlineData("UILabel[] Rows; void Make() { Rows[0] = new(); }")]
    [InlineData("object Rows = new Dictionary<int, UILabel> { [1] = new() };")]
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

    //a constructor is a helper: the control belongs to the class that makes the pair, also through a base class
    [Fact]
    public void AControlOfAConstructorBelongsToTheClassThatCallsIt()
    {
        const string SOURCE = """
                              class Pair { public Pair(string name) { Box = new UILabel { Name = name }; } }
                              class Form : UIPanel { Pair A = new Pair("body"); }
                              class Prompt : UIPanel { protected Prompt(string field) { var box = new UILabel { Name = field }; } }
                              class Gold : Prompt { public Gold() : base("Amount") { } }
                              """;

        Assert.Equal(["form.body", "gold.Amount"], Scan(SOURCE).Select(child => child.Reference));
        Assert.Equal("gold.Amount", Assert.Single(Scan(SOURCE), child => child.Problem is not null).Reference);
    }

    //the check fails for what it cannot follow, so a control with no name does not pass as a computed one
    [Fact]
    public void ANameThatTheScanCannotReadIsAProblem()
    {
        var child = Assert.Single(
            Scan("class Panel : UIPanel { void Add(string? name = null) { var a = new UILabel { Name = name ?? string.Empty }; } void Make() => Add(); }"));

        Assert.Contains("cannot read", child.Problem);
        Assert.Null(Assert.Single(Scan("class Panel : UIPanel { void Add(string? name = null) { var a = new UILabel { Name = name }; } void Make() => Add(); }")).Name);
    }

    //Label calls a method with its own name on another class, and Tab.Add is not the Add of a panel
    [Fact]
    public void ACallReachesOnlyTheHelperOfItsClass()
    {
        const string SOURCE = """
                              static class Text { public static UILabel Label(string name) => new UILabel { Name = name }; }
                              static class HudText { public static UILabel Label(string name) => Text.Label(name); }
                              class Panel : UIPanel { UILabel A = HudText.Label("title"); protected void Add(string name) { var a = new Box(name); } void Make() => Add("map"); }
                              class Other : UIPanel { void Make(Tab tab) => tab.Add("Not a name"); }
                              """;

        Assert.Equal(["panel.map", "panel.title"], Scan(SOURCE).Select(child => child.Reference).Order());
    }

    [Fact]
    public void ANameCanComeFromALocalOrAComputedValue()
    {
        Assert.Equal(["ok"], NamesIn("void Make() { var id = \"ok\"; var a = new UILabel { Name = id }; }"));
        Assert.Equal(["*"], NamesIn("void Make(Window window) { var a = new UILabel { Name = window.Id }; }"));
    }

    [Fact]
    public void ANewWithNoKnownTypeIsAProblem()
        => Assert.Contains("type that the scan cannot read", Assert.Single(Scan("class Panel : UIPanel { void Make() => Fill((w, i) => new() { Width = w }); }")).Problem);

    [Fact]
    public void AnEmptyListOfControlsIsNotAControl()
        => Assert.Empty(Scan("class Panel : UIPanel { List<UILabel> Rows = new(); Dictionary<int, UILabel> ById = new(); }"));

    //two classes can each have a constant with one name
    [Fact]
    public void AConstantComesFromTheClassThatUsesIt()
        => Assert.Equal(
            ["first", "Second", "first"],
            Scan(
                """
                class First : UIPanel { public const string ID = "first"; UILabel A = new() { Name = ID }; }
                class Second : UIPanel { const string ID = "Second"; UILabel A = new() { Name = ID }; UILabel B = new() { Name = First.ID }; }
                """)
                .Select(child => child.Name));

    //a record Row in one panel is not the control Row of another
    [Fact]
    public void ANestedClassHidesAClassWithTheSameName()
        => Assert.Empty(Scan("class Row : UIPanel { } class Panel : UIPanel { record Row(int X); object Make() => new Row(1); }"));
}
