using System.Runtime.InteropServices;
using System.Text;
using Xunit;

namespace Brigid.Tests;

// SDL gives typed text as UTF-8. InputBuffer gave one event for each UTF-16 unit, so an emoji came as two events, each
// with half of it, and a text box could keep one half. It gives one event for each Unicode scalar now.
[Collection("InputBuffer")]
public class InputBufferTextInputTests
{
    private const int SDL_EVENT_SIZE = 64;
    private const string EMOJI = "\U0001F600";

    private static IReadOnlyList<BufferedInputEvent> Buffer(string typed)
    {
        var sdlEvent = Marshal.AllocHGlobal(SDL_EVENT_SIZE);

        try
        {
            for (var i = 0; i < SDL_EVENT_SIZE; i++)
                Marshal.WriteByte(sdlEvent, i, 0);

            var bytes = Encoding.UTF8.GetBytes(typed);
            Marshal.Copy(bytes, 0, sdlEvent + Sdl.TEXTINPUTEVENT_TEXT_OFFSET, bytes.Length);
            InputBuffer.DiscardPending();

            InputBuffer.HandleTextInputEvent(sdlEvent);

            return InputBuffer.PendingForTests.ToList();
        }
        finally
        {
            InputBuffer.DiscardPending();
            Marshal.FreeHGlobal(sdlEvent);
        }
    }

    [Fact]
    public void AnEmojiIsOneEventWithBothHalves()
    {
        var events = Buffer("a" + EMOJI);

        Assert.Equal(["a", EMOJI], events.Select(e => e.Text));
        Assert.Equal(['a', EMOJI[0]], events.Select(e => e.Character));
        Assert.All(events, e => Assert.Equal(BufferedInputKind.TextInput, e.Kind));
    }
}
