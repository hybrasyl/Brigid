using Brigid.Controls.Components;
using Brigid.Definitions;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Brigid.Tests;

// The dispatcher gives a control the label of each key with its place (BRIG-83), and its pooled key event does not keep
// the label of the key before.
[Collection("UITextBoxFocus")]
public sealed class KeyLabelDispatchTests
{
    private sealed class Root : UIPanel
    {
        public readonly List<(Keys Key, Keys Label)> Downs = [];
        public readonly List<(Keys Key, Keys Label)> Ups = [];

        public override void OnKeyDown(KeyDownEvent e) => Downs.Add((e.Key, e.LabelKey));

        public override void OnKeyUp(KeyUpEvent e) => Ups.Add((e.Key, e.LabelKey));
    }

    [Fact]
    public void AControlGetsThePlaceAndTheLabelOfAKey()
    {
        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        var root = new Root();

        dispatcher.DispatchEvents(
            root,
            [
                BufferedInputEvent.ForKeyDown(Keys.Y, KeyModifiers.None) with { LabelKey = Keys.Z },
                BufferedInputEvent.ForKeyUp(Keys.Y, KeyModifiers.None) with { LabelKey = Keys.Z },
                BufferedInputEvent.ForKeyDown(Keys.F5, KeyModifiers.None)
            ],
            0);

        Assert.Equal([(Keys.Y, Keys.Z), (Keys.F5, Keys.F5)], root.Downs);
        Assert.Equal([(Keys.Y, Keys.Z)], root.Ups);
    }
}
