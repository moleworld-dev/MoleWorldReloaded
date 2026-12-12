using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using System.Text.Json;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.WashRoom;

/// <summary>左左右右, the single endless round in the original washroom building.</summary>
public sealed partial class WashRoomGame
{
    private enum Screen { Guide, Records, Playing, Paused, Mistake, Result, Closed }
    internal sealed class Visitor(bool girl, int path, float y)
    {
        public bool Girl { get; } = girl;
        public float Y { get; private set; } = y;
        public float X { get; private set; } = 512;
        public bool? Right { get; private set; }
        public float Scale { get; private set; } = .3f + .7f * (y - 88) / 480;

        public bool Walk(float seconds, bool facingRight)
        {
            float perspective = .3f + .7f * (Y - 88) / 480;
            float distance = 220 * perspective * seconds;
            if (Right is null)
            {
                if (Y >= 568) { Right = facingRight; return false; }
                // The original left bend is near the horizon, the right bend closer to the doors.
                if (path < 0 && Y is >= 92 and <= 218)
                {
                    X = 512 - (Y - 92) * (218 - Y) / 126 * (3.4f + perspective);
                    distance *= .8f;
                }
                else if (path > 0 && Y is >= 218 and <= 528)
                {
                    X = 512 + (Y - 218) * (528 - Y) / 310 * (1.6f + perspective);
                    distance *= .8f;
                }
                Y += distance;
                Scale = .3f + .7f * (Y - 88) / 480;
                return false;
            }
            if (X is <= 80 or >= 960) return true;
            bool right = Right.Value;
            if (right ? X < 780 : X > 240)
                X += (right ? 3 : -3) * distance;
            else
            {
                float step = distance * 2.1f;
                X += right ? step : -step;
                Y -= step * 130 / (right ? 180 : 160);
            }
            return false;
        }
    }
    private readonly List<Visitor> queue = [];
    private readonly Vector2[] boats = new Vector2[3];
    private readonly Dictionary<string, Rect> frames;
    private readonly Image atlas;
    private readonly Random random;
    private readonly int[] records;
    private TimedArcadeUi? ArcadeUi;
    private Screen screen;
    private bool facingRight, naturalEnd, exitPauseSelected;
    private int bias;
    private float feedbackTime, failureTime, countPulse;
    private bool feedbackRight, failedAtRight, secondFace;
    private const float FailureDuration = .5f + .05f + .06f + .05f + .05f + 1;
    internal bool ShowingMistake => screen == Screen.Mistake;
    public bool HasPlayed { get; private set; }
    public bool IsClosed => screen == Screen.Closed;
    public bool IsResult => screen == Screen.Result;
    internal bool IsPaused => screen == Screen.Paused;
    public int People { get; private set; }
    public int ClearedStage => naturalEnd && People > 0 ? 1 : 0;
    internal bool IslandEntry { get; set; }
    internal bool Practice { get; set; }
    public int RewardXp => People switch { <= 20 => 5 * People, <= 40 => 6 * People - 20, <= 60 => 7 * People - 60, <= 80 => 8 * People - 120, _ => 12 * People - 440 };
    public int RewardCoins => People * (People switch { <= 20 => 2, <= 40 => 3, <= 60 => 4, <= 80 => 5, _ => 6 });
    public double Elapsed { get; private set; }
    public event Action<int>? Sound;
    public static WashRoomGame Load(Stream data, Image atlas, IReadOnlyList<int> records, int? seed = null) => new(data, atlas, records, seed);
    private WashRoomGame(Stream data, Image atlas, IReadOnlyList<int> scores, int? seed)
    {
        using var doc = JsonDocument.Parse(data);
        frames = doc.RootElement.EnumerateObject().ToDictionary(e => e.Name, e => new Rect(e.Value[0].GetInt32(),
            e.Value[1].GetInt32(), e.Value[2].GetInt32(), e.Value[3].GetInt32()));
        this.atlas = atlas;
        records = scores.ToArray();
        random = seed is int s ? new(s) : new();
        float firstBoat = Random.Shared.NextSingle();
        for (int i = 0; i < boats.Length; i++)
            boats[i] = new(firstBoat + i * (.1f + Random.Shared.NextSingle() * .1f),
                1 - (.925f + Random.Shared.NextSingle() * .01f));
    }
    private void Spawn()
    {
        bool girl = random.NextDouble() > .5 + .15 * bias;
        bias += girl ? 1 : -1;
        double lane = random.NextDouble();
        queue.Add(new(girl, lane <= .25 ? -1 : lane >= .75 ? 1 : 0, 88 + random.NextSingle() * 34 - 17));
    }
    public void Confirm()
    {
        if (screen is Screen.Guide or Screen.Records)
        {
            Sound?.Invoke(36);
            screen = Screen.Playing;
            HasPlayed = true;
            Spawn();
        }
        else if (screen == Screen.Paused) screen = exitPauseSelected ? Screen.Closed : Screen.Playing;
        else if (screen == Screen.Result) ConfirmResult();
    }
    public void Back()
    {
        switch (screen)
        {
            case Screen.Playing: exitPauseSelected = false; screen = Screen.Paused; break;
            case Screen.Paused: screen = Screen.Playing; break;
            case Screen.Result: CloseResult(); break;
            case Screen.Guide:
            case Screen.Records: Sound?.Invoke(38); screen = Screen.Closed; break;
        }
    }
    public void Direct(bool right)
    {
        if (screen != Screen.Playing || facingRight == right) return;
        facingRight = right;
        Sound?.Invoke(151);
    }

