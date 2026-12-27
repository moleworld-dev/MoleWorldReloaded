using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Graphics.Drawing;
using WindEngine.Input;

namespace MoleWorld.Client.Tasks;

// Reopened seasonal pages use the same input and message layer in both books.
internal abstract class FestivalReplay
{
    internal ResidentMessageBox? Prompt { get; private set; }
    private Action<FarmGame, DateTimeOffset>? onConfirm, onDecline;
    internal abstract object ControlState(FarmGame game);
    internal abstract void Draw(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, DateTimeOffset now);
    internal abstract IEnumerable<QuestControl> Controls(FarmGame game, Func<DateTimeOffset> clock, Action close);
    internal abstract QuestBookAction Key(KeyCode key, FarmGame game, DateTimeOffset now, Action close);

    protected void Notice(string text, Action<FarmGame, DateTimeOffset>? acknowledge = null)
    {
        Prompt = ResidentMessageBox.Notice(text, acknowledge == null ? 1f : 1.2f);
        onConfirm = acknowledge;
        onDecline = null;
    }

    protected void Confirm(string text, Action<FarmGame, DateTimeOffset> accept,
        Action<FarmGame, DateTimeOffset>? decline = null)
    {
        Prompt = ResidentMessageBox.Confirm(text);
        onConfirm = accept;
        onDecline = decline;
    }

    internal void Answer(bool accepted, FarmGame game, DateTimeOffset now)
    {
        var callback = accepted || Prompt is { IsNotice: true } ? onConfirm : onDecline;
        onConfirm = onDecline = null;
        Prompt = null;
        callback?.Invoke(game, now);
    }

    protected static void Label(DrawingContext g, ManorHud hud, string text, int x, int y, int size, int width, Color ink)
    {
        while (size > 12 && hud.TextWidth(text, size) > width) --size;
        hud.Text(g, text, x - hud.TextWidth(text, size) / 2, y - hud.LineHeight(size) / 2, size, ink);
    }

    protected static void Picture(DrawingContext g, ManorContent content, string name, int x, int y, int width, int height)
    {
        var image = content.Picture(name);
        float scale = Math.Min(width / (float)image.Width, height / (float)image.Height);
        int w = (int)MathF.Round(image.Width * scale), h = (int)MathF.Round(image.Height * scale);
        g.DrawImage(image, x - w / 2, y - h / 2, w, h);
    }

    protected static void Item(DrawingContext g, ManorContent content, int id, int x, int y, int width, int height)
    {
        if ((content.Catalog.Icon(id) ?? content.Catalog.World(id)) is not {} art) return;
        float scale = Math.Min(width / (float)art.Source.Width, height / (float)art.Source.Height);
        int w = (int)MathF.Round(art.Source.Width * scale), h = (int)MathF.Round(art.Source.Height * scale);
        art.Draw(g, content, new(x - w / 2, y - h / 2, w, h));
    }

    protected static void Plaque(DrawingContext g, ManorHud hud, ManorContent content, Rect r, string title, bool selected = false)
    {
        g.DrawImage(content.Picture("DivineActionBoard"), r.X, r.Y, r.Width, r.Height);
        Label(g, hud, title, r.X + r.Width / 2, r.Y + r.Height / 2 - 1, 22, r.Width - 29,
            selected ? new(155,54,16) : ManorHud.Brown);
        if (selected) Picture(g, content, "FriendsVisitorStar", r.X + 7, r.Y + r.Height / 2, 32, 32);
    }

    protected static void DrawProgress(DrawingContext g, ManorContent content, Rect r, int amount, int goal)
    {
        var bar = content.Picture("WaterTower_progressbar");
        g.DrawImage(content.Picture("WaterTower_progressbarback"), r.X, r.Y, r.Width, r.Height);
        int filled = (int)(r.Width * (long)Math.Clamp(amount, 0, goal) / goal);
        if (filled == 0) return;
        g.PushState();
        g.ClipRect(new(r.X, r.Y, filled, r.Height));
        g.DrawImage(bar, r.X, r.Y, r.Width, r.Height);
        g.PopState();
    }
}
