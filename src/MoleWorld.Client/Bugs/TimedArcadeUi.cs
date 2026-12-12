using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using System.Text.Json;
using WindEngine;

namespace MoleWorld.Client;

/// <summary>iPad LevelChooseLayer, AchivementLayer and MiniBase share one logical 1024脳768 canvas.</summary>
internal sealed partial class TimedArcadeUi
{
    private readonly ManorContent content;
    internal static string Format(TimedArcadeUi? ui, FormattableString message) => ui?.content.Format(message) ?? message.ToString();
    private readonly Image sheet;
    private readonly Dictionary<string, Rect> frames = new(StringComparer.Ordinal);
    private readonly string required, total, poor, gains;
    private static readonly Color FrameColor = new(239, 170, 66);

    internal TimedArcadeUi(ManorContent content)
    {
        this.content = content;
        sheet = content.Picture("TimedArcadeAtlas");
        using var data = JsonDocument.Parse(content.Data("TimedArcadeFrames"));
        var root = data.RootElement;
        foreach (var entry in root.GetProperty("frames").EnumerateObject())
        {
            var f = entry.Value;
            frames.Add(entry.Name, new(f[0].GetInt32(), f[1].GetInt32(), f[2].GetInt32(), f[3].GetInt32()));
        }
        var strings = root.GetProperty("strings");
        required = strings.GetProperty("REQUIRES_LEVEL").GetString()!;
        total = strings.GetProperty("TOTAL").GetString()!;
        poor = strings.GetProperty("POOR_MESSAGE").GetString()!;
        gains = strings.GetProperty("GAINS").GetString()!;
    }

    private static Rect Destination(int w, int h, float x, float y, float width, float height)
    {
        float s = Math.Min(w / 1024f, h / 768f);
        int left = (int)MathF.Round((w - 1024 * s) / 2 + x * s), top = (int)MathF.Round((h - 768 * s) / 2 + y * s);
        return new(left, top, (int)MathF.Round(width * s), (int)MathF.Round(height * s));
    }

    internal void DrawSprite(DrawingContext g, int w, int h, string name, float cx, float cy, float scale = 1, bool mirror = false)
    {
        if (name == "storebottom_1")
        {
            var image = content.Picture("IpadStoreBottomStrip");
            g.DrawImage(image, Destination(w,h,cx-image.Width*scale/2,cy-image.Height*scale/2,image.Width*scale,image.Height*scale), new Rect(0,0,image.Width,image.Height));
            return;
        }
        var r = frames[name];
        g.DrawImageMirror(sheet, Destination(w,h,cx-r.Width*scale/2,cy-r.Height*scale/2,r.Width*scale,r.Height*scale), r, mirror);
    }

    internal void DrawLock(DrawingContext g, Rect bounds) => g.DrawImage(sheet, bounds, frames["storeitemback_2"]);

    private static (float Top, float Height) FrameStrip(int gameId, bool result) => (gameId, result) switch
    {
        (_, false) => (365, 343),
        (3, true) => (186, 413),
        (5, true) => (768 - 180 - 459 * .9f, 459 * .9f),
        _ => (0, 0)
    };

    internal static Rect FrameCloseBounds(Rect view) => new(view.X + view.Width - 79, view.Y + 10, 69, 69);
    internal static Rect FrameConfirmBounds(Rect view) => new(view.X + view.Width - 132, view.Y + view.Height - 62, 122, 52);

    internal void DrawFrame(DrawingContext g, int w, int h, int gameId, bool result, bool practice=false, Rect? viewport = null,
        Rect? controlsViewport = null)
    {
        Rect view = viewport ?? new(0, 0, 1024, 768);
        Rect controls = controlsViewport ?? view;
        g.SetColorizeImages(false);
        g.SetColor(FrameColor);
        g.FillRect(Destination(w,h,view.X,view.Y,view.Width,view.Height));
        void Native(string name, float x,float y,float width,float height)
        {
            var pic = content.Picture(name);
            g.DrawImage(pic,Destination(w,h,x,y,width,height),new Rect(0,0,pic.Width,pic.Height));
        }
        Native("IpadStoreBack",view.X,view.Y,view.Width,121);
        var (stripTop, stripHeight) = FrameStrip(gameId, result);
        if (stripHeight > 0 && !(result && gameId == 3))
            Native("IpadStoreBottomStrip", view.X - .1f * view.Width, stripTop, 1.2f * view.Width, stripHeight);
        if (gameId == 8)
        {
            var title = content.Picture("WashRoomTitle");
            Native("WashRoomTitle", 512 - title.Width / 2f, view.Y + 100 - title.Height, title.Width, title.Height);
        }
        else
        {
            string title = "game_name_" + gameId;
            DrawSprite(g,w,h,title,512,100-frames[title].Height/2f);
        }
        Rect close = FrameCloseBounds(controls);
        Native("IpadButtonClose", close.X, close.Y, close.Width, close.Height);
        if (result && !practice)
        {
            Rect confirm = FrameConfirmBounds(controls);
            DrawSprite(g, w, h, "buttonconfirm1", confirm.X + confirm.Width * .5f, confirm.Y + confirm.Height * .5f);
        }
    }

    internal void DrawSurround(DrawingContext g, Rect viewport, int gameId, bool result)
    {
        ArcadeBackdrop.Fill(g, viewport, FrameColor);
        var top = content.Picture("IpadStoreBack");
        ArcadeBackdrop.Extend(g, top, new(0, 0, top.Width, top.Height), new(0, 0, 1024, 121), viewport);

        var (y, height) = FrameStrip(gameId, result);
        if (height == 0) return;
        var strip = content.Picture("IpadStoreBottomStrip");
        g.PushState();
        g.SetColorizeImages(false);
        g.DrawImage(strip, new Rect(viewport.X, (int)MathF.Round(y), viewport.Width, (int)MathF.Round(height)),
            new Rect(0, 0, strip.Width, strip.Height));
        g.PopState();
    }
}