    internal void SelectSide(bool right)
    {
        if (screen == Screen.Paused) exitPauseSelected = right;
        else if (screen == Screen.Playing) Direct(right);
        else SelectGuideTab(right);
    }

    internal int ControlState => (int)screen;

    private static Rect PauseButton(Rect view) => new(view.X + 10, view.Y + 10, 55, 55);

    internal IEnumerable<(Rect Bounds, string Label, Action Activate)> Controls(Rect view)
    {
        if (screen is Screen.Guide or Screen.Records)
        {
            yield return (ResultCloseBounds(view), IslandEntry ? "返回岛上" : "返回庄园", Back);
            yield return (GuideTab, "玩法说明", () => SelectGuideTab(false));
            yield return (RecordTab, "最高纪录", () => SelectGuideTab(true));
            yield return (StartSign, "开始指挥", Confirm);
        }
        else if (screen == Screen.Result)
        {
            foreach (var button in ResultControls(view)) yield return button;
        }
        else if (screen == Screen.Paused)
        {
            yield return (new(365, 423, 134, 72), "继续", () => screen = Screen.Playing);
            yield return (new(525, 423, 134, 72), "退出", () => screen = Screen.Closed);
        }
        else if (screen == Screen.Playing)
        {
            yield return (PauseButton(view), "暂停", Back);
            yield return (new(view.X, 100, 512 - view.X, view.Y + view.Height - 100), "指向左边", () => Direct(false));
            yield return (new(512, 100, view.X + view.Width - 512, view.Y + view.Height - 100), "指向右边", () => Direct(true));
        }
    }

