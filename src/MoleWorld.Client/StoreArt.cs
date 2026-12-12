using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using System.Text;
using System.Text.Json;
using MoleWorld.Client.Animation;
using WindEngine;

namespace MoleWorld.Client;

internal sealed class StoreArt
{
    private readonly Dictionary<string, Rect> frames;
    private readonly Image sheet;
    internal readonly string[] Names;
    internal readonly Dictionary<string, string> LockText;
    internal readonly ASpriteSheet Animation;

    internal StoreArt(ManorContent content)
    {
        using var doc = JsonDocument.Parse(content.Data("StoreFrameData"));
        var root = doc.RootElement;
        Names = root.GetProperty("names").EnumerateArray().Select(value => value.GetString()!).ToArray();
        LockText = root.GetProperty("locks").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!);
        frames = root.GetProperty("frames").EnumerateObject().ToDictionary(p => p.Name, p =>
            new Rect(p.Value[0].GetInt32(), p.Value[1].GetInt32(), p.Value[2].GetInt32(), p.Value[3].GetInt32()));
        sheet = content.Picture("StoreAtlas");
        using var metadata = new MemoryStream(Encoding.UTF8.GetBytes(root.GetProperty("animation").GetRawText()));
        Animation = ASpriteSheet.Load(metadata, sheet);
    }

    internal Rect Draw(DrawingContext g, string name, int centerX, int centerY, float sx = 1, float sy = 1)
    {
        var r = frames[name];
        int w = (int)MathF.Round(sx * r.Width), h = (int)MathF.Round(sy * r.Height);
        var dest = new Rect(centerX - w / 2, centerY - h / 2, w, h);
        g.DrawImage(sheet, dest, r);
        return dest;
    }

    internal int Height(string frame) => frames[frame].Height;
    internal int Width(string frame) => frames[frame].Width;
}
