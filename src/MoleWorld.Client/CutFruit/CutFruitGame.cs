using WindEngine.Graphics.Imaging;
using System.Text.Json;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.CutFruit;

public sealed partial class CutFruitGame
{
    public bool Practice { get; set; }
    public bool ConfirmedReward { get; private set; }
    internal TimedArcadeUi? ArcadeUi { get; set; }
    private readonly ArcadeGallery gallery = new();
    private readonly ArcadeControls controls;
    public bool IsPaused { get; private set; }
    internal bool IsChoosing => phase == Phase.Select;
    private enum Phase { Select, Playing, Result, Closed }
    private ArcadeControlScreen ControlScreen => phase switch
    {
        Phase.Select => ArcadeControlScreen.Choose,
        Phase.Playing => IsPaused ? ArcadeControlScreen.Pause : ArcadeControlScreen.Play,
        Phase.Result => Practice ? ArcadeControlScreen.PracticeResult : ArcadeControlScreen.Result,
        _ => ArcadeControlScreen.None
    };
    private sealed record Stage(int RequiredLevel, int Seconds, int MinFruits, int MaxFruits,
        int GroupChance, float XpPerHit, int Bronze, int Silver, int[] Kinds, int[] Weights);
    private static readonly Stage[] Stages =
    [
        new(3,30,2,3,60,1f,5,21, [2,0,3,1],       [25,25,25,25]),
        new(4,45,3,3,38,1.5f,6,25,[2,4,1,3,8],     [20,20,20,20,20]),
        new(5,60,4,5,75,1.4f,10,40,[2,5,6,4,3,1,8],[15,15,15,15,10,10,20]),
        new(6,60,5,6,80,1.4f,13,52,[5,6,4,7,3,1,8],[15,15,10,15,15,15,15]),
        new(7,50,5,7,75,2f,9,36, [5,6,4,7,3,1,8], [15,15,10,10,15,15,20])
    ];
    private static readonly int[] Requirements = Stages.Select(stage => stage.RequiredLevel).ToArray();
    private static readonly int[] GoldThresholds = [43, 48, 84, 104, 72];
    private sealed class Fruit(int kind, Vector2 position, Vector2 speed, float gravity, float spin)
    {
        public readonly int Kind = kind;
        public Vector2 Position = position, Speed = speed;
        public float Gravity = gravity;
        public readonly float Spin = spin;
        public float Angle, Age;
        public float SliceAge = -1;
        public float SliceDirection = 1;
        public float HalfOffset;
    }
    private sealed record Splash(int Kind, string Frame, Vector2 Position, double Started, double Duration);
    private sealed record Flash(Vector2 Position,float Angle,float Scale,double Started);
    private readonly List<Splash> splashes = [];
    private readonly List<Flash> flashes = [];
    private readonly double[] earnedStarAt = [double.NaN,double.NaN,double.NaN];
    private double scorePulse, comboUntil, extraUntil;
    private Vector2 comboAt, extraAt;
    private int extraValue, comboCount, bladeType = 1;

    private readonly Dictionary<string, Rect> frames;
    private readonly string[] names;
    private readonly Image atlas;
    private readonly int manorLevel;
    private readonly Random random;
    private readonly List<Fruit> fruit = [];
    private readonly List<(Vector2 Pos, double Time)> trail = [];
    private Phase phase;
    private int selected, pendingFruits;
    private double clock, secondsLeft, untilThrow, messageTime;
    private double resultStartedAt;
    private string message = "";
    private Vector2 pointer = new(512, 350);
    private bool dragging, keyboard, started;
    private int streak;

    private CutFruitGame(Image atlas, Dictionary<string, Rect> frames, string[] names, int manorLevel, int? seed)
    {
        controls = new(Back, Confirm, () => Finish(false));
        this.atlas = atlas;
        this.frames = frames;
        this.names = names;
        this.manorLevel = manorLevel;
        random = seed.HasValue ? new Random(seed.Value) : new Random();
    }