    public void Tap(Vector2 p)
    {
        foreach (var control in Controls(new(0, 0, 1024, 768)))
        {
            if (!ManorHud.Inside(control.Bounds, p)) continue;
            control.Activate();
            return;
        }
    }
    public void Update(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds <= 0) return;
        double left = Math.Min(seconds, 1);
        while (left > 0)
        {
            float dt = (float)Math.Min(left, 1d / 60);
            left -= dt;
            if (screen == Screen.Result) { AdvanceResult(dt); continue; }
            if (screen == Screen.Mistake)
            {
                failureTime -= dt;
                if (failureTime <= 0) { naturalEnd = true; screen = Screen.Result; Sound?.Invoke(155); }
                continue;
            }
            if (screen != Screen.Playing) continue;
            Elapsed += dt;
            countPulse = Math.Max(0, countPulse - dt);
            if (feedbackTime > 0)
            {
                feedbackTime -= dt;
                if (feedbackTime <= 0) secondFace = Random.Shared.Next(2) == 1;
            }
            int capped = Math.Min(People, 40);
            float speed = 1 + capped / 40f;
            float gap = 220 * (.715f - capped / 80f) * speed;
            int capacity = (int)(20 * Math.Clamp(capped / 80f, .2f, .3f));
            if (queue.Count == 0 || queue.Count <= capacity && queue[^1].Y - 88 >= gap) Spawn();
            for (int i = 0; i < queue.Count; i++)
            {
                var v = queue[i];
                if (!v.Walk(dt * speed, facingRight)) continue;
                if (v.Right != v.Girl)
                {
                    screen = Screen.Mistake;
                    failureTime = FailureDuration;
                    failedAtRight = v.Right == true;
                    queue.RemoveAt(i);
                    Sound?.Invoke(154);
                    break;
                }
                People++;
                countPulse = .3f;
                if (feedbackTime <= 0)
                {
                    feedbackTime = .75f;
                    feedbackRight = v.Girl;
                    Sound?.Invoke(feedbackRight ? 153 : 152);
                }
                queue.RemoveAt(i--);
            }
        }
    }

    private void Sprite(DrawingContext g, string key, float x, float y, float scale = 1, bool flip = false, float clockwise = 0)
    {
        var matrix = Transform2D.Identity;
        matrix.M00 = flip ? -scale : scale;
        matrix.M11 = scale;
        if (clockwise != 0) matrix.RotateDeg(-clockwise);
        g.DrawImageMatrix(atlas, ref matrix, frames[key], x, y);
    }

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent content, Rect view, Rect controlsViewport)
    {
        if (screen is Screen.Guide or Screen.Records) { DrawGuide(g, hud, content, view, controlsViewport); return; }
        if (screen == Screen.Result) { DrawResult(g, hud, content, view, controlsViewport); return; }
        g.SetColorizeImages(false);
        float mistakeAge = ShowingMistake ? FailureDuration - failureTime : 0;
        int shake = (int)MathF.Round(ShakeOffset(mistakeAge));
        g.PushState();
        if (shake != 0)
        {
            DrawBeach(g, view);
            g.Translate(0, shake);
        }
        DrawBeach(g, view);
        DrawBoats(g, view);
        foreach (var v in queue.OrderBy(actor => actor.Y))
        {
            int frame = 1 + (int)(Elapsed * 8) % (v.Girl ? 6 : 4);
            string key = v.Girl ? $"girl{frame}" : $"boy{frame}";
            Sprite(g, key, BeachX(v.X, view), v.Y - frames[key].Height * v.Scale / 2, v.Scale);
        }
        Sprite(g, ShowingMistake ? "finishCommander" : "leftCommander", 512, 691.2f, flip: ShowingMistake ? failedAtRight : facingRight);
        if (ShowingMistake) DrawMistake(g, view, mistakeAge);
        Sprite(g, "maleRoom", BeachX(100, view), 468);
        Sprite(g, "femaleRoom", BeachX(924, view), 468);
        if (feedbackTime > 0) DrawDoorFace(g, view);
        DrawCounters(g, hud, content, controlsViewport);
        var ui = ArcadeUi ??= new(content);
        if (screen == Screen.Paused)
            ui.DrawPause(g, 1024, 768, true, exitPauseSelected ? 1 : 0, view);
        else if (screen == Screen.Playing)
        {
            Rect pause = PauseButton(controlsViewport);
            Sprite(g, "mg_buttonpause", pause.X + pause.Width * .5f, pause.Y + pause.Height * .5f);
        }
        g.PopState();
    }
}
