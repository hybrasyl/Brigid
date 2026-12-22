using System.Runtime.InteropServices;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Brigid.Tests;

// A key down keeps the repeat flag of its SDL event, so a slot key uses its slot once a press (BRIG-146), and each key
// event keeps its place (the scancode) and the label of its key (the keycode), so the text shortcuts can follow the label
// (BRIG-83). The other tests make the buffered events with these set, so they do not read the bytes of the event.
[Collection("InputBuffer")]
public class InputBufferKeyEventTests
{
    private const int SDL_EVENT_SIZE = 64;
    private const int SCANCODE_A = 4;
    private const int SCANCODE_Y = 28;
    private const int SCANCODE_MINUS = 45;
    private const int SCANCODE_KEYPAD_MINUS = 86;

    //gives the buffer an SDL key down of the scancode, then the test, then the key up
    private static void WithKeyEvent(int scancode, int keycode, byte repeat, Action<nint> test)
    {
        var sdlEvent = Marshal.AllocHGlobal(SDL_EVENT_SIZE);

        try
        {
            for (var i = 0; i < SDL_EVENT_SIZE; i++)
                Marshal.WriteByte(sdlEvent, i, 0);

            Marshal.WriteInt32(sdlEvent, (int)Sdl.KEYDOWN);
            Marshal.WriteByte(sdlEvent, Sdl.KEYBOARDEVENT_REPEAT_OFFSET, repeat);
            Marshal.WriteInt32(sdlEvent, Sdl.KEYBOARDEVENT_SCANCODE_OFFSET, scancode);
            Marshal.WriteInt32(sdlEvent, Sdl.KEYBOARDEVENT_SYM_OFFSET, keycode);
            InputBuffer.DiscardPending();

            InputBuffer.HandleKeyEvent(sdlEvent, isDown: true);
            test(sdlEvent);
        }
        finally
        {
            InputBuffer.HandleKeyEvent(sdlEvent, isDown: false);
            InputBuffer.DiscardPending();
            Marshal.FreeHGlobal(sdlEvent);
        }
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public void AKeyDownTakesTheRepeatFlagOfItsSdlEvent(byte repeat, bool expected)
        => WithKeyEvent(SCANCODE_A, 'a', repeat, _ =>
        {
            var buffered = Assert.Single(InputBuffer.PendingForTests);
            Assert.Equal(BufferedInputKind.KeyDown, buffered.Kind);
            Assert.Equal(Keys.A, buffered.Key);
            Assert.Equal(expected, buffered.IsRepeat);
        });

    //the key at the place of QWERTY's Y, marked Z on QWERTZ
    [Fact]
    public void AKeyEventTakesTheLabelOfItsKeycode()
        => WithKeyEvent(SCANCODE_Y, 'z', 0, sdlEvent =>
        {
            var down = Assert.Single(InputBuffer.PendingForTests);
            Assert.Equal(Keys.Y, down.Key);
            Assert.Equal(Keys.Z, down.LabelKey);
            Assert.True(InputBuffer.IsKeyHeld(Keys.Y));

            InputBuffer.HandleKeyEvent(sdlEvent, isDown: false);

            var up = InputBuffer.PendingForTests[^1];
            Assert.Equal(BufferedInputKind.KeyUp, up.Kind);
            Assert.Equal(Keys.Z, up.LabelKey);
        });

    //the player holds undo on the key marked Z of QWERTZ, and the layout changes to QWERTY, where that key is Y (redo)
    [Fact]
    public void AHeldKeyKeepsTheLabelOfItsPress()
        => WithKeyEvent(SCANCODE_Y, 'z', 0, sdlEvent =>
        {
            Marshal.WriteInt32(sdlEvent, Sdl.KEYBOARDEVENT_SYM_OFFSET, 'y');
            Marshal.WriteByte(sdlEvent, Sdl.KEYBOARDEVENT_REPEAT_OFFSET, 1);
            InputBuffer.HandleKeyEvent(sdlEvent, isDown: true);
            Assert.Equal(Keys.Z, InputBuffer.PendingForTests[^1].LabelKey);

            InputBuffer.HandleKeyEvent(sdlEvent, isDown: false);
            Assert.Equal(Keys.Z, InputBuffer.PendingForTests[^1].LabelKey);

            //the next press takes the new layout
            Marshal.WriteByte(sdlEvent, Sdl.KEYBOARDEVENT_REPEAT_OFFSET, 0);
            InputBuffer.HandleKeyEvent(sdlEvent, isDown: true);
            Assert.Equal(Keys.Y, InputBuffer.PendingForTests[^1].LabelKey);
        });

    //a press whose release did not arrive does not give its label to the next press
    [Fact]
    public void APressTakesItsOwnLabelWhileTheKeyIsHeld()
        => WithKeyEvent(SCANCODE_Y, 'z', 0, sdlEvent =>
        {
            Marshal.WriteInt32(sdlEvent, Sdl.KEYBOARDEVENT_SYM_OFFSET, 'y');
            InputBuffer.HandleKeyEvent(sdlEvent, isDown: true);

            Assert.Equal(Keys.Y, InputBuffer.PendingForTests[^1].LabelKey);
        });

    //review of #97: the main minus and the keypad's minus are one Keys value, and a repeat of one took the label of the
    //other. On a layout where the place of the main minus has ß, only the keypad's key is a minus
    [Fact]
    public void TwoHeldKeysOfOneValueKeepTheirOwnLabels()
        => WithKeyEvent(SCANCODE_MINUS, 'z', 0, main =>
        {
            var keypad = Marshal.AllocHGlobal(SDL_EVENT_SIZE);

            try
            {
                for (var i = 0; i < SDL_EVENT_SIZE; i++)
                    Marshal.WriteByte(keypad, i, Marshal.ReadByte(main, i));

                Marshal.WriteInt32(keypad, Sdl.KEYBOARDEVENT_SCANCODE_OFFSET, SCANCODE_KEYPAD_MINUS);
                Marshal.WriteInt32(keypad, Sdl.KEYBOARDEVENT_SYM_OFFSET, Sdl.SDLK_KEYPAD_FIRST);
                InputBuffer.HandleKeyEvent(keypad, isDown: true);
                Assert.Equal((Keys.OemMinus, Keys.OemMinus), LastKey());

                Marshal.WriteByte(main, Sdl.KEYBOARDEVENT_REPEAT_OFFSET, 1);
                InputBuffer.HandleKeyEvent(main, isDown: true);
                Assert.Equal((Keys.OemMinus, Keys.Z), LastKey());

                InputBuffer.HandleKeyEvent(main, isDown: false);
                Assert.True(InputBuffer.IsKeyHeld(Keys.OemMinus));

                InputBuffer.HandleKeyEvent(keypad, isDown: false);
                Assert.Equal((Keys.OemMinus, Keys.OemMinus), LastKey());
                Assert.False(InputBuffer.IsKeyHeld(Keys.OemMinus));
            } finally
            {
                Marshal.FreeHGlobal(keypad);
            }

            static (Keys, Keys) LastKey() => (InputBuffer.PendingForTests[^1].Key, InputBuffer.PendingForTests[^1].LabelKey);
        });

    //a change of the keyboard layout tells the hosts that keep the name of a key
    [Fact]
    public void AKeymapChangeChangesTheLayoutGeneration()
    {
        var sdlEvent = Marshal.AllocHGlobal(SDL_EVENT_SIZE);

        try
        {
            Marshal.WriteInt32(sdlEvent, (int)Sdl.KEYMAPCHANGED);
            var before = Systems.Keybinds.KeyLabels.Generation;

            InputBuffer.OnSdlEvent(0, sdlEvent);

            Assert.NotEqual(before, Systems.Keybinds.KeyLabels.Generation);
        } finally
        {
            Marshal.FreeHGlobal(sdlEvent);
        }
    }

    //the test driver pushes a key event with no keycode, which takes the place of its key
    [Fact]
    public void AKeyEventWithNoKeycodeTakesThePlaceOfItsKey()
        => WithKeyEvent(SCANCODE_Y, 0, 0, _ => Assert.Equal(Keys.Y, Assert.Single(InputBuffer.PendingForTests).LabelKey));
}
