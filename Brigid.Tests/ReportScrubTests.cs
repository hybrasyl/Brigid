using System.Globalization;
using Brigid.Systems.Reports;
using Xunit;

namespace Brigid.Tests;

// The scrub takes the player's names, addresses and folders out of a report block (BRIG-229). The lines are of the form
// that the client writes in its log.
public class ReportScrubTests
{
    private static readonly ScrubFacts Facts = new(@"C:\Users\tom smith", "tom smith", ["Aoife"], "qa.hybrasyl.com");

    [Theory]
    [InlineData("mail tom.s+x@example.co.uk now", "mail <email> now")]
    [InlineData("connect to 192.168.1.20:2610 failed", "connect to <ip>:2610 failed")]
    [InlineData("connect to 10.0.0.7.", "connect to <ip>.")]
    [InlineData("connect to [2001:db8::1234]:443 failed", "connect to [<ip>]:443 failed")]
    [InlineData("at 2001:0db8:85a3:0000:0000:8a2e:0370:7334.", "at <ip>.")]
    [InlineData("fe80::1c2:9aff%eth0 and fe80::1: refused", "<ip> and <ip>: refused")]
    [InlineData("at fdab:cafe::beef.", "at <ip>.")]
    [InlineData("[fe80::beef]:443", "[<ip>]:443")]
    [InlineData("from ::ffff:cafe:babe now", "from <ip> now")]
    [InlineData("at 2001:db8:0:1:2:3:4:: now", "at <ip> now")]
    [InlineData("from ::ffff:192.168.1.20", "from ::ffff:<ip>")]
    [InlineData(@"loaded E:\Dark Ages Dev\Repos\brigid\bin\SDL2.dll", "loaded …/SDL2.dll")]
    [InlineData(@"at A.B() in E:\Dark Ages Dev\Repos\brigid\A.cs:line 12", "at A.B() in …/A.cs:line 12")]
    [InlineData(@"packs from 'C:\Users\tom smith\AppData\Local\Erisco\assets'", "packs from '…/assets'")]
    [InlineData(@"the logs are in E:\Dark Ages Dev\Repos\bin\", "the logs are in …/")]
    [InlineData(@"\\nas\games\da\old\x.dat is cut", "…/x.dat is cut")]
    [InlineData("packs from '/Users/al/Library/Application Support/Erisco/assets'", "packs from '…/assets'")]
    [InlineData("read /home/al/.config/Erisco/brigid.cfg", "read …/brigid.cfg")]
    [InlineData(@"folder C:\Users\alice", @"folder C:\Users\<user>")]
    [InlineData(@"folder C:\\Users\\alice", @"folder C:\\Users\\<user>")]
    [InlineData(@"folder C:\Users\tom smith is full", "folder <home> is full")]
    [InlineData(@"folder C:\Users\tom smith.", "folder <home>.")]
    [InlineData(@"folder ""C:\\Users\\tom smith""", @"folder ""<home>""")]
    [InlineData(@"read C:\Users\tom smith\x.txt", "read …/x.txt")]
    [InlineData(@"folder C:\Users\tom smith.CORP is full", @"folder C:\Users\<user> smith.CORP is full")]
    [InlineData(@"to 'C:\Users\al\Erisco\kru\aoife\Aoife12221530.txt' is denied", "to '…/<character>12221530.txt' is denied")]
    [InlineData("path=/home/al/games/dark ages (A=(unset), PATH=/home/al/games/dark ages, B=1)", "path=…/dark ages (A=(unset), PATH=…/dark ages, B=1)")]
    [InlineData("probed: /opt/brigid/native/a.so, /opt/brigid/x/b.so", "probed: …/a.so, …/b.so")]
    [InlineData("left assets in /home/al/x/A, because /home/al/x/B has them", "left assets in …/A, because …/B has them")]
    [InlineData("folder /home/alice", "folder /home/<user>")]
    [InlineData("folder:/Users/alice", "folder:/Users/<user>")]
    [InlineData("owner TOM SMITH", "owner <user>")]
    [InlineData("aoife logged in", "<character> logged in")]
    [InlineData("Aoife's home", "<character>'s home")]
    public void TakesOut(string line, string expected) => Assert.Equal(expected, ReportScrub.Scrub(line, Facts));

    [Theory]
    [InlineData("host=qa.hybrasyl.com:2610")]
    [InlineData("lobby server changed to da0.kru.com:2610")]
    [InlineData("see https://www.hybrasyl.com/a/b/c/d")]
    [InlineData("see https://www.example.com/home/page")]
    [InlineData("Brigid, Version=1.0.0.0, Culture=neutral")]
    [InlineData("inbound opcode=0x3C handled=True state=World")]
    [InlineData("aoifes and MacAoife")]
    [InlineData(@"assetPath=E:\Games\Dark Ages (DA_HOST=(unset))")]
    [InlineData("release 1.2.3 of 1.2.3.4.5")]
    [InlineData("12:34:56.789 a stall of 00:01:30 at 7:05:09")]
    [InlineData("Foo::Bar, A::B and a:b:c")]
    [InlineData("Add::Bed and cafe::beef and fade:to:bed")]
    public void Keeps(string line) => Assert.Equal(line, ReportScrub.Scrub(line, Facts));

    [Fact]
    public void ANameThatIsAPartOfTheServerOrAnAddress_KeepsThem()
    {
        var facts = new ScrubFacts(null, "hybrasyl", ["email"], "qa.hybrasyl.com");

        Assert.Equal(
            "qa.hybrasyl.com https://hybrasyl.com/x <user> <email> <character>",
            ReportScrub.Scrub("qa.hybrasyl.com https://hybrasyl.com/x hybrasyl a@b.cd email", facts));
    }

    [Fact]
    public void AShortName_Stays()
        => Assert.Equal("al and bo", ReportScrub.Scrub("al and bo", new ScrubFacts(null, "al", ["bo"], null)));

    //the account name is not the name of the home folder
    [Theory]
    [InlineData(@"in D:\Tom Smith\Dark Ages now", @"in D:\<user>\Dark Ages now")]
    [InlineData(@"in E:\old\Tom Smith\Dark Ages now", "in …/Dark Ages now")]
    [InlineData("owner Tom Smith, tsmith", "owner <user>, <user>")]
    public void TheNameOfTheHomeFolder_IsTakenOutOfOtherPaths(string line, string expected)
        => Assert.Equal(expected, ReportScrub.Scrub(line, new ScrubFacts(@"C:\Users\Tom Smith\", "tsmith", [], null)));

    //a journal of an earlier character can be in the last lines of the log
    [Fact]
    public void EachCharacterOfTheSession_IsTakenOut()
        => Assert.Equal(
            "'<character>12221530.txt' and <character>",
            ReportScrub.Scrub("'Aoife12221530.txt' and Brannoc", new ScrubFacts(null, null, ["Brannoc", "Aoife", "character"], null)));

    //the name of the folder is the start of the account name, or the account name is the start of the folder's
    [Theory]
    [InlineData(@"C:\Users\Alice", "Alice Smith")]
    [InlineData(@"C:\Users\Alice Smith", "Alice")]
    public void ANameThatIsAPartOfTheOther_LeavesNoRest(string home, string account)
        => Assert.Equal(
            @"in D:\<user>\Dark Ages now",
            ReportScrub.Scrub(@"in D:\Alice Smith\Dark Ages now", new ScrubFacts(home, account, [], null)));

    //the home folder has the first word of the account name, and the path has the whole name
    [Fact]
    public void AFolderWithTheWholeAccountName_LeavesNoWordOfIt()
        => Assert.Equal(
            "in <home> and <home> now",
            ReportScrub.Scrub(@"in C:\Users\Alice Smith and C:\Users\Alice now", new ScrubFacts(@"C:\Users\Alice", "Alice Smith", [], null)));

    //in Turkish, i and I are two letters
    [Fact]
    public void ANameWithAnI_IsTakenOutInEachLanguage()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

        try
        {
            Assert.Equal(
                "<character>12221530.txt of <user> in <home>",
                ReportScrub.Scrub(@"Ipek12221530.txt of INAN in D:\IRIS", new ScrubFacts(@"D:\iris", "inan", ["ipek"], null)));

            //in Turkish, the small form of İ is i, and the large form of i is İ
            Assert.Equal(
                @"<character> of <user> in D:\<user>\Dark Ages and <home>",
                ReportScrub.Scrub(@"İnan of ipek in D:\ipek\Dark Ages and D:\ırıs", new ScrubFacts(@"D:\IRIS", "İpek", ["inan"], null)));
            Assert.Equal(
                @"folder C:\Users\<user> is full",
                ReportScrub.Scrub(@"folder C:\Users\ipek su is full", new ScrubFacts(null, "İpek Su", [], null)));
            Assert.Equal(
                "folder <home> is full",
                ReportScrub.Scrub(@"folder C:\Users\ipek su is full", new ScrubFacts(@"C:\Users\ipek", "İpek Su", [], null)));
        } finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void AHomeFolderInAnotherPlace_IsTakenOut()
        => Assert.Equal("in <home> now", ReportScrub.Scrub(@"in D:\Me now", new ScrubFacts(@"D:\Me\", null, [], null)));

    [Theory]
    [InlineData(@"C:\Users\Tom Smith", @"in C:\Users\Tom Smith now")]
    [InlineData(@"C:\Users\tsmith.CORP", @"in C:\Users\tsmith.CORP now")]
    [InlineData(@"D:\Profiles\Staff\Thomas Smith", @"in D:\Profiles\Staff\Thomas Smith now")]
    public void AHomeFolderThatIsNotTheAccountName_IsTakenOutWhole(string home, string line)
        => Assert.Equal("in <home> now", ReportScrub.Scrub(line, new ScrubFacts(home, "tsmith", [], null)));

    [Fact]
    public void ANameWithRegexCharacters_IsPlainText()
        => Assert.Equal("a.cd <user>", ReportScrub.Scrub("a.cd a+cd", new ScrubFacts(null, "a+cd", [], null)));

    //the last two lines are no path, so a rule with two ways to read a part would try each way
    [Theory]
    [InlineData("a b/")]
    [InlineData("a /")]
    [InlineData("a")]
    public async Task ALongLineOfSeparators_IsFast(string part)
    {
        var line = $"/{string.Concat(Enumerable.Repeat(part, 250))}";
        var log = string.Join('\n', Enumerable.Repeat(line, 100));

        await Task.Run(() => ReportScrub.Scrub(log, Facts)).WaitAsync(TimeSpan.FromSeconds(10));
    }
}
