#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Popups;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Screens;
using Brigid.Systems;
using Brigid.Systems.Reports;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>The Report window (BRIG-229): what it sends, what it keeps, and what it says.</summary>
[Collection("FontEngine")]
public sealed class ReportWindowTests : IDisposable
{
    private static readonly ScrubFacts NoNames = new(null, null, [], null);

    private readonly DirectoryInfo Folder = Directory.CreateTempSubdirectory("brigid-report-window-");
    private readonly List<Report> Sent = [];
    private readonly List<string> Copied = [];
    private readonly List<string> Notices = [];
    private readonly List<string> Failures = [];
    private readonly ReportWindowControl Window;
    private TaskCompletionSource<ReportResult> Answer = new();
    private string? LogFolder;
    private bool CanCopy = true;
    private bool CanOpenFolder = true;
    private int MapId = 137;

    public ReportWindowTests()
    {
        FontEngine.Initialize(0);
        LogFolder = Folder.FullName;
        File.WriteAllText(Path.Combine(LogFolder, "notice-debug.log"), "a line of the log\n");

        var effects = new ReportEffects(
            report =>
            {
                Sent.Add(report);
                Answer = new TaskCompletionSource<ReportResult>();

                return Answer.Task;
            },
            text =>
            {
                Copied.Add(text);

                return CanCopy;
            },
            _ => CanOpenFolder,
            () => LogFolder);
        Window = new ReportWindowControl(new ReportDesk(effects), () => Facts(MapId), () => NoNames);
        Window.Stored += Notices.Add;
        Window.FailedWhileClosed += Failures.Add;
    }

    public void Dispose()
    {
        FontEngine.Instance.SetActiveFont(0);
        FontEngine.Instance.SetLayoutScale(1f, 1f);
        Window.Dispose();
        Folder.Delete(true);
    }

    /// <summary>A window whose reports go nowhere, for the tests of every window.</summary>
    internal static ReportWindowControl NewWindow()
        => new(
            new ReportDesk(new ReportEffects(_ => Task.FromResult(new ReportResult(ReportOutcome.Unreachable)), _ => true, _ => true, () => null)),
            () => Facts(1),
            () => NoNames);

    private static ReportFacts Facts(int mapId) => new("1.0", "qa.hybrasyl.com", 2610, "Hybrasyl", new ReportPlace(mapId, "Mileth", 4, 3));

    private UITextBox Title => Window.FindChild<UITextBox>("report_title")!;

    private UITextBox Text => Window.FindChild<UITextBox>("text")!;

    private UITextBox Block => Window.FindChild<UITextBox>("block")!;

    private UITextBox Contact => Window.FindChild<UITextBox>("contact")!;

    private LabeledCheckBox LogCheck => Window.FindChild<LabeledCheckBox>("add_log")!;

    private TextButton Button(string name) => Window.FindChild<TextButton>(name)!;

    private static void Click(UIElement element) => element.OnClick(new ClickEvent { Button = MouseButton.Left });

    private void Pick(int kind)
    {
        var picker = Window.FindChild<DropDown>("kind")!;
        picker.Open();
        picker.OnClick(
            new ClickEvent
            {
                Button = MouseButton.Left,
                ScreenX = picker.ScreenX + 5,
                ScreenY = picker.ScreenY + (int)((kind + 1.5f) * 16)
            });
    }

    private void Fill()
    {
        Window.Open();
        Title.Text = "A title";
        Text.Text = "What happened";
        Window.Update(new GameTime());
    }

    private void WriteLog(string line) => File.WriteAllText(Path.Combine(LogFolder!, "notice-debug.log"), line + "\n");

    private void SendAndAnswer(ReportResult result)
    {
        Click(Button("send"));
        Answer.SetResult(result);
        Window.TakeResult();
    }

    [Fact]
    public void EveryChildHasAUniqueName() => UiAssert.NamedTree(Window);

    [Fact]
    public void ABugReport_HoldsTheFactsAndTheLog()
    {
        Window.Open();

        Assert.True(Window.Visible);
        Assert.True(LogCheck.Checked);
        Assert.Contains("Mileth (137)", Block.Text);
        Assert.Contains("a line of the log", Block.Text);
    }

