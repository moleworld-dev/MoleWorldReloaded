using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using MoleWorld.Client.Animation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Residents;

internal readonly record struct NpcPose(ASpriteSheet Sheet, int Action, double Elapsed, bool Flip, bool CenteredAnchor,
    Vector2 DrawOffset = default, bool Loop = true)
{
    private Rect Bounds => Sheet.FrameBounds(Action, Elapsed, Flip, Loop);

    private Vector2 TouchAnchor(Rect bounds) => DrawOffset + new Vector2(
        bounds.X + (CenteredAnchor ? bounds.Width * .5f : 0),
        bounds.Y + bounds.Height * (CenteredAnchor ? .8f : 1));

    internal Vector2 TouchCenter(Vector2 foot)
    {
        var bounds = Bounds;
        return foot + TouchAnchor(bounds) - new Vector2(0, bounds.Height * .5f);
    }

    // Actor.checkAreaTouched tests the current sprite position and content size.
    internal bool Hit(Vector2 foot, Vector2 point)
    {
        var bounds = Bounds;
        return HitAtSpritePosition(bounds, foot + TouchAnchor(bounds), point);
    }

    internal static bool HitAtSpritePosition(Rect bounds, Vector2 position, Vector2 point)
    {
        if (bounds.Width == 0 || bounds.Height == 0) return false;
        Vector2 delta = point - position;
        return delta.X >= -(bounds.Width / 2) && delta.X <= bounds.Width - bounds.Width / 2 &&
            delta.Y >= -bounds.Height && delta.Y <= 0;
    }

    internal Vector2 PromptAnchor(Vector2 foot)
    {
        var frame = Bounds;
        // The prompt is a bottom-centred child at (20, 75) in its parent's bottom-left coordinates.
        return foot + DrawOffset + new Vector2(frame.X + 20, frame.Y + frame.Height - 75);
    }

    internal Rect ScreenBounds(Vector2 foot)
    {
        var bounds = Bounds;
        Vector2 origin = foot + DrawOffset;
        return new(bounds.X + (int)MathF.Floor(origin.X), bounds.Y + (int)MathF.Floor(origin.Y),
            bounds.Width + 1, bounds.Height + 1);
    }

    internal void Draw(DrawingContext graphics, Vector2 foot)
    {
        Vector2 origin = foot + DrawOffset;
        Sheet.Draw(graphics, Action, Elapsed, origin.X, origin.Y, flipX: Flip, loop: Loop);
    }
}

internal sealed record NpcPrompt(Image Image, double Started)
{
    internal static Vector2 Center(Vector2 bottom, Image image, double elapsed)
    {
        float rise = 3 * (float)(1 - Math.Abs(Math.Max(0, elapsed) % .8 - .4) / .4);
        return bottom - new Vector2(0, rise + image.Height * .4f);
    }

    internal static Rect Bounds(Vector2 center, Image image)
    {
        int width = (int)MathF.Round(image.Width * .8f), height = (int)MathF.Round(image.Height * .8f);
        return new((int)MathF.Round(center.X - width * .5f), (int)MathF.Round(center.Y - height * .5f), width, height);
    }
}

internal sealed partial class ResidentCrowd
{
    private void SetNpcPrompt(Walker actor, Image? image)
    {
        if (image == null) actor.Prompt = null;
        else if (actor.Prompt?.Image != image) actor.Prompt = new(image, clock);
    }

    private Vector2 NpcPromptCenter(Vector2 foot, NpcPose pose, NpcPrompt prompt)
    {
        double age = clock - prompt.Started;
        // BaseTask.pauseTask installs a new NpcPrompt on the one-shot sprite copy.
        if (!pose.Loop) age = Math.Min(age, pose.Elapsed);
        return NpcPrompt.Center(pose.PromptAnchor(foot), prompt.Image, age);
    }

    private void DrawNpc(DrawingContext g, Vector2 foot, NpcPose pose, NpcPrompt? prompt, Rect view)
    {
        if (pose.ScreenBounds(foot).Intersects(view)) pose.Draw(g, foot);
        if (prompt == null) return;
        var bounds = NpcPrompt.Bounds(NpcPromptCenter(foot, pose, prompt), prompt.Image);
        if (bounds.Intersects(view)) g.DrawImage(prompt.Image, bounds.X, bounds.Y, bounds.Width, bounds.Height);
    }
}
