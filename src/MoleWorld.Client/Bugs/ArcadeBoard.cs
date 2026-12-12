using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using System.Text.Json;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

/// <summary>Shared iPad stage selector, timer, controls and settlement for the table games.</summary>
public abstract partial class ArcadeBoard
{
    public bool Practice { get; set; }
    public bool ConfirmedReward { get; private set; }
    protected static void BoardDigits(Canvas c, int value, float left, float top)
    {
        foreach (char digit in value.ToString(System.Globalization.CultureInfo.InvariantCulture))
        {
            c.Sprite("clock_" + digit, left + 12, top + 12);
            left += 24;
        }
    }

    protected enum Screen { Choose, Playing, Result, Closed }
    protected readonly record struct Level(int Required, int Seconds, string Name, string Picture, int First, int Second, int Third);
    protected readonly record struct Layout(float S, float X, float Y)
    {
        public static Layout Fit(int w, int h)
        {
            float scale = Math.Max(.0001f, Math.Min(w / 1024f, h / 768f));
            return new(scale, (w - 1024 * scale) / 2, (h - 768 * scale) / 2);
        }
        public Vector2 Local(float x, float y) => new((x - X) / S, (y - Y) / S);
    }

    protected sealed class Canvas(DrawingContext g, Image texture, Dictionary<string, Rect> rects,
        Layout l, Action<string, float, float, int, Color> text)
    {
        public static readonly Color Ink = new(70, 40, 24), Cream = new(255, 240, 206);
        public void Sprite(string key, float x, float y, float scale = 1, float degrees = 0, bool flip = false, Color? tint = null)
        {
            float rad = degrees * MathF.PI / 180, c = MathF.Cos(rad) * l.S * scale, s = MathF.Sin(rad) * l.S * scale;
            Transform2D t = Transform2D.Identity;
            t.M00 = flip ? -c : c; t.M01 = -s; t.M10 = flip ? -s : s; t.M11 = c;
            if (tint is { } color) { g.SetColorizeImages(true); g.SetColor(color); }
            g.DrawImageMatrix(texture, ref t, rects[key], l.X + x * l.S, l.Y + y * l.S);
            if (tint.HasValue) g.SetColorizeImages(false);
        }
        public void Text(string value, float x, float y, int size, Color color) =>
            text(value, l.X + x * l.S, l.Y + y * l.S, Math.Max(1, (int)MathF.Round(size * l.S)), color);
        public void Box(float x, float y, float w, float h, Color color)
        {
            g.SetColor(color);
            g.FillRect((int)(l.X + x * l.S), (int)(l.Y + y * l.S), (int)(w * l.S), (int)(h * l.S));
        }
        public void Button(float x, float y, float w, float h, string label)
        {
            Box(x, y + 4, w, h, Ink); Box(x, y, w, h, new Color(129, 79, 46)); Box(x + 3, y + 3, w - 6, h - 6, new Color(243, 209, 150));
            Text(label, x + (w - label.Length * 24) / 2, y + (h - 25) / 2, 24, Ink);
        }
    }