    [Fact]
    public void Send_NeedsATitleAndADescription()
    {
        Window.Open();
        Assert.False(Button("send").Enabled);

        Title.Text = "A title";
        Text.Text = "   ";
        Window.Update(new GameTime());
        Assert.False(Button("send").Enabled);

        Text.Text = "What happened";
        Window.Update(new GameTime());
        Assert.True(Button("send").Enabled);
    }

    [Fact]
    public void Feedback_HidesTheBlock_AndSendsNone_AndAKindChangeKeepsTheTexts()
    {
        Fill();
        Block.Text += "\nmy line";
        Pick(1);

        Assert.False(Block.Visible);
        Assert.False(LogCheck.Visible);
        Assert.False(Button("log_folder").Visible);
        Click(Button("send"));
        Assert.Equal("feedback", Sent[0].Kind);
        Assert.Null(Sent[0].Details);

        Answer.SetResult(new ReportResult(ReportOutcome.Refused));
        Window.TakeResult();
        Pick(0);

        Assert.Equal("A title", Title.Text);
        Assert.EndsWith("my line", Block.Text);
        Assert.True(Button("log_folder").Visible);
    }

    [Fact]
    public void WhileASendWaits_TheFieldsAreReadOnly_AndNoSecondSendGoes()
    {
        Fill();
        Click(Button("send"));

        Assert.All((UITextBox[]) [Title, Text, Block, Contact], box => Assert.True(box.IsReadOnly));
        Assert.False(LogCheck.Enabled);
        Assert.False(Window.FindChild<DropDown>("kind")!.Enabled);
        Assert.False(Button("send").Enabled);
        Assert.Equal(ReportWindowControl.SENDING, Window.NoteText);

        Window.Hide();
        Window.Open();
        Window.Update(new GameTime());

        Assert.True(Title.IsReadOnly);
        Assert.False(Button("send").Enabled);
        Assert.Single(Sent);
    }

    [Fact]
    public void AStoredReport_ClosesTheWindow_NamesTheReference_AndClearsTheText()
    {
        Fill();
        Contact.Text = "me";
        SendAndAnswer(new ReportResult(ReportOutcome.Stored, "RPT-7"));

        Assert.False(Window.Visible);
        Assert.Contains("RPT-7", Assert.Single(Notices));

        MapId = 500;
        Window.Open();

        Assert.Equal(string.Empty, Title.Text + Text.Text + Contact.Text);
        Assert.False(Title.IsReadOnly);
        Assert.Contains("(500)", Block.Text);
    }

    [Theory]
    [InlineData(ReportOutcome.Unreachable, ReportWindowControl.NO_ANSWER)]
    [InlineData(ReportOutcome.TooMany, ReportWindowControl.TOO_MANY)]
    [InlineData(ReportOutcome.Refused, ReportWindowControl.REFUSED)]
    public void AFailedSend_KeepsEverything_AndSaysWhy(object outcome, string expected)
    {
        Fill();
        SendAndAnswer(new ReportResult((ReportOutcome)outcome));

        Assert.True(Window.Visible);
        Assert.Equal(expected, Window.NoteText);
        Assert.Equal("A title", Title.Text);
        Assert.True(Button("send").Enabled);
        Assert.Empty(Failures);
    }

    [Fact]
    public void AFailedSendOfAClosedWindow_TellsThePlayer_AndTheTextIsThere()
    {
        Fill();
        Click(Button("send"));
        Window.Hide();
        Answer.SetResult(new ReportResult(ReportOutcome.TooMany, RetryAfter: TimeSpan.FromSeconds(90)));
        Window.TakeResult();

        Assert.Equal(ReportWindowControl.NOT_SENT, Assert.Single(Failures));

        Window.Open();
        Assert.Contains("2 min", Window.NoteText);
        Assert.Equal("A title", Title.Text);
    }

    [Fact]
    public void AClose_KeepsAWrittenReport_ButAnUnchangedOneIsMadeAgain()
    {
        Window.Open();
        Window.Hide();
        MapId = 500;
        Window.Open();
        Assert.Contains("(500)", Block.Text);

        Block.Text += "\nmy line";
        Window.Hide();
        MapId = 600;
        Window.Open();
        Assert.Contains("(500)", Block.Text);
        Assert.EndsWith("my line", Block.Text);
    }

