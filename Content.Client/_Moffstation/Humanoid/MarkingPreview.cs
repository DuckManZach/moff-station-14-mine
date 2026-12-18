using System.Numerics;
using JetBrains.Annotations;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._Moffstation.Humanoid;

/// Draws sprite frames stacked bottom to top, each in its own color, zoomed by whole pixels onto a part of the frame.
public sealed class MarkingPreview : Control
{
    private readonly List<(Texture Texture, Color Color)> _layers = new();
    private UIBox2? _crop;

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        if (_layers.Count == 0)
            return;

        var frame = Vector2.Zero;
        foreach (var (texture, _) in _layers)
        {
            frame = Vector2.Max(frame, texture.Size);
        }

        var crop = _crop ?? UIBox2.FromDimensions(Vector2.Zero, frame);
        var scale = MathF.Max(1f, MathF.Floor(MathF.Min(PixelSize.X / crop.Width, PixelSize.Y / crop.Height)));
        var origin = (PixelSize - crop.Size * scale) / 2 - crop.TopLeft * scale;

        foreach (var (texture, color) in _layers)
        {
            // Smaller frames sit centered in the largest one.
            var offset = (frame - texture.Size) / 2;
            var topLeft = Vector2.Max(crop.TopLeft - offset, Vector2.Zero);
            var bottomRight = Vector2.Min(crop.BottomRight - offset, texture.Size);
            if (topLeft.X >= bottomRight.X || topLeft.Y >= bottomRight.Y)
                continue;

            var region = new UIBox2(topLeft, bottomRight);
            var drawn = UIBox2.FromDimensions(origin + (topLeft + offset) * scale, region.Size * scale);
            handle.DrawTextureRectRegion(texture, drawn, region, color);
        }
    }

    /// Sets the layers, and the part of the frame to zoom onto, in frame pixels; null shows the whole frame.
    [PublicAPI]
    public void SetLayers(IEnumerable<(Texture Texture, Color Color)> layers, UIBox2? crop)
    {
        _layers.Clear();
        _layers.AddRange(layers);
        _crop = crop;
    }
}