    private readonly int manorLevel;
    private readonly Image atlas;
    protected readonly Dictionary<string, Rect> Frames;
    protected readonly Random Random;
    private readonly Level[] levels;
    private readonly string background;
    private readonly int gameId;
    private readonly int[] requirements;
    private readonly ArcadeGallery gallery = new();
    private readonly ArcadeControls controls;
    internal TimedArcadeUi? ArcadeUi { get; set; }
    public bool IsPaused { get; private set; }
    private bool holding, keyboard;
    protected Screen Current { get; private set; }
    protected Vector2 Pointer = new(512, 384);
    protected double Clock { get; private set; }
    public int StageNumber { get; private set; } = 1;
    protected Level Stage => levels[StageNumber - 1];
    public bool IsClosed => Current == Screen.Closed;
    public bool IsResult => Current == Screen.Result;
    public bool IsChoosing => Current == Screen.Choose;
    private ArcadeControlScreen ControlScreen => Current switch
    {
        Screen.Choose => ArcadeControlScreen.Choose,
        Screen.Playing => IsPaused ? ArcadeControlScreen.Pause : ArcadeControlScreen.Play,
        Screen.Result => Practice ? ArcadeControlScreen.PracticeResult : ArcadeControlScreen.Result,
        _ => ArcadeControlScreen.None
    };
    public bool HasPlayed { get; private set; }
    public bool CompletedRound { get; private set; }
    public int ClearedStage { get; private set; }
    public int HitCount { get; protected set; }
    public int RewardXp { get; protected set; }
    public int RewardCoins { get; protected set; }
    public double SecondsLeft { get; private set; }
    public event Action<int>? Sound;
    protected void Play(int sound) => Sound?.Invoke(sound);
    protected int Rating => Score >= Stage.Third ? 3 : Score >= Stage.Second ? 2 : Score >= Stage.First ? 1 : 0;
    protected abstract int Score { get; }
    protected abstract string Hud { get; }
    protected abstract string Summary { get; }
    protected abstract void StartRound();
    protected abstract void Step(float dt);
    protected abstract void Hit(Vector2 where);
    protected abstract void Paint(Canvas c);
    protected virtual void PaintCounters(Canvas c)
    {
        c.Box(18, 14, 355, 57, new Color(61, 39, 28, 218));
        c.Text(TimedArcadeUi.Format(ArcadeUi, $"{(int)Math.Ceiling(SecondsLeft)} 秒     {Hud}"), 32, 25, 26, Canvas.Cream);
    }
    protected virtual bool InputOnRelease => false;
    protected virtual void Settle(bool naturalEnd) { }

    protected ArcadeBoard(Stream metadata, Image atlas, int? seed, int manorLevel, string title, string background, Level[] levels)
    {
        this.atlas = atlas;
        controls = new(Back, Confirm, () => Finish(false));
        this.manorLevel = manorLevel;
        gameId = this is Mining.MiningGame ? 3 : this is Plow.PlowGame ? 4 : 2;
        requirements = levels.Select(l => l.Required).ToArray();
        this.background = background;
        this.levels = levels;
        Random = seed.HasValue ? new(seed.Value) : new();
        using var doc = JsonDocument.Parse(metadata);
        Frames = doc.RootElement.EnumerateObject().ToDictionary(e => e.Name, e => new Rect(e.Value[0].GetInt32(),
            e.Value[1].GetInt32(), e.Value[2].GetInt32(), e.Value[3].GetInt32()));
    }
    private void Start()
    {
        if (manorLevel < Stage.Required) return;
        CancelMenuPointer();
        Play(36);
        Current = Screen.Playing;
        HasPlayed = true;
        SecondsLeft = Stage.Seconds;
        StartRound();
    }
    protected void Finish(bool natural)
    {
        if (Current != Screen.Playing) return;
        CompletedRound = natural;
        Settle(natural);
        // The room reports the selected stage when the result has XP or coins, even with zero stars.
        ClearedStage = natural && (RewardXp > 0 || RewardCoins > 0) ? StageNumber : 0;
        Current = natural ? Screen.Result : Screen.Closed;
        resultStartedAt = Clock;
        IsPaused = false;
        holding = false;
    }
    private double resultStartedAt;
    public void Back()
    {
        CancelMenuPointer();
        if (Current == Screen.Playing) { IsPaused = !IsPaused; controls.SetPaused(IsPaused); holding = false; }
        else { Play(38); Current = Screen.Closed; }
    }
    public void Press(float x, float y, int width, int height)
    {
        var p = Layout.Fit(width, height).Local(x, y);
        if (p.X < 0 || p.X >= 1024 || p.Y < 0 || p.Y >= 768) return;
        keyboard = false;
        if (controls.Press(p, ControlScreen)) return;
        if (IsChoosing)
        {
            gallery.Begin(p, levels.Length, width, height);
            return;
        }
        if (Current != Screen.Playing || IsPaused) return;
        holding = true;
        Pointer = p;
        if (!InputOnRelease) Hit(p);
    }
    public void Release(float x, float y, int width, int height)
    {
        var p = Layout.Fit(width, height).Local(x, y);
        if (controls.Release(p, ControlScreen)) return;
        if (IsChoosing)
        {
            int index = gallery.End(p, levels.Length);
            if (index >= 0 && manorLevel >= levels[index].Required) { StageNumber = index + 1; Start(); }
            return;
        }
        if (!IsPaused && Current == Screen.Playing && holding && InputOnRelease) Hit(p);
        holding = false;
    }
    public void Move(float x, float y, int width, int height)
    {
        var p = Layout.Fit(width, height).Local(x, y);
        if (controls.Move(p)) return;
        if (IsChoosing) gallery.Move(p);
        if (holding) Pointer = p;
    }