    [Fact]
    public void TheLogBox_TakesTheLogOutAndPutsItBack()
    {
        Window.Open();
        Click(LogCheck);
        Assert.DoesNotContain("a line of the log", Block.Text);
        Assert.Contains("Mileth", Block.Text);

        Click(LogCheck);
        Assert.Contains("a line of the log", Block.Text);
    }

    [Fact]
    public void ALogThatThePlayerTookOut_StaysOutOfTheNextOpen_AndOfTheNextReport()
    {
        Window.Open();
        Click(LogCheck);
        Window.Hide();
        MapId = 500;
        Window.Open();

        //a toggle is not a text of the player: the facts are made again
        Assert.Contains("(500)", Block.Text);
        Assert.False(LogCheck.Checked);
        Assert.DoesNotContain("a line of the log", Block.Text);

        Title.Text = "A title";
        Text.Text = "What happened";
        Window.Update(new GameTime());
        SendAndAnswer(new ReportResult(ReportOutcome.Stored, "RPT-7"));
        Window.Open();

        Assert.False(LogCheck.Checked);
        Assert.DoesNotContain("a line of the log", Block.Text);
    }

    [Fact]
    public void AnOpenOfAStartedReport_ReadsTheLogAndTheFactsAgain()
    {
        Window.Open();
        Title.Text = "A title";
        Window.Hide();
        WriteLog("the fault");
        MapId = 500;
        Window.Open();

        Assert.Equal("A title", Title.Text);
        Assert.Contains("the fault", Block.Text);
        Assert.Contains("(500)", Block.Text);

        //with a line of the player in the block, only the log is read again
        Block.Text = "my line\n" + Block.Text;
        Window.Hide();
        WriteLog("the second fault");
        MapId = 600;
        Window.Open();

        Assert.StartsWith("my line\n", Block.Text);
        Assert.Contains("(500)", Block.Text);
        Assert.Contains("the second fault", Block.Text);
        Assert.DoesNotContain("the fault", Block.Text);
    }

    [Fact]
    public void AnOpen_KeepsALogThatThePlayerChanged()
    {
        Window.Open();
        Block.Text = Block.Text.Replace("a line of the log", "my change");
        Window.Hide();
        WriteLog("the fault");
        Window.Open();
        Assert.Contains("my change", Block.Text);
        Assert.DoesNotContain("the fault", Block.Text);

        //also after the box took it out and put it back
        Click(LogCheck);
        Click(LogCheck);
        Window.Hide();
        Window.Open();
        Assert.Contains("my change", Block.Text);

        Click(LogCheck);
        Click(LogCheck);
        Assert.Contains("my change", Block.Text);
        Assert.DoesNotContain("the fault", Block.Text);
    }

    //its second try keeps the id, so the server can have the first one
    [Fact]
    public void AnOpenOfAReportThatWasSent_ChangesNothing()
    {
        Fill();
        SendAndAnswer(new ReportResult(ReportOutcome.Unreachable));
        var block = Block.Text;
        Window.Hide();
        MapId = 500;
        WriteLog("the fault");
        Window.Open();

        Assert.Equal(block, Block.Text);
        Assert.Equal(ReportWindowControl.NO_ANSWER, Window.NoteText);

        Click(Button("send"));
        Assert.Equal(Sent[0].Id, Sent[1].Id);
    }

    [Fact]
    public void ACheckOfTheLogBox_ReadsTheLogAgain()
    {
        Window.Open();
        WriteLog("the fault");
        Click(LogCheck);
        Click(LogCheck);

        Assert.Contains("the fault", Block.Text);
        Assert.DoesNotContain("a line of the log", Block.Text);
    }

    [Fact]
    public void ALogThatThePlayerTookOutByHand_LetsTheBoxClear()
    {
        Window.Open();
        Block.Text = ReportBlock.WithoutLog(Block.Text);
        Click(LogCheck);
        Assert.False(LogCheck.Checked);

        Click(LogCheck);
        Assert.True(LogCheck.Checked);
        Assert.Contains("a line of the log", Block.Text);
    }