    public bool IsClosed => phase == Phase.Closed;
    public bool IsResult => phase == Phase.Result;
    public bool HasPlayed => started;
    public bool CompletedRound { get; private set; }
    public int HitCount { get; private set; }
    public int RewardXp => IsClosed && !CompletedRound ? 0 : (int)(HitCount * Stages[selected].XpPerHit);
    public int RewardCoins => 0;
    public int MissCount { get; private set; }
    public int StageNumber => selected + 1;
    public int ClearedStage { get; private set; }
    public double SecondsLeft => secondsLeft;
    internal IEnumerable<(int Kind,Vector2 At)> Targets => fruit.Where(f=>f.SliceAge<0).Select(f=>(f.Kind,f.Position));
    public event Action<int>? Sound;

    public static CutFruitGame Load(Stream metadata, Image atlas, int? seed = null, int manorLevel = 1)
    {
        using JsonDocument data = JsonDocument.Parse(metadata);
        var root = data.RootElement;
        var frames = root.GetProperty("frames").EnumerateObject().ToDictionary(p => p.Name, p =>
            new Rect(p.Value[0].GetInt32(), p.Value[1].GetInt32(), p.Value[2].GetInt32(), p.Value[3].GetInt32()));
        string[] names = root.GetProperty("levels").EnumerateArray().Select(s => s.GetString()!).ToArray();
        return new CutFruitGame(atlas, frames, names, manorLevel, seed);
    }

    private void Start()
    {
        Stage stage = Stages[selected];
        if (manorLevel < stage.RequiredLevel)
        {
            message = TimedArcadeUi.Format(ArcadeUi, $"庄园达到 Lv.{stage.RequiredLevel} 开放");
            messageTime = 2;
            return;
        }
        CancelMenuPointer();
        Sound?.Invoke(36);
        phase = Phase.Playing;
        started = true;
        secondsLeft = stage.Seconds;
        messageTime = 0;
        NewWave();
    }

    private void NewWave()
    {
        Stage s = Stages[selected];
        int count = s.MinFruits == s.MaxFruits ? s.MinFruits : random.Next(s.MinFruits, s.MaxFruits);
        if (random.Next(100) <= s.GroupChance)
        {
            for (int i = count - 1; i >= 0; i--) Throw(512 - 80 * (count / 2) + (80 + random.Next(40)) * i);
            Sound?.Invoke(46);
        }
        else
        {
            pendingFruits = count - 1;
            ThrowSingle();
            untilThrow = 1;
        }
    }

    private void ThrowSingle()
    {
        int offset = random.Next(392);
        Throw(512 + (random.Next(2) == 0 ? -offset : offset));
        Sound?.Invoke(46);
    }

    private void Throw(float x)
    {
        Stage s = Stages[selected];
        int roll = random.Next(100), sum = 0, idx = 0;
        for (; idx < s.Kinds.Length - 1; idx++)
        {
            sum += s.Weights[idx];
            if (roll <= sum) break;
        }
        float t = random.Next(200, 300) / 200f;
        float height = random.Next(584, 768), gravity = 2 * height / (t * t);
        float vy = -gravity * t;
        int sign = x < 1024f / 3 ? 1 : x > 2048f / 3 ? -1 : random.Next(2) == 1 ? 1 : -1;
        float vx = random.Next(Math.Max(1,(int)(-vy / 1.75f) / 6)) * sign;
        fruit.Add(new(s.Kinds[idx], new(x,868),new(vx,vy),gravity,(1 + random.NextSingle()) * 120));
        if (s.Kinds[idx] == 8) Sound?.Invoke(47);
    }

