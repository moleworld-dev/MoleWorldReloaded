using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using System.Text.Json;
using WindEngine;

namespace MoleWorld.Client.Animation;

public static class MoleActions
{
    public const int IdleFront = 0;
    public const int WalkFront = 2;
    public const int IdleBack = 4;
    public const int WalkBack = 6;
    public const int Build = 7;
    public const int Till = 11;
    public const int Water = 12;
    public const int Blow = 14;
}

/// <summary>Draws timed ASprite frames in source-pixel units from a shared texture.</summary>
public sealed class ASpriteSheet
{
    private readonly record struct Part(int Module, int X, int Y, int Flags);
    private readonly record struct Key(int Frame, int Ticks, int X, int Y, int Flags);
    private sealed record Clip(Key[] Keys, int Duration, int GroundX, int GroundY);

    private readonly Image atlas;
    private readonly Rect[] modules;
    private readonly Part[][] frames;
    private readonly Clip[] clips;
    private readonly int tickRate;

    private ASpriteSheet(Image atlas, Rect[] modules, Part[][] frames, Clip[] clips, int tickRate)
    {
        this.atlas = atlas;
        this.modules = modules;
        this.frames = frames;
        this.clips = clips;
        this.tickRate = tickRate;
    }

    public int ActionCount => clips.Length;
    public double DurationSeconds(int action) => (double)clips[action].Duration / tickRate;

    internal int FirstModuleHeight(int action)
    {
        var keys = clips[action].Keys;
        if (keys.Length == 0) return 0;
        var parts = frames[keys[0].Frame];
        return parts.Length == 0 ? 0 : modules[parts[0].Module].Height;
    }

    private Key CurrentKey(Clip clip, double seconds, bool loop)
    {
        double ticks = Math.Max(0, seconds) * tickRate;
        ticks = loop ? ticks % clip.Duration : Math.Min(ticks, clip.Duration - 1);
        foreach (var key in clip.Keys)
        {
            if (ticks < key.Ticks) return key;
            ticks -= key.Ticks;
        }
        return clip.Keys[^1];
    }

    internal (int Width, int Height) FrameSize(int action, double seconds)
    {
        var bounds = FrameBounds(action, seconds);
        return (bounds.Width, bounds.Height);
    }

    internal Rect FrameBounds(int action, double seconds, bool flipX = false, bool loop = true)
    {
        var clip = clips[action];
        if (clip.Duration == 0) return default;
        var key = CurrentKey(clip, seconds, loop);
        var parts = frames[key.Frame];
        if (parts.Length == 0) return default;
        int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
        foreach (var part in parts)
        {
            Rect region = modules[part.Module];
            bool rotated = ((key.Flags ^ part.Flags) & 4) != 0;
            int width = rotated ? region.Height : region.Width, height = rotated ? region.Width : region.Height;
            int x = (key.Flags & 1) != 0 ? -part.X - region.Width : part.X;
            int y = (key.Flags & 2) != 0 ? -part.Y - region.Height : part.Y;
            left = Math.Min(left, x); top = Math.Min(top, y);
            right = Math.Max(right, x + width); bottom = Math.Max(bottom, y + height);
        }
        int xOffset = key.X - clip.GroundX;
        int yOffset = key.Y - clip.GroundY;
        return new(flipX ? -right - xOffset : left + xOffset, top + yOffset, right - left, bottom - top);
    }

    public static ASpriteSheet Load(Stream metadata, Image atlas)
    {
        using JsonDocument document = JsonDocument.Parse(metadata);
        JsonElement root = document.RootElement;
        int rate = root.GetProperty("tickRate").GetInt32();
        if (rate <= 0) throw new InvalidDataException("An ASprite sheet requires a positive clock rate.");

        Rect[] modules = root.GetProperty("modules").EnumerateArray().Select(p =>
            new Rect(p[0].GetInt32(), p[1].GetInt32(), p[2].GetInt32(), p[3].GetInt32())).ToArray();
        Part[][] frames = root.GetProperty("frames").EnumerateArray().Select(f =>
            f.EnumerateArray().Select(p => new Part(p[0].GetInt32(), p[1].GetInt32(),
                p[2].GetInt32(), p[3].GetInt32())).ToArray()).ToArray();
        JsonElement grounds = root.GetProperty("grounds");
        Clip[] clips = root.GetProperty("actions").EnumerateArray().Select((a, index) =>
        {
            Key[] keys = a.EnumerateArray().Select(k => new Key(k[0].GetInt32(), k[1].GetInt32(),
                k[2].GetInt32(), k[3].GetInt32(), k[4].GetInt32())).ToArray();
            return new Clip(keys, keys.Sum(k => k.Ticks), grounds[index][0].GetInt32(), grounds[index][1].GetInt32());
        }).ToArray();
        return new ASpriteSheet(atlas, modules, frames, clips, rate);
    }

    /// <summary>Places the actor's ground point (or an effect's authored origin) at x, y.</summary>
    public void Draw(DrawingContext g, int action, double elapsedSeconds, float x, float y,
        float scale = 1, bool flipX = false, bool loop = true) =>
        Draw(g, action, elapsedSeconds, x, y, scale, flipX, loop, moduleBottomLeft: false);

    internal void DrawFromModuleBottomLeft(DrawingContext g, int action, double elapsedSeconds, float x, float y, float scale) =>
        Draw(g, action, elapsedSeconds, x, y, scale, flipX: false, loop: true, moduleBottomLeft: true);

    private void Draw(DrawingContext g, int action, double elapsedSeconds, float x, float y,
        float scale, bool flipX, bool loop, bool moduleBottomLeft)
    {
        Clip clip = clips[action];
        if (clip.Duration == 0 || scale <= 0) return;
        Key key = CurrentKey(clip, elapsedSeconds, loop);
        foreach (Part part in frames[key.Frame])
        {
            Rect src = modules[part.Module];
            int partX = (key.Flags & 1) != 0 ? -part.X - src.Width : part.X;
            int partY = (key.Flags & 2) != 0 ? -part.Y - src.Height : part.Y;
            int flags = key.Flags ^ part.Flags;
            bool rotated = (flags & 4) != 0;
            int width = rotated ? src.Height : src.Width;
            int height = rotated ? src.Width : src.Height;
            float cx = key.X + partX + width * .5f - (moduleBottomLeft ? 0 : clip.GroundX);
            float cy = key.Y + partY + height * .5f - (moduleBottomLeft ? height : clip.GroundY);
            float sx = (flags & 1) != 0 ? -scale : scale;
            float sy = (flags & 2) != 0 ? -scale : scale;
            float facing = flipX ? -1 : 1;
            Transform2D matrix = Transform2D.Identity;
            matrix.M00 = rotated ? 0 : sx * facing;
            matrix.M01 = rotated ? -sy * facing : 0;
            matrix.M10 = rotated ? sx : 0;
            matrix.M11 = rotated ? 0 : sy;
            g.DrawImageMatrix(atlas, ref matrix, src, x + cx * scale * facing, y + cy * scale);
        }
    }
}