    //a toast shows two lines of its text
    [Fact]
    public void TheNotices_FitAToast_InEachFace()
    {
        using var toast = new ToastControl();

        for (var face = 0; face < FontEngine.Instance.FontCount; face++)
        {
            FontEngine.Instance.SetActiveFont(face);

            foreach (var text in (string[]) [ReportWindowControl.ThanksFor("RPT-12345"), ReportWindowControl.NOT_SENT])
            {
                toast.Show(new ShownToast(new Toast(text)));
                Assert.Equal(text, string.Join(" ", toast.LineTexts));
            }
        }
    }

    [Fact]
    public void TheLogBox_KeepsThePlayersTextUnderTheLog()
    {
        Window.Open();
        Block.Text += "\nmy line";
        Click(LogCheck);

        Assert.DoesNotContain("a line of the log", Block.Text);
        Assert.EndsWith("my line", Block.Text);

        Click(LogCheck);
        Assert.Contains("my line", Block.Text);
        Assert.Contains("a line of the log", Block.Text);
    }

    [Fact]
    public void ALogLineThatThePlayerChanged_DoesNotComeBack()
    {
        Window.Open();
        Block.Text = Block.Text.Replace("a line of the log", "my change");
        Click(LogCheck);
        Assert.DoesNotContain("my change", Block.Text);

        Click(LogCheck);
        Assert.Contains("my change", Block.Text);
        Assert.DoesNotContain("a line of the log", Block.Text);
    }

    [Fact]
    public void WithNoHeading_TheLogStillGoesOut_AndAChangedOneIsNotHidden()
    {
        Window.Open();
        Block.Text = Block.Text.Replace(ReportBlock.LOG_HEADING, "my heading");
        Click(LogCheck);
        Assert.DoesNotContain("a line of the log", Block.Text);
        Assert.Contains("my heading", Block.Text);

        Click(LogCheck);
        Block.Text = Block.Text.Replace(ReportBlock.LOG_HEADING, "my heading").Replace("a line of", "a word of");
        Click(LogCheck);
        Assert.False(LogCheck.Checked);
        Assert.Contains("a word of", Block.Text);
        Assert.Equal(ReportWindowControl.LOG_NOT_FOUND, Window.NoteText);
    }

    [Fact]
    public void ALogThatCannotBeRead_UnchecksTheBox_AndSaysWhy()
    {
        File.Delete(Path.Combine(LogFolder!, "notice-debug.log"));
        Window.Open();

        Assert.False(LogCheck.Checked);
        Assert.Equal(ReportWindowControl.LOG_NOT_READ, Window.NoteText);
    }

    [Fact]
    public void WithNoLogFolder_TheBoxAndTheButtonSayWhy()
    {
        LogFolder = null;
        Window.Open();
        Assert.False(LogCheck.Checked);

        Click(LogCheck);
        Assert.False(LogCheck.Checked);
        Assert.Equal(ReportWindowControl.NO_LOG, Window.NoteText);
        Assert.Equal(ReportWindowControl.NO_LOG, Button("log_folder").TooltipLines!()[0].Text);
    }

    [Fact]
    public void AFolderThatDoesNotOpen_AndACopyThatFails_SaySo()
    {
        Fill();
        CanOpenFolder = false;
        Click(Button("log_folder"));
        Assert.Equal(ReportWindowControl.FOLDER_NOT_OPENED, Window.NoteText);

        CanCopy = false;
        Click(Button("copy"));
        Assert.Equal(ReportWindowControl.NOT_COPIED, Window.NoteText);

        CanCopy = true;
        Click(Button("copy"));
        Assert.Equal(ReportWindowControl.COPIED, Window.NoteText);
        Assert.Contains("What happened", Copied[^1]);
    }

    //the send cut the end of the block, and the player got no word
    [Fact]
    public void ABlockThatIsTooLong_DoesNotGo_AndTheWindowSaysSo()
    {
        Fill();
        Block.Text = new string('한', 12000) + " the end";
        Click(Button("send"));

        Assert.Empty(Sent);
        Assert.EndsWith("the end", Block.Text);
        Assert.Equal(ReportWindowControl.TOO_LONG, Window.NoteText);

        Block.Text = "short";
        Click(Button("send"));
        Assert.Single(Sent);
        Assert.Equal(ReportWindowControl.SENDING, Window.NoteText);
    }

