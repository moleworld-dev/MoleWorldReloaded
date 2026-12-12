using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine;

namespace MoleWorld.Client;

internal static class ArcadeBackdrop
{
    internal const int Width = 1024, Height = 768;
    internal static readonly Color PauseShade = new(0, 0, 0, 160);

    internal static void Fill(DrawingContext g, Rect bounds, Color color)
    {
        g.PushState();
        g.SetColor(color);
        g.FillRect(bounds);
        g.PopState();
    }

    // The source spans the central playfield in x. Only scenery strips are reflected into the surround.
    internal static void Extend(DrawingContext g, Image image, Rect source, Rect bounds, Rect viewport,
        Range? leftBand = null, Range? rightBand = null, bool rotated = false)
    {
        int right = viewport.X + viewport.Width, bottom = viewport.Y + viewport.Height;
        int lowerY = bounds.Y + bounds.Height;
        int edgeRows = Math.Min(64, source.Height);
        g.PushState();
        try
        {
            g.SetColorizeImages(false);
            if (viewport.X < 0)
                Column(leftBand ?? (0..Math.Min(128, source.Width)), viewport.X, -viewport.X, reflected: true);
            if (right > Width)
                Column(rightBand ?? (^Math.Min(128, source.Width)..), Width, right - Width, reflected: true);
            Column(.., 0, Width, reflected: false);
        }
        finally { g.PopState(); }

        void Column(Range band, int x, int width, bool reflected)
        {
            var (start, count) = band.GetOffsetAndLength(source.Width);
            if (reflected)
                Strip(0, source.Height, bounds.Y, bounds.Height, false);
            if (bounds.Y == 0 && viewport.Y < 0)
                Strip(0, edgeRows, viewport.Y, -viewport.Y, true);
            if (lowerY == Height && bottom > Height)
                Strip(source.Height - edgeRows, edgeRows, Height, bottom - Height, true);

            void Strip(int startRow, int rows, int y, int height, bool reflectedY)
            {
                int sx = rotated ? source.Width - start - count : start;
                int sy = rotated ? source.Height - startRow - rows : startRow;
                int columns = count;
                // A stretched atlas crop can otherwise sample the transparent padding at the seam.
                if (width > columns) InsetAtlasEdge(source.Width, ref sx, ref columns);
                if (height > rows) InsetAtlasEdge(source.Height, ref sy, ref rows);
                var region = new Rect(source.X + sx, source.Y + sy, columns, rows);
                var transform = Transform2D.Identity;
                transform.M00 = (float)width / columns * (reflected != rotated ? -1 : 1);
                transform.M11 = (float)height / rows * (reflectedY != rotated ? -1 : 1);
                g.DrawImageMatrix(image, ref transform, region, x + width / 2f, y + height / 2f);
            }
        }
    }

    private static void InsetAtlasEdge(int available, ref int start, ref int length)
    {
        if (length <= 2) return;
        int end = Math.Min(available - 1, start + length);
        start = Math.Max(1, start);
        length = end - start;
    }
}
