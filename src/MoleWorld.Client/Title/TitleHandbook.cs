using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using System.Text.Json;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

internal sealed class TitleHandbook
{
    internal static readonly Rect Viewport = new(0, 120, 1024, 648);
    private readonly record struct Link(Rect Bounds, int Target);
    private readonly Link[] links;
    private readonly string[] tiles;
    private readonly int tileHeight;
    private int focus = -1;
    internal ManorListScroll List { get; } = new(Viewport);
    internal int Scroll => (int)List.Offset;

    internal TitleHandbook(ManorContent content)
    {
        using var document = JsonDocument.Parse(content.Data("TitleHelpText"));
        var root = document.RootElement;
        tileHeight = root.GetProperty("tileHeight").GetInt32();
        List.SetContentLength(root.GetProperty("height").GetInt32());
        List.PointerScrolled = () => focus = -1;
        tiles = root.GetProperty("tiles").EnumerateArray().Select(tile => tile.GetString()!).ToArray();
        links = root.GetProperty("links").EnumerateArray().Select(link =>
            new Link(new Rect(link.GetProperty("x").GetInt32(), link.GetProperty("y").GetInt32(),
                link.GetProperty("w").GetInt32(), link.GetProperty("h").GetInt32()),
                link.GetProperty("target").GetInt32())).ToArray();
    }

    internal void Reset() => ScrollTo(0);

    private void ScrollTo(int offset)
    {
        List.ScrollTo(offset);
        focus = -1;
    }

    internal void Tap(Vector2 point)
    {
        if (!ManorHud.Inside(Viewport, point)) return;
        var local = new Vector2(point.X - Viewport.X, point.Y - Viewport.Y + Scroll);
        foreach (var link in links)
            if (ManorHud.Inside(link.Bounds, local)) { ScrollTo(link.Target); return; }
    }

    internal bool Key(KeyCode key)
    {
        switch (key)
        {
            case KeyCode.Home: ScrollTo(0); break;
            case KeyCode.End: focus = -1; List.ScrollToEnd(); break;
            case KeyCode.Up: ScrollTo(Scroll - 48); break;
            case KeyCode.Down: ScrollTo(Scroll + 48); break;
            case KeyCode.Prior: ScrollTo(Scroll - Viewport.Height); break;
            case KeyCode.Next: ScrollTo(Scroll + Viewport.Height); break;
            case KeyCode.Tab when links.Length > 0:
                focus = (focus + 1) % links.Length;
                var rect = links[focus].Bounds;
                List.Reveal(rect.Y, rect.Y + rect.Height);
                break;
            case KeyCode.Return or KeyCode.Space when focus >= 0: ScrollTo(links[focus].Target); break;
            default: return false;
        }
        return true;
    }

    internal void Draw(DrawingContext graphics, ManorContent content) => List.Draw(graphics, g => DrawContents(g, content));

    private void DrawContents(DrawingContext graphics, ManorContent content)
    {
        int lastTile = Math.Min(tiles.Length - 1, (Scroll + Viewport.Height - 1) / tileHeight);
        for (int i = Scroll / tileHeight; i <= lastTile; i++)
            graphics.DrawImage(content.Picture(tiles[i]), Viewport.X, Viewport.Y + i * tileHeight);
        if (focus >= 0)
        {
            var rect = links[focus].Bounds;
            graphics.SetColor(ManorHud.Ink);
            graphics.DrawRect(Viewport.X + rect.X - 1, Viewport.Y + rect.Y - 1, rect.Width + 2, rect.Height + 2);
        }
    }
}