    //the block that the client made is no text of the player; a stored report leaves nothing
    [Fact]
    public void AnExitAsks_WhileAReportIsNotSent()
    {
        using var mail = new MailWindowControl(() => "Aoife", () => false, () => string.Empty);
        Window.Open();
        Assert.False(ExitWaits());

        Fill();
        Window.Hide();
        Assert.True(ExitWaits());

        Click(Button("send"));
        Assert.True(ExitWaits());
        Answer.SetResult(new ReportResult(ReportOutcome.Unreachable));
        Window.TakeResult();
        Assert.True(ExitWaits());

        SendAndAnswer(new ReportResult(ReportOutcome.Stored, "R-1"));
        Assert.False(ExitWaits());

        bool ExitWaits()
        {
            var flow = new ExitFlow();
            Assert.True(WorldScreen.BeginsExit(flow, closeClient: true, mail, Window));

            return flow.WaitsForOk;
        }
    }

    [Fact]
    public void Enter_GoesFromTheTitleToTheDescription()
    {
        Window.Open();
        Title.IsFocused = true;
        Window.FindChild<InputSlotPane>("fields")!.OnKeyDown(new KeyDownEvent { Key = Keys.Enter });

        Assert.False(Title.IsFocused);
        Assert.True(Text.IsFocused);

        Window.Hide();
        Assert.False(Text.IsFocused);
    }

    //the world of focused chat is lower than the window
    [Fact]
    public void InFocusedChat_TheTitleRowStaysOnTheScreen()
    {
        Window.SetViewportBounds(MainHudLayout.FocusedWorld);

        Assert.Equal(0, Window.Y);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void TheParts_DoNotOverlap_AndStayInTheContent(int kind)
    {
        Window.Open();
        Pick(kind);

        var parts = Window.Children.Concat(Window.FindChild<InputSlotPane>("fields")!.Children)
            .Where(part => part is { Visible: true } and not InputSlotPane && (part.Width > 0))
            .Select(part => (part.Name, Box: new Rectangle(part.ScreenX - Window.ScreenX, part.ScreenY - Window.ScreenY, part.Width, part.Height)))
            .ToArray();
        var inside = new Rectangle(0, 0, ReportWindowControl.WIDTH, ReportWindowControl.HEIGHT);

        Assert.True(parts.Length > 10);
        Assert.All(parts, part => Assert.True(inside.Contains(part.Box), part.Name));

        for (var i = 0; i < parts.Length; i++)
            for (var j = i + 1; j < parts.Length; j++)
                Assert.False(parts[i].Box.Intersects(parts[j].Box), $"{parts[i]} over {parts[j]}");
    }

    //the note has two lines, and every label one
    [Fact]
    public void EachText_FitsItsPlace_InEachFace()
    {
        string[] notes =
        [
            "Thank you for your feedback! Only the Hybrasyl team reads it.", ReportWindowControl.SENDING, ReportWindowControl.NO_ANSWER,
            ReportWindowControl.TOO_MANY, ReportWindowControl.REFUSED, ReportWindowControl.TOO_LONG, ReportWindowControl.NO_LOG, ReportWindowControl.LOG_NOT_READ,
            ReportWindowControl.FOLDER_NOT_OPENED, ReportWindowControl.NOT_COPIED, ReportWindowControl.LOG_NOT_FOUND,
            "Not sent: there are too many reports now. Try again in 1440 min."
        ];
        string[] labels = ["What happened? What did you expect?", "What would you like to share?", "The report holds (you can change it)", "How can we reach you? (optional)"];
        var engine = FontEngine.Instance;
        var width = Window.ContentBounds.Width;

        for (var face = 0; face < engine.FontCount; face++)
        {
            engine.SetActiveFont(face);

            foreach (var scale in (float[]) [1f, 1.5f, 2.25f])
            {
                engine.SetLayoutScale(scale, scale);

                Assert.All(notes, note => Assert.True(TextRenderer.WrapLines(note, width).Count <= ReportWindowControl.NOTE_LINES, $"face {face}, {scale}: {note}"));
                Assert.All(labels, label => Assert.True(TextRenderer.MeasureWidth(label) <= width, $"face {face}, {scale}: {label}"));
            }
        }
    }
}
