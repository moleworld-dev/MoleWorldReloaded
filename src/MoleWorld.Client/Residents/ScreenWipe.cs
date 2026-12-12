using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine.Graphics.Rendering;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Residents;

internal sealed class ScreenWipe : IDisposable
{
    private const float StampSpacing = 21;
    private readonly IGraphicsDriver driver;
    private readonly Rect bounds;
    private readonly int width, height, brushWidth, brushHeight;
    private readonly Vector2 pixelsPerScreenUnit, pixelsPerBrushPixel;
    private readonly int[] pixels;
    private readonly byte[] brushAlpha;
    private DeviceImage? texture;
    private Rect dirty;
    private int[] uploadPixels = [];
    private Vector2 previous;
    private bool dragging, disposed;

    internal ScreenWipe(IGraphicsDriver driver, Image pattern, Image brush, float scale, Vector2 center, float brushScale = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scale);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(brushScale);
        this.driver = driver;
        width = pattern.PixelWidth;
        height = pattern.PixelHeight;
        brushWidth = brush.PixelWidth;
        brushHeight = brush.PixelHeight;
        int screenWidth = Math.Max(1, (int)MathF.Round(pattern.Width * scale));
        int screenHeight = Math.Max(1, (int)MathF.Round(pattern.Height * scale));
        bounds = new((int)MathF.Round(center.X - screenWidth / 2f),
            (int)MathF.Round(center.Y - screenHeight / 2f), screenWidth, screenHeight);
        pixelsPerScreenUnit = new((float)width / screenWidth, (float)height / screenHeight);
        pixelsPerBrushPixel = pixelsPerScreenUnit * brushScale;

        pixels = new int[checked(width * height)];
        driver.GetImageData(pattern, pixels);
        var brushPixels = new int[checked(brushWidth * brushHeight)];
        driver.GetImageData(brush, brushPixels);
        brushAlpha = new byte[brushPixels.Length];
        for (int i = 0; i < brushPixels.Length; i++)
            brushAlpha[i] = (byte)(brushPixels[i] >>> 24);
        dirty = new(0, 0, width, height);
    }

    internal bool Press(Vector2 position)
    {
        if (disposed) return false;
        previous = position;
        dragging = true;
        return true;
    }

    internal void Move(Vector2 position)
    {
        if (!dragging) return;
        Vector2 delta = position - previous;
        float distance = delta.Length();
        if (!float.IsFinite(distance)) return;
        // ccTouchMoved samples from the previous position on each move event.
        if (distance > 1)
            for (float along = 0; along < MathF.Floor(distance); along += StampSpacing)
                Stamp(previous + delta * (along / distance));
        previous = position;
    }

    internal void Release(Vector2 position)
    {
        Move(position);
        Cancel();
    }

    internal void Cancel() => dragging = false;

    private void Stamp(Vector2 position)
    {
        Vector2 size = new Vector2(brushWidth, brushHeight) * pixelsPerBrushPixel;
        Vector2 topLeft = (position - new Vector2(bounds.X, bounds.Y)) * pixelsPerScreenUnit - size / 2;
        Vector2 bottomRight = topLeft + size;
        // Rasterize pixels whose centers lie under the brush.
        int x0 = Math.Clamp((int)MathF.Ceiling(topLeft.X - .5f), 0, width);
        int y0 = Math.Clamp((int)MathF.Ceiling(topLeft.Y - .5f), 0, height);
        int x1 = Math.Clamp((int)MathF.Ceiling(bottomRight.X - .5f), 0, width);
        int y1 = Math.Clamp((int)MathF.Ceiling(bottomRight.Y - .5f), 0, height);
        if (x0 == x1 || y0 == y1) return;

        bool changed = false;
        for (int y = y0; y < y1; y++)
        {
            int brushRow = Math.Min(brushHeight - 1, (int)((y + .5f - topLeft.Y) / pixelsPerBrushPixel.Y)) * brushWidth;
            for (int x = x0; x < x1; x++)
            {
                int brushColumn = Math.Min(brushWidth - 1, (int)((x + .5f - topLeft.X) / pixelsPerBrushPixel.X));
                int index = y * width + x;
                int oldAlpha = pixels[index] >>> 24;
                int newAlpha = oldAlpha * (255 - brushAlpha[brushRow + brushColumn]) / 255;
                if (newAlpha == oldAlpha) continue;
                pixels[index] = (pixels[index] & 0x00ff_ffff) | (newAlpha << 24);
                changed = true;
            }
        }
        if (changed)
        {
            var affected = new Rect(x0, y0, x1 - x0, y1 - y0);
            dirty = dirty.IsEmpty() ? affected : dirty.Union(affected);
        }
    }

    internal void Draw(DrawingContext graphics, float opacity = 1)
    {
        if (disposed || !(opacity > 0)) return;
        texture ??= driver.CreateImage(width, height);
        if (!dirty.IsEmpty())
        {
            if (dirty.Width == width && dirty.Height == height)
                driver.SetImageData(texture, pixels);
            else
            {
                int count = dirty.Width * dirty.Height;
                if (uploadPixels.Length < count) uploadPixels = new int[count];
                for (int y = 0; y < dirty.Height; y++)
                    pixels.AsSpan((dirty.Y + y) * width + dirty.X, dirty.Width)
                        .CopyTo(uploadPixels.AsSpan(y * dirty.Width));
                driver.SetImageData(texture, dirty, uploadPixels);
            }
            dirty = Rect.Empty;
        }

        graphics.PushState();
        try
        {
            graphics.SetDrawMode(DrawMode.Normal);
            graphics.SetColorizeImages(true);
            graphics.SetColor(new Color(255, 255, 255, (int)MathF.Round(Math.Min(opacity, 1) * 255)));
            graphics.DrawImage(texture, bounds.X, bounds.Y, bounds.Width, bounds.Height);
        }
        finally
        {
            graphics.PopState();
        }
    }

    public void Dispose()
    {
        disposed = true;
        Cancel();
        texture?.Dispose();
        texture = null;
    }
}
