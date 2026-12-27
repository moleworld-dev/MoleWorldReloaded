using WindEngine.Graphics.Drawing;
using Vector2 = System.Numerics.Vector2;
using WindEngine.UI.Controls;
using WindEngine.UI.Layout;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Fonts;

namespace MoleWorld.Client;

internal sealed partial class ManorHud(FontCatalog fonts, ManorContent content) : IDisposable
{
    private readonly Dictionary<int, TrueTypeFont> sizes = [];
    internal static readonly Color Ink = new(81, 45, 28), Cream = new(255, 246, 211),
        Brown = new(108, 59, 28), Orange = new(246, 164, 58);
    internal static bool Inside(Rect r, Vector2 p) =>
        p.X >= r.X && p.Y >= r.Y && p.X < r.X + r.Width && p.Y < r.Y + r.Height;

    internal static Rect CanvasBounds(DrawingContext g) =>
        new(-(int)g.TransX, -(int)g.TransY,
            g.DestImage?.GetWidth() ?? ManorApp.Width, g.DestImage?.GetHeight() ?? ManorApp.Height);

    internal static void ShadeViewport(DrawingContext g, Color tint)
    {
        // The scene target's origin is translated to keep the 1024 × 768 panel centered.
        var bounds = CanvasBounds(g);
        g.ColorizeImages = false;
        g.Color = tint;
        g.FillRect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
    }

    internal TrueTypeFont Font(int size)
    {
        if (!sizes.TryGetValue(size, out var font)) sizes.Add(size, font = fonts.Create(Math.Max(1, size)));
        return font;
    }

    internal string Format(FormattableString message) => content.Format(message);
    internal int TextWidth(string text, int size) => Font(size).StringWidth(content.Text(text));
    internal int LineHeight(int size) => Font(size).GetLineSpacing();

    internal void Text(DrawingContext g, string text, float x, float top, int size, Color color)
        => LiteralText(g, content.Text(text), x, top, size, color);

    internal void LiteralText(DrawingContext g, string text, float x, float top, int size, Color color)
    {
        var font = Font(size);
        g.Font = font; g.Color = color;
        g.DrawString(text, (int)x, (int)top + font.GetAscent());
    }

    private readonly UiLabelNode paragraph = new()
    {
        Wrapping = UiTextWrapping.Wrap, VerticalAlignment = UiVerticalAlignment.Top
    };

    internal int FitWrappedText(string localized, Rect box, int preferredSize)
    {
        // Shape the full paragraph at the width used by Wrap, before the UI applies its line cap.
        for (int size = preferredSize; size > 12; --size)
        {
            var font = Font(size);
            int step = Math.Max(font.GetLineSpacing(), font.GetHeight());
            var layout = font.LayoutText(localized, box.Width, wrap: true, lineSpacing: step);
            if (layout.Height <= box.Height && layout.Lines.Count * step <= box.Height) return size;
        }

        return Math.Min(12, preferredSize);
    }

    internal void Wrap(DrawingContext g, string text, Rect box, int size, Color color, int? lineSpacing = null,
        UiHorizontalAlignment alignment = UiHorizontalAlignment.Left, bool literal = false)
    {
        if (string.IsNullOrEmpty(text) || box.Width <= 0 || box.Height <= 0) return;
        if (!literal) text = content.Text(text);
        var font = Font(size);
        int step = lineSpacing ?? font.GetLineSpacing();
        g.PushState();
        g.ClipRect(box);
        if (step < font.GetHeight())
        {
            // Some retail panels deliberately pack baselines tighter than the font's line box.
            g.Font = font;
            g.Color = color;
            g.WriteWordWrapped(box, text, step, alignment == UiHorizontalAlignment.Center ? 0 : -1);
        }
        else
        {
            paragraph.Font = font;
            paragraph.Text = text;
            paragraph.TextColor = color;
            paragraph.HorizontalAlignment = alignment;
            paragraph.LineSpacing = step - font.GetHeight();
            paragraph.MaxLines = 1 + (box.Height - 1) / Math.Max(1, step);
            paragraph.Arrange(new(box.X, box.Y, box.Width, box.Height));
            paragraph.DrawTree(g);
        }
        g.PopState();
    }

    internal static void Panel(DrawingContext g, Rect r, Color edge, Color fill)
    {
        Round(g, r.X, r.Y + 3, r.Width, r.Height, new Color(75, 44, 27, 130));
        Round(g, r.X, r.Y, r.Width, r.Height, edge);
        Round(g, r.X + 2, r.Y + 2, r.Width - 4, r.Height - 4, fill);
    }

    private static void Round(DrawingContext g, int x, int y, int w, int h, Color color)
    {
        g.Color = color;
        g.FillRect(x + 6, y, w - 12, h);
        g.FillRect(x + 3, y + 2, 3, h - 4); g.FillRect(x + w - 6, y + 2, 3, h - 4);
        g.FillRect(x + 1, y + 4, 2, h - 8); g.FillRect(x + w - 3, y + 4, 2, h - 8);
        g.FillRect(x, y + 6, 1, h - 12); g.FillRect(x + w - 1, y + 6, 1, h - 12);
    }

    internal void Button(DrawingContext g, Rect r, string label, bool primary = false, bool literal = false)
    {
        Panel(g, r, Brown, primary ? Orange : Cream);
        ButtonLabel(g, r, label, literal);
    }

    internal void ButtonLabel(DrawingContext g, Rect r, string label, bool literal)
    {
        int size = r.Height >= 60 ? 28 : 19;
        if (!literal) label = content.Text(label);
        while (size > 10 && Font(size).StringWidth(label) > r.Width - 18) size--;
        LiteralText(g, label, r.X + (r.Width - Font(size).StringWidth(label)) * .5f,
            r.Y + (r.Height - LineHeight(size)) * .5f, size, Ink);
    }


    public void Dispose()
    {
        village?.Dispose();
        foreach (var font in sizes.Values) font.Dispose();
        sizes.Clear();
    }
}
