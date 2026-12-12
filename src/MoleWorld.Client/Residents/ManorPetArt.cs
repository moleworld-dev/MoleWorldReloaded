using WindEngine.Graphics.Drawing;
using System.Text.Json;
using MoleWorld.Client.Animation;
using WindEngine;

namespace MoleWorld.Client.Residents;

internal sealed class ManorPetArt
{
    private sealed record Motion(string Sheet, string Metadata, int Action, int Greeting, Rect Bounds);
    private readonly Dictionary<int, Motion> motions = [];
    private readonly Dictionary<string, ASpriteSheet> sheets = [];
    private readonly ManorContent content;

    internal ManorPetArt(ManorContent content)
    {
        this.content = content;
        using var document = JsonDocument.Parse(content.Data("Scenery_pet_catalog"));
        foreach (var p in document.RootElement.EnumerateObject())
        {
            var m = p.Value;
            var b = m.GetProperty("bounds");
            int action = m.GetProperty("action").GetInt32();
            motions.Add(int.Parse(p.Name, System.Globalization.CultureInfo.InvariantCulture), new(
                m.GetProperty("sheet").GetString()!, m.GetProperty("metadata").GetString()!, action,
                m.TryGetProperty("greeting", out var greet) ? greet.GetInt32() : action,
                new(b[0].GetInt32(), b[1].GetInt32(), b[2].GetInt32(), b[3].GetInt32())));
        }
    }

    private ASpriteSheet Load(Motion m)
    {
        if (sheets.TryGetValue(m.Sheet, out var sheet)) return sheet;
        using var source = new MemoryStream(content.Data("Scenery_" + m.Metadata), false);
        return sheets[m.Sheet] = ASpriteSheet.Load(source, content.Picture("Scenery_" + m.Sheet));
    }

    internal bool DrawPreview(DrawingContext g, int itemId, Rect area, double seconds)
    {
        if (!motions.TryGetValue(itemId, out var m)) return false;
        var b = m.Bounds;
        float scale = Math.Min(1, Math.Min(area.Width / (float)b.Width, area.Height / (float)b.Height));
        float x = area.X + area.Width * .5f - (b.X + b.Width * .5f) * scale;
        float y = area.Y + area.Height * .5f - (b.Y + b.Height * .5f) * scale;
        Load(m).Draw(g, m.Action, seconds, x, y, scale);
        return true;
    }

    internal (int Width, int Height) FrameSize(int id, bool greeting, double seconds)
    {
        var motion = motions[id];
        var frame = Load(motion).FrameBounds(greeting ? motion.Greeting : motion.Action, seconds, loop: !greeting);
        return (frame.Width, frame.Height);
    }
    internal double GreetingDuration(int id) => Load(motions[id]).DurationSeconds(motions[id].Greeting);
    internal void DrawWorld(DrawingContext g, int id, float x, float y, bool flip, bool greeting, double seconds)
    {
        var motion = motions[id];
        Load(motion).Draw(g, greeting ? motion.Greeting : motion.Action, seconds, x, y, 1, flip, !greeting);
    }
}
