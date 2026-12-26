#region
using Brigid.Controls.Components;
using Brigid.Rendering;
using Brigid.Rendering.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Popups.Dialog;

/// <summary>A control that shows the portrait of the NPC that talks: the retail dialogue or the Dialogue window.</summary>
internal interface INpcPortraitHost
{
    /// <summary>Shows <paramref name="texture" />, or no portrait; the host disposes a texture that it owns when it changes.</summary>
    void SetPortrait(Texture2D? texture, bool ownsTexture);

    /// <summary>
    ///     Shows a creature's sprite frame, which the renderer's cache owns. While <paramref name="frameSource" /> is not
    ///     null, the host asks it at each update and shows the frame that it gives when that is another frame: the pack
    ///     art that read after a placeholder, a new crop, or the frame after a clear of the cache (BRIG-227).
    /// </summary>
    void SetPortrait(SpriteFrame spriteFrame, Func<SpriteFrame?>? frameSource = null);
}

/// <summary>
///     The portrait of the Dialogue window (BRIG-201) and of the retail NPC dialogue (BRIG-156): the NPC's illustration, or its creature or item sprite, fitted in
///     its area with no change of aspect and centred. A smaller sprite keeps its size; a larger image becomes smaller.
///     It disposes an illustration that it owns when the portrait changes or the view goes. The puzzle's image uses it too.
/// </summary>
internal sealed class NpcPortraitView : UIElement, INpcPortraitHost
{
    private Texture2D? Texture;
    private bool Owns;

    //a sprite frame centres its visual anchor, as on retail
    private Point FrameOffset;

    private Func<SpriteFrame?>? FrameSource;

    /// <summary>True while a portrait shows.</summary>
    public bool HasPortrait => Texture is not null;

    /// <summary>The sprite frame that shows, or null for an image or no portrait. Internal for the tests.</summary>
    internal SpriteFrame? Frame { get; private set; }

    public void SetPortrait(Texture2D? texture, bool ownsTexture)
    {
        Release();
        Texture = texture;
        Owns = ownsTexture && texture is not null;
        FrameOffset = Point.Zero;
    }

    public void SetPortrait(SpriteFrame spriteFrame, Func<SpriteFrame?>? frameSource = null)
    {
        Release();
        ShowFrame(spriteFrame);
        FrameSource = frameSource;
    }

    public override void Update(GameTime gameTime)
    {
        if ((FrameSource?.Invoke() is { } frame) && (frame != Frame))
            ShowFrame(frame);
    }

    private void ShowFrame(SpriteFrame frame)
    {
        Texture = frame.Texture;
        Frame = frame;
        FrameOffset = new Point(frame.Left, frame.Top);
    }

    /// <summary>The place of the image in the view: fitted and centred. Internal for the tests.</summary>
    internal static Rectangle Fit(Point image, Point offset, Rectangle view)
    {
        if ((image.X <= 0) || (image.Y <= 0))
            return Rectangle.Empty;

        var scale = Math.Min(1f, Math.Min(view.Width / (float)image.X, view.Height / (float)image.Y));
        var width = Math.Max(1, (int)(image.X * scale));
        var height = Math.Max(1, (int)(image.Y * scale));

        //the offset of a sprite frame moves its anchor to the centre; a fitted image has no offset
        var x = view.X + (view.Width - width - (scale < 1f ? 0 : offset.X)) / 2;
        var y = view.Y + (view.Height - height - (scale < 1f ? 0 : offset.Y)) / 2;

        return new Rectangle(x, y, width, height);
    }

    /// <summary>
    ///     The place of an image of <paramref name="image" /> in the view on the screen, and the part of it inside the clip of
    ///     the parents (the scroll view). It reads the clip again, as a draw does. Internal for the tests.
    /// </summary>
    internal (Rectangle Target, Rectangle Shown) DrawArea(Point image)
    {
        UpdateClipRect();

        var target = Fit(image, FrameOffset, ScreenBounds);

        return (target, Rectangle.Intersect(target, ClipRect));
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (!Visible || Texture is not { } texture)
            return;

        var (target, shown) = DrawArea(new Point(texture.Width, texture.Height));

        if (shown.IsEmpty)
            return;

        //the part of the image that shows, when the scroll view cuts the portrait; a cached frame is a region of an atlas
        var (actual, region) = texture is CachedTexture2D { AtlasRegion: { } atlas }
            ? (atlas.Atlas, atlas.SourceRect)
            : (texture, new Rectangle(0, 0, texture.Width, texture.Height));
        var scaleX = region.Width / (float)target.Width;
        var scaleY = region.Height / (float)target.Height;
        var source = new Rectangle(
            region.X + (int)((shown.X - target.X) * scaleX),
            region.Y + (int)((shown.Y - target.Y) * scaleY),
            Math.Max(1, (int)(shown.Width * scaleX)),
            Math.Max(1, (int)(shown.Height * scaleY)));

        spriteBatch.Draw(actual, shown, source, Color.White);
    }

    public override void Dispose()
    {
        Release();
        base.Dispose();
    }

    private void Release()
    {
        if (Owns)
            Texture?.Dispose();

        Texture = null;
        Frame = null;
        Owns = false;
        FrameSource = null;
    }
}
