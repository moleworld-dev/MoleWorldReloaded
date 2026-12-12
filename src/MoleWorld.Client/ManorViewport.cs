using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine;

namespace MoleWorld.Client;

internal readonly record struct ManorViewport(Rect View, Rect SafeArea, float ScaleX, int OffsetX)
{
    // Inverse of the scene's horizontal projection, in logical units after the engine viewport.
    internal System.Numerics.Matrix3x2 PointerTransform => new(1 / ScaleX, 0, 0, 1, -OffsetX / ScaleX, 0);
    internal bool HasProjection => ScaleX != 1 || OffsetX != 0;

    internal static ManorViewport Fit(Rect window, Rect safe)
    {
        int right = safe.X + safe.Width;
        if (safe.IsEmpty() || safe.X <= 0 && right >= ManorApp.Width)
            return new(window, safe, 1, 0);

        // The original fixed UI uses 0..1024. Keep it in the safe span even when an inset
        // reaches inside that span. The surrounding scene still uses the whole window.
        float scale = Math.Min(1, safe.Width / (float)ManorApp.Width);
        int offset = scale < 1 ? safe.X : Math.Clamp(0, safe.X, right - ManorApp.Width);
        int margin = Math.Max(window.Width, ManorApp.Width);
        int left = (int)Math.Clamp(Math.Floor((window.X - offset) / (double)scale), -margin, 0);
        int end = (int)Math.Clamp(Math.Ceiling((window.X + window.Width - offset) / (double)scale),
            ManorApp.Width, ManorApp.Width + (double)margin);
        return new(new Rect(left, window.Y, end - left, window.Height),
            new Rect(safe.X - offset, safe.Y, scale < 1 ? ManorApp.Width : safe.Width, safe.Height), scale, offset);
    }

    internal void Present(DrawingContext graphics, Image frame)
    {
        if (!HasProjection)
        {
            graphics.DrawImage(frame, View.X, View.Y);
            return;
        }

        graphics.Clear(Color.Black);
        graphics.PushState();
        graphics.Translate(OffsetX, 0);
        graphics.SetScale(ScaleX, 1, 0, 0);
        graphics.DrawImage(frame, View.X, View.Y);
        graphics.PopState();
    }
}
