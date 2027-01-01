#region
using Brigid.Utilities;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>A dialog tool that fails is not a cancel: the caller then tries the next tool, or says that there is none.</summary>
public sealed class DialogToolTests
{
    [Theory]
    [InlineData("exit 0", 0, true)]
    [InlineData("exit 1", DialogTool.LINUX_CANCEL, true)]
    [InlineData("exit 5", DialogTool.LINUX_CANCEL, false)]
    [InlineData("exit 1", 0, false)]
    public void OnlyACancelOrAnAnswerIsARun(string command, int cancelExitCode, bool ran)
    {
        var (shell, flag) = OperatingSystem.IsWindows() ? ("cmd", "/c") : ("sh", "-c");

        Assert.Equal(ran, DialogTool.TryRun(shell, [flag, command], out var path, cancelExitCode));
        Assert.Null(path);
    }

    [Fact]
    public void AToolThatIsNotThereIsNoRun() => Assert.False(DialogTool.TryRun("brigid-no-such-tool", [], out _));
}