    internal void CancelMenuPointer()
    {
        controls.Cancel();
        gallery.Cancel();
    }
    public void Aim(float dx, float dy)
    {
        keyboard = true;
        if (!IsPaused && Current == Screen.Playing) Pointer = Vector2.Clamp(Pointer + new Vector2(dx, dy), Vector2.Zero, new(1023, 767));
    }
    public void ChooseRelative(int delta)
    {
        if (IsPaused) { controls.MovePauseFocus(delta); return; }
        if (!IsChoosing) return;
        keyboard = true;
        StageNumber = Math.Clamp(StageNumber + delta, 1, levels.Length);
        gallery.Reveal(StageNumber-1,levels.Length);
    }
    public void Confirm()
    {
        if (IsPaused) { controls.ActivatePauseFocus(); return; }
        if (Current == Screen.Choose) Start();
        else if (IsResult) { ConfirmedReward = !Practice; Play(Practice ? 38 : 37); Current = Screen.Closed; }
        else if (Current == Screen.Playing) { keyboard = true; Hit(Pointer); }
    }
    public void Update(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds <= 0 || IsClosed || IsPaused) return;
        double left = Math.Min(seconds, 1);
        while (left > 0)
        {
            double dt = Math.Min(1.0 / 60, left);
            left -= dt;
            Clock += dt;
            if (Current != Screen.Playing) continue;
            int before = (int)Math.Ceiling(SecondsLeft);
            SecondsLeft = Math.Max(0, SecondsLeft - dt);
            int after = (int)Math.Ceiling(SecondsLeft);
            if (after < before && after <= 6) Play(after == 0 ? 65 : 64);
            Step((float)dt);
            AdvanceScoreStars((float)dt);
            if (SecondsLeft <= 0) Finish(true);
        }
    }
    public void Draw(DrawingContext g, int width, int height, Action<string, float, float, int, Color> text)
    {
        var l = Layout.Fit(width, height);
        if (width <= 0 || height <= 0 || IsClosed) return;
        g.PushState();
        try
        {
            g.SetColor(Canvas.Ink);
            g.FillRect(0, 0, width, height);
            g.ClipRect(l.X, l.Y, 1024 * l.S, 768 * l.S);
            g.SetColorizeImages(false);
            var c = new Canvas(g, atlas, Frames, l, text);
            if (IsChoosing)
            {
                ArcadeUi?.Choose(g,width,height,gameId,manorLevel,StageNumber-1,requirements,gallery,text);
                return;
            }
            if (IsResult)
            {
                ArcadeUi?.Result(g,width,height,gameId,Practice,Rating,RewardXp,RewardCoins,Clock-resultStartedAt,text,this as Mining.MiningGame);
                return;
            }
            c.Sprite(background, 512, 384);
            Paint(c);
            PaintCounters(c);
            DrawScoreStars(c);
            if (keyboard && !IsPaused)
            {
                c.Box(Pointer.X - 10, Pointer.Y, 20, 2, Canvas.Cream);
                c.Box(Pointer.X, Pointer.Y - 10, 2, 20, Canvas.Cream);
            }
            ArcadeUi?.DrawPause(g,width,height,IsPaused,controls.PauseFocus);
        }
        finally { g.PopState(); }
    }

    internal void DrawSurround(DrawingContext g, Rect viewport)
    {
        if (IsClosed) return;
        ArcadeBackdrop.Fill(g, viewport, Canvas.Ink);
        if (IsChoosing || IsResult)
        {
            ArcadeUi?.DrawSurround(g, viewport, gameId, IsResult);
            return;
        }

        // The bug board has a stone at the left edge. The plow board has a baked-in score panel there.
        Range left = gameId switch { 2 => 390..530, 4 => 0..12, _ => 0..192 };
        Range right = gameId == 3 ? ^56.. : ^96..;
        ArcadeBackdrop.Extend(g, atlas, Frames[background], new(0, 0, 1024, 768), viewport, left, right);
        if (IsPaused && ArcadeUi != null) ArcadeBackdrop.Fill(g, viewport, ArcadeBackdrop.PauseShade);
    }
}
