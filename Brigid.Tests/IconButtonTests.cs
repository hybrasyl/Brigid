#region
using Brigid.Controls.Generic;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-218: the lobby's Enter clicks the last menu button again, also an icon, so an icon button acts on
///     <see cref="ButtonBase.PerformClick" /> as a text button does.
/// </summary>
public class IconButtonTests
{
    [Fact]
    public void PerformClickRaisesClicked_OnlyWhileEnabled()
    {
        var button = new IconButton(ThemeRoles.IconMenuAbout, new Rectangle(0, 0, 24, 24));
        var clicks = 0;
        button.Clicked += () => clicks++;

        ButtonBase asBase = button;
        asBase.PerformClick();
        Assert.Equal(1, clicks);

        button.SetEnabled(false);
        asBase.PerformClick();
        Assert.Equal(1, clicks);
    }

    //the row of the button shows another entry since the press
    [Fact]
    public void AClickAfterARebindDoesNothing()
    {
        var button = new IconButton(ThemeRoles.IconMenuAbout, new Rectangle(0, 0, 24, 24));
        var clicks = 0;
        button.Clicked += () => clicks++;

        button.OnClick(new ClickEvent { Button = MouseButton.Left, IsRebound = true });
        Assert.Equal(0, clicks);

        button.OnClick(new ClickEvent { Button = MouseButton.Left });
        Assert.Equal(1, clicks);
    }
}