    public void Update(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds <= 0 || IsClosed || IsPaused) return;
        double remaining = Math.Min(1, seconds);
        while (remaining > 0)
        {
            float dt = (float)Math.Min(remaining, 1.0 / 60);
            remaining -= dt;
            clock += dt;
            messageTime -= dt;
            trail.RemoveAll(t => clock - t.Time > .16);
            splashes.RemoveAll(p => clock-p.Started >= p.Duration);
            flashes.RemoveAll(p => clock-p.Started >= .3);
            if (phase != Phase.Playing) continue;
            int before = (int)Math.Ceiling(secondsLeft);
            secondsLeft = Math.Max(0, secondsLeft - dt);
            int after = (int)Math.Ceiling(secondsLeft);
            if (after < before && after <= 6) Sound?.Invoke(after == 0 ? 65 : 64);
            if (secondsLeft <= 0) { Finish(completedRound: true); continue; }
            UpdateFlight(dt);
        }
    }

    private void UpdateFlight(float dt)
    {
        if (pendingFruits > 0 && (untilThrow -= dt) <= 0)
        {
            ThrowSingle();
            pendingFruits--;
            untilThrow = 1;
        }
        for (int i = fruit.Count - 1; i >= 0; i--)
        {
            Fruit f = fruit[i];
            f.Age += dt;
            if (f.Kind != 8 || f.SliceAge < 0)
            {
                f.Speed.Y += f.Gravity * dt;
                f.Position += f.Speed * dt;
                f.Angle += dt * f.Spin;
            }
            if (f.SliceAge >= 0)
            {
                f.SliceAge += dt;
                if (f.Kind != 8 && f.SliceAge >= 4f/24 && f.SliceAge - dt < 4f/24)
                {
                    f.Gravity *= 2;
                    f.Speed.Y = 0;
                    f.Speed.X *= 2;
                }
            }
            if (f.Position.Y <= 868 && (f.Kind != 8 || f.SliceAge < 0 || f.SliceAge < 5f/24)) continue;
            if (f.SliceAge < 0 && f.Kind != 8)
            {
                MissCount++;
                streak = 0;
                Sound?.Invoke(51);
            }
            fruit.RemoveAt(i);
        }
        if (fruit.Count == 0 && pendingFruits == 0) NewWave();
    }

    private static Vector2 Local(float x, float y, int width, int height)
    {
        float scale = Math.Max(.0001f, Math.Min(width / 1024f, height / 768f));
        return new((x - (width - scale * 1024) / 2) / scale, (y - (height - scale * 768) / 2) / scale);
    }

    public void Press(float x, float y, int width, int height)
    {
        Vector2 p = Local(x, y, width, height);
        if (p.X < 0 || p.Y < 0 || p.X >= 1024 || p.Y >= 768) return;
        keyboard = false;
        if (controls.Press(p, ControlScreen)) return;
        if (phase == Phase.Select)
        {
            gallery.Begin(p, Stages.Length, width, height);
            return;
        }
        if (phase != Phase.Playing || IsPaused) return;
        dragging = true;
        pointer = p;
        bladeType = random.Next(1,6);
        trail.Clear();
        trail.Add((p, clock));
    }

    public void Move(float x, float y, int width, int height)
    {
        Vector2 p = Local(x, y, width, height);
        if (controls.Move(p)) return;
        if (phase == Phase.Select) { gallery.Move(p); return; }
        if (phase != Phase.Playing || IsPaused || !dragging) return;
        p = Vector2.Clamp(p, Vector2.Zero, new(1024, 768));
        if (Vector2.DistanceSquared(pointer, p) < 1) return;
        SliceAt(p);
        pointer = p;
        trail.Add((p, clock));
        if (trail.Count > 50) trail.RemoveAt(0);
    }

    public void Release(float x, float y, int width, int height)
    {
        Vector2 p = Local(x, y, width, height);
        if (controls.Release(p, ControlScreen)) return;
        if (phase == Phase.Select)
        {
            int index = gallery.End(p, Stages.Length);
            if (index >= 0 && manorLevel >= Stages[index].RequiredLevel) { selected = index; Start(); }
            return;
        }
        Move(x, y, width, height);
        dragging = false;
    }

    internal void CancelMenuPointer()
    {
        controls.Cancel();
        gallery.Cancel();
    }

    public void Aim(float dx, float dy)
    {
        if (phase != Phase.Playing || IsPaused) return;
        keyboard = true;
        pointer = Vector2.Clamp(pointer + new Vector2(dx, dy), Vector2.Zero, new(1024, 768));
    }

    internal void ChooseRelative(int delta)
    {
        if (IsPaused) { controls.MovePauseFocus(delta); return; }
        if (!IsChoosing) return;
        keyboard = true;
        selected = Math.Clamp(selected + Math.Sign(delta), 0, Stages.Length - 1);
        gallery.Reveal(selected, Stages.Length);
    }

    public void Confirm()
    {
        if (IsPaused) { controls.ActivatePauseFocus(); return; }
        if (IsResult) { ConfirmedReward = !Practice; Sound?.Invoke(Practice ? 38 : 37); phase = Phase.Closed; return; }
        if (phase == Phase.Select) { Start(); return; }
        if (phase != Phase.Playing) return;
        keyboard = true;
        Vector2 from = pointer - new Vector2(80, -12), to = pointer + new Vector2(80, -12);
        trail.Clear();
        trail.Add((from, clock));
        trail.Add((to, clock));
        for (int i=1; i<=16 && phase == Phase.Playing; i++) SliceAt(Vector2.Lerp(from,to,i/16f));
    }

    public void Back()
    {
        CancelMenuPointer();
        if (phase == Phase.Playing) { IsPaused = !IsPaused; controls.SetPaused(IsPaused); dragging = false; trail.Clear(); }
        else { Sound?.Invoke(38); phase = Phase.Closed; }
    }

    private void Finish(bool completedRound)
    {
        CompletedRound = completedRound;
        // CaculateReward first lights a star at the stage's first hit threshold.
        ClearedStage = completedRound && RewardXp > 0 ? StageNumber : 0;
        phase = completedRound ? Phase.Result : Phase.Closed;
        resultStartedAt = clock;
        IsPaused = false;
        dragging = false;
        trail.Clear();
    }

    private void SliceAt(Vector2 point)
    {
        int sliced = 0, lastKind = 0;
        // TouchTrailLayer.checkLists visits frontmost sprites first, once per moved touch sample.
        for (int i=fruit.Count-1; i>=0; i--)
        {
            Fruit f = fruit[i];
            if (f.SliceAge >= 0) continue;
            Rect body = frames[Whole[f.Kind]];
            Vector2 offset = point - f.Position;
            if (Math.Abs(offset.X) > body.Width / 2 || Math.Abs(offset.Y) > body.Height / 2) continue;
            f.SliceAge = 0;
            flashes.Add(new(f.Position,random.NextSingle()*360,2+random.NextSingle(),clock));
            if (f.Kind == 8)
            {
                secondsLeft = Math.Max(0,secondsLeft - 5);
                streak = 0;
                ShowExtra(-5,f.Position);
                Sound?.Invoke(50);
                if (secondsLeft <= 0) { Sound?.Invoke(65); Finish(completedRound:true); break; }
                continue;
            }
            HitCount++;
            sliced++;
            lastKind = f.Kind;
            f.SliceDirection = random.Next(2) == 0 ? -1 : 1;
            f.HalfOffset = 10 + random.Next(20);
            splashes.Add(new(f.Kind,"fruiteffect" + random.Next(1,3),f.Position,clock,2+random.NextDouble()));
            scorePulse = clock+.3;
            var stage = Stages[selected];
            int star = HitCount == stage.Bronze ? 0 : HitCount == stage.Silver ? 1 :
                HitCount == GoldThresholds[selected] ? 2 : -1;
            if (star >= 0) earnedStarAt[star] = clock;
            if (++streak >= 2)
            {
                comboCount = streak;
                comboAt = f.Position;
                comboUntil = clock+.5;
            }
            if (streak % 5 == 0)
            {
                secondsLeft += 2;
                ShowExtra(2,f.Position-new Vector2(0,60));
                Sound?.Invoke(streak < 10 ? random.Next(53,55) : 55);
            }
        }
        if (sliced > 0) Sound?.Invoke(sliced > 1 ? 49 : lastKind is 3 or 4 ? 52 : 48);
    }

    private void ShowExtra(int amount,Vector2 position)
    {
        extraValue = amount;
        extraAt = position;
        extraUntil = clock+.5;
    }

    private static readonly string[] Whole = Enumerable.Range(1, 8).Select(i => $"fruit{i}_1").Append("bomb1").ToArray();
}
