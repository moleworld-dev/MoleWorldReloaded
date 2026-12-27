using WindEngine.Input;
using WindEngine.Graphics.Imaging;
using System.Text.Json;
using WindEngine;
using WindEngine.Particles.Cocos;
using WindEngine.UI.Geometry;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Fishing;

public enum FishingSound { Start = 36, Menu = 37, Close = 38, Result = 64, Catch = 78, Hit = 79, Lose = 80, Gold = 81, CatchStars = 101 }

/// <summary>The original fishing pond runs in a 1024 by 768 iPad coordinate space.</summary>
public sealed partial class FishingGame
{
    private enum Phase { Selection, Ready, MovingBoat, Lowering, Waiting, Returning, Snagged, Finale, Result, Closed }

    internal sealed class Swimmer(int kind, Vector2 position, int direction)
    {
        private readonly record struct SwimCourse(Vector2 Start, Vector2 First, Vector2? Second, float Duration)
        {
            internal float EndTime => Second.HasValue ? 2 * Duration : Duration;

            internal Vector2 PositionAt(float time) => time <= Duration || Second is not { } end
                ? Vector2.Lerp(Start, First, Math.Min(1, time / Duration))
                : Vector2.Lerp(First, end, Math.Min(1, (time - Duration) / Duration));
        }

        private SwimCourse? course;
        private float swimAge;
        private int restingFrame;
        public int Kind { get; } = kind;
        public Vector2 Position = position;
        public int Direction = direction;
        public bool IsOrdinary => Kind < 3;
        public bool IsHazard => Kind >= 8;
        public bool TopAligned { get; init; }
        public bool Mirrored { get; private set; } = kind != 8 && direction > 0;
        public bool Swimming => course.HasValue;
        public float Scale => Kind switch { 0 => .8f, 2 => 1.2f, _ => 1 };

        public Vector2 PositionAt(float seconds) => course is { } swim ? swim.PositionAt(swimAge + seconds) : Position;

        public int Frame => Swimming ? (int)(swimAge * 6) % 3 : restingFrame;

        internal void StartSwim(Vector2 first, Vector2? second, float duration)
        {
            swimAge = 0;
            course = new(Position, first, second, Math.Max(1f / 60, duration));
        }

        internal void AdvanceSwim(float seconds)
        {
            if (course is not { } swim) return;
            Position = swim.PositionAt(swimAge += seconds);
            if (swimAge < swim.EndTime) return;
            restingFrame = Frame;
            course = null;
            Direction = -Direction;
            Mirrored = !Mirrored;
        }
    }

    // Original iPad speeds from FishingGame.initGameData. Crab and lobster use kinds 8 and 9.
    private static readonly int[] Speeds = [30, 40, 50, 80, 90, 100, 110, 0, 60, 70];
    private static readonly int[] Experience = [4, 8, 12, 50, 100, 150, 200];
    private static readonly int[] Weights = [1, 2, 3, 0, 0, 0, 0];
    private const float PondWidth = 1024, PondHeight = 768;
    private const int OrdinaryFishCount = 9;
    private const int HazardCount = 6;
    private const double BannerDuration = PondWidth / 60d;
    private const float Surface = 228;
    private const float BoatSpeed = 300;
    private const float HookSpeed = 500;
    private readonly Image atlas;
    private readonly Dictionary<string, Rect> frames;
    private readonly Random random;
    private ArcadeControls? controls;
    private readonly List<Swimmer> swimmers = [];
    private Phase phase;
    private float hookX = 498, hookY = Surface;
    private float aimX = 498, aimY = 493;
    private float castFromY = Surface;
    private double snaggedAt;
    private double clock, finaleTime, resultAge, goldWarningAt = double.NegativeInfinity;
    private double nextOrdinarySwim = 2;
    private double nextHazardSwim = 13.5; // setWastMove enables dispatch on its ninth 1.5-second tick.
    private Swimmer? rareFish;
    private bool goldAppeared, keyboardAim, retarget, paused, exitSelected, showPauseFocus;
    private int trophy = -1;
    private ParticleSystem? finaleBubbles;
    private readonly int[] catches = new int[7];
    internal TimedArcadeUi? ArcadeUi { get; set; }
    public bool Practice { get; set; }
    public bool FinishedRound { get; private set; }
    public IReadOnlyList<int> SpecialFishHistory { get; set; } = new int[4];
    public int[] CaughtSpecialFish => catches[3..];
    internal bool IsPaused => paused;
    internal bool IsChoosing => phase == Phase.Selection;
    internal bool CanCast => phase == Phase.Ready && !paused;
    internal float HookX => hookX;
    internal float HookY => hookY;
    internal IReadOnlyList<Swimmer> Swimmers => swimmers;
    internal double Elapsed => clock;
    private Swimmer? caught;

    private FishingGame(Dictionary<string, Rect> frames, Image atlas, Random random)
    {
        this.frames = frames;
        this.atlas = atlas;
        this.random = random;
        for (int school = 0; school < OrdinaryFishCount / 3; school++)
        {
            int direction = random.Next(2) == 0 ? -1 : 1;
            for (int kind = 0; kind < 3; kind++) swimmers.Add(SpawnOffscreen(kind, direction));
        }
        for (int i = 0; i < HazardCount; i++)
            swimmers.Add(SpawnOffscreen(i < 4 ? 8 : 9, random.Next(2) == 0 ? -1 : 1));
    }

    public bool IsClosed => phase == Phase.Closed;
    public event Action<FishingSound>? Sound;
    internal event Action? ResultOpened;
    public bool IsResult => phase == Phase.Result;
    private ArcadeControlScreen ControlScreen => phase switch
    {
        Phase.Selection => ArcadeControlScreen.Choose,
        Phase.Result => Practice ? ArcadeControlScreen.PracticeResult : ArcadeControlScreen.Result,
        Phase.Finale or Phase.Closed => ArcadeControlScreen.None,
        _ => paused ? ArcadeControlScreen.Pause : ArcadeControlScreen.Play
    };
    public int RewardXp { get; private set; }
    public int RewardCoins => 0; // The original FishingGame.caculateRewards initializes gainCoin to zero.
    public int CatchCount { get; private set; }
    public int Weight { get; private set; }
    public int Lives { get; private set; } = 3;

    public static FishingGame Load(Stream metadata, Image atlas, int? seed = null)
    {
        using JsonDocument document = JsonDocument.Parse(metadata);
        var frames = document.RootElement.EnumerateObject().ToDictionary(p => p.Name, p =>
            new Rect(p.Value[0].GetInt32(), p.Value[1].GetInt32(), p.Value[2].GetInt32(), p.Value[3].GetInt32()));
        return new(frames, atlas, seed.HasValue ? new Random(seed.Value) : new Random());
    }

    private Swimmer SpawnOffscreen(int kind, int direction, bool reused = false)
    {
        // FishObject.setFishPosition:isLeft: seeds a lane 70–370 px above the lake bottom.
        float margin = kind >= 8 ? 110 + random.NextSingle() * 57 : 80 + random.NextSingle() * (kind < 3 ? 45 : 75);
        return new(kind, new(direction > 0 ? -margin : PondWidth + margin,
            PondHeight - (70 + random.NextSingle() * 300)), direction) { TopAligned = reused };
    }

    private void CrossPond(Swimmer fish)
    {
        float spread = random.NextSingle(), x;
        if (fish.Kind >= 8)
            x = fish.Direction > 0 ? 1 + .4f * spread : -.1f - .3f * spread;
        else
            x = (fish.Direction > 0 ? 1.1f : -.3f) + .2f * spread;
        var end = new Vector2(x * PondWidth, PondHeight - (70 + random.NextSingle() * 380));
        fish.StartSwim(end, null, Vector2.Distance(fish.Position, end) / Speeds[fish.Kind]);
    }

    private void StartOrdinarySwim(Swimmer fish)
    {
        // FishingGame.moveFishes: takes a horizontal mirror route at mid-depth.
        // Near either vertical edge it first crosses toward the opposite depth.
        Vector2 start = fish.Position;
        float horizontal = fish.Direction > 0 ? .3f + 1.2f * random.NextSingle() : -.5f + 1.3f * random.NextSingle();
        float targetX = PondWidth * horizontal;
        var mirror = new Vector2(PondWidth - start.X, start.Y);
        float bottomUp = PondHeight - start.Y;
        long speedRoll = random.NextInt64(1L << 32);
        // The lowest band uses 2^32 in place of its reciprocal in the original speed roll.
        bool halfSpeed = bottomUp <= 184 ? speedRoll == 0 : speedRoll < (1L << 32) * .8;
        float speed = Speeds[fish.Kind] * (halfSpeed ? .5f : 1);
        if (bottomUp is > 184 and <= 336)
        {
            float distance = start.X <= PondWidth ? PondWidth - start.X : 2 * start.X - PondWidth;
            fish.StartSwim(mirror, null, distance / speed);
            return;
        }

        float targetDepth = bottomUp <= 184
            ? 380 + frames[SpriteName(fish.Kind, fish.Frame)].Height / 2f : 70;
        var first = new Vector2(targetX, PondHeight - targetDepth);
        fish.StartSwim(first, targetX < PondWidth * 1.2f ? mirror : null, Vector2.Distance(start, first) / speed);
    }

    public void Press(float x, float y, int width, int height)
    {
        var view = new Viewport(width, height);
        if (view.Scale <= 0 || IsClosed) return;
        float px = (x - view.X) / view.Scale, py = (y - view.Y) / view.Scale;
        if (px < 0 || py < 0 || px >= 1024 || py >= 768) return;
        ArcadeControlScreen screen = ControlScreen;
        if ((controls ??= CreateControls()).Tap(new Vector2(px, py), screen) || screen != ArcadeControlScreen.Play) return;
        keyboardAim = false;
        CastAt(px, py);
    }

    /// <summary>Moves the keyboard or controller target in virtual iPad pixels.</summary>
    public void Aim(float dx, float dy)
    {
        if (paused || phase != Phase.Ready) return;
        keyboardAim = true;
        aimX = Math.Clamp(aimX + dx, 0, PondWidth - 1);
        aimY = Math.Clamp(aimY + dy, Surface + MinimumDrop, PondHeight - 1);
    }

    public void Confirm()
    {
        if (phase == Phase.Selection) { phase = Phase.Ready; Sound?.Invoke(FishingSound.Start); return; }
        if (IsResult)
        {
            Sound?.Invoke(Practice ? FishingSound.Close : FishingSound.Menu);
            phase = Phase.Closed;
            return;
        }
        if (paused) { if (exitSelected) Quit(); else SetPaused(false); return; }
        keyboardAim = true;
        CastAt(aimX, aimY);
    }

    public void Back()
    {
        if (phase is Phase.Selection or Phase.Result)
        {
            Sound?.Invoke(FishingSound.Close);
            phase = Phase.Closed;
            return;
        }
        if (phase is Phase.Closed or Phase.Finale) return;
        SetPaused(!paused);
        exitSelected = true;
    }

    public bool Navigate(KeyCode key)
    {
        if (phase == Phase.Selection && key is KeyCode.Up or KeyCode.Down)
        {
            trophy = (trophy + 1 + (key == KeyCode.Down ? 1 : 4)) % 5 - 1;
            return true;
        }
        if (paused && key is KeyCode.Left or KeyCode.Right)
        {
            exitSelected = key == KeyCode.Right;
            showPauseFocus = true;
            return true;
        }
        return false;
    }

    private void SetPaused(bool value)
    {
        paused = value;
        showPauseFocus = false;
        Sound?.Invoke(FishingSound.Menu);
    }

    private void Quit()
    {
        paused = false;
        RewardXp = CatchCount = Weight = 0;
        Array.Clear(catches);
        phase = Phase.Closed;
    }

    private ArcadeControls CreateControls()
    {
        var buttons = new ArcadeControls(Back, Confirm, Quit, () => SetPaused(false),
            ControlBounds("mg_buttonpause", 37.5f, 37.5f), ControlBounds("buttoncontinue1", 432, 459),
            ControlBounds("buttonexit1", 592, 459));
        buttons.AddChoose(ControlBounds("play", 902, 629), "开始钓鱼", Confirm);
        for (int i = 0; i < 4; i++)
        {
            int index = i;
            buttons.AddChoose(ControlBounds("fish_achieve", 885, 223 + i * 90), TimedArcadeUi.Format(ArcadeUi, $"奖杯 {i + 1}"), () => trophy = index);
        }
        return buttons;
    }

    private UiRect ControlBounds(string name, float cx, float cy)
    {
        var rect = frames[name];
        return new(cx - rect.Width / 2f, cy - rect.Height / 2f, rect.Width, rect.Height);
    }

    private float MinimumDrop => frames["wave_3"].Height * 1.5f;

    private void CastAt(float x, float y)
    {
        if (phase is not (Phase.Ready or Phase.MovingBoat or Phase.Lowering or Phase.Waiting) &&
            !(phase == Phase.Returning && retarget)) return;
        // A tap near the end of a drop reels in the empty line. Earlier taps redirect it in place.
        retarget = retarget || phase == Phase.Waiting || phase == Phase.Lowering && aimY - hookY <= 10;
        aimX = x;
        aimY = y;
        if (retarget)
        {
            phase = Phase.Returning;
            return;
        }
        castFromY = hookY;
        phase = Phase.MovingBoat;
    }

    public void Update(double seconds)
    {
        if (paused || phase is Phase.Selection or Phase.Closed || !double.IsFinite(seconds) || seconds <= 0) return;
        // Substeps keep the hook from jumping through fish on slow hosts.
        double remaining = Math.Min(seconds, 1);
        while (remaining > 0)
        {
            if (IsResult)
            {
                if (resultAge < 1 && resultAge + remaining >= 1) Sound?.Invoke(FishingSound.Result);
                resultAge += remaining;
                return;
            }
            double dt = Math.Min(remaining, 1.0 / 60);
            remaining -= dt;
            Step((float)dt);
        }
    }

    private static float Towards(float value, float target, float step) =>
        value + Math.Clamp(target - value, -step, step);

    private void Step(float dt)
    {
        clock += dt;
        AdvanceCatchStars(dt);
        if (phase == Phase.Finale)
        {
            finaleBubbles?.Update(dt);
            if ((finaleTime -= dt) <= 0)
            {
                FinishedRound = true;
                phase = Phase.Result;
                ResultOpened?.Invoke();
            }
            return;
        }
        foreach (var fish in swimmers)
        {
            if (fish == caught || !fish.Swimming) continue;
            fish.AdvanceSwim(dt);
            if (fish == rareFish && !fish.Swimming)
            {
                Sound?.Invoke(FishingSound.Lose);
                End(false);
                return;
            }
        }
        if (rareFish != null && rareFish != caught && !rareFish.Swimming && clock - goldWarningAt >= BannerDuration)
            CrossPond(rareFish);
        if (clock >= nextHazardSwim)
        {
            nextHazardSwim += 1.5;
            var hazard = swimmers[OrdinaryFishCount + random.Next(HazardCount)];
            if (hazard != caught && !hazard.Swimming) CrossPond(hazard);
        }
        if (clock >= nextOrdinarySwim)
        {
            nextOrdinarySwim += 2;
            Swimmer fish = swimmers[random.Next(OrdinaryFishCount)];
            if (fish != caught && !fish.Swimming) StartOrdinarySwim(fish);
        }
        switch (phase)
        {
            case Phase.MovingBoat:
                hookX = Towards(hookX, aimX, BoatSpeed * dt);
                if (hookX == aimX)
                    phase = aimY - castFromY >= MinimumDrop ? Phase.Lowering :
                        hookY > Surface ? Phase.Waiting : Phase.Ready;
                if (hookY > Surface) FindBite();
                break;
            case Phase.Lowering:
            case Phase.Waiting:
                if (phase == Phase.Lowering) hookY = Towards(hookY, aimY, HookSpeed * dt);
                FindBite();
                if (phase == Phase.Lowering && hookY == aimY)
                {
                    phase = Phase.Waiting;
                }
                break;
            case Phase.Returning:
                float destination = retarget ? castFromY : Surface;
                hookY = Towards(hookY, destination, HookSpeed * dt);
                if (hookY == destination) Land();
                break;
            case Phase.Snagged:
                // getWast follows one half-second blink and a slower return. The hazard swims on.
                if (clock - snaggedAt < .5) break;
                hookY = Towards(hookY, castFromY, HookSpeed * .8f * dt);
                if (hookY != castFromY) break;
                Lives--;
                StartReaction(false);
                if (Lives == 0) { Sound?.Invoke(FishingSound.Lose); End(false); }
                else phase = Phase.Ready;
                break;
        }
    }

    private void FindBite()
    {
        // FishingGame.update: uses unscaled contentSize and the top-anchored hook's upper half.
        Rect hook = frames["fish_yugou1"];
        float left = hookX - hook.Width / 2f, right = hookX + hook.Width / 2f;
        float bottom = hookY + hook.Height / 2f;
        for (int i = OrdinaryFishCount; i < OrdinaryFishCount + HazardCount; i++)
        {
            Swimmer hazard = swimmers[i];
            Rect size = frames[SpriteName(hazard.Kind, hazard.Frame)];
            Vector2 p = hazard.Position;
            if (right <= p.X + size.Width / 5f || left >= p.X + size.Width ||
                bottom <= p.Y - size.Height / 6f || hookY >= p.Y + size.Height / 3f) continue;
            phase = Phase.Snagged;
            snaggedAt = clock;
            Sound?.Invoke(FishingSound.Hit);
            return;
        }
        foreach (var fish in swimmers)
        {
            if (fish.IsHazard) continue;
            Rect bounds = frames[SpriteName(fish.Kind, fish.Frame)];
            Vector2 position = fish.Position;
            float mouth = fish.Direction > 0 ? position.X : position.X - bounds.Width / 2f;
            if (right <= mouth || left >= mouth + bounds.Width / 2f ||
                bottom <= position.Y - bounds.Height / 2f || hookY >= position.Y + bounds.Height / 2f) continue;
            caught = fish;
            phase = Phase.Returning;
            return;
        }
    }

    private void Land()
    {
        phase = Phase.Ready;
        if (caught == null)
        {
            if (retarget) { retarget = false; CastAt(aimX, aimY); }
            return;
        }
        Swimmer landed = caught;
        int kind = landed.Kind;
        if (landed != rareFish) swimmers[swimmers.IndexOf(landed)] = SpawnOffscreen(kind, -landed.Direction, reused: true);
        else swimmers.Remove(landed);
        caught = null;
        catches[kind]++;
        CatchCount++;
        RewardXp += Experience[kind];
        Weight += Weights[kind];
        Sound?.Invoke(FishingSound.Catch);
        StartCatchStars();
        StartReaction(true);
        if (kind >= 3) { Sound?.Invoke(FishingSound.Gold); End(true); return; }
        if (Weight >= 60 && !goldAppeared)
        {
            goldAppeared = true;
            goldWarningAt = clock;
            int roll = random.Next(10);
            rareFish = SpawnOffscreen(roll < 4 ? 3 : roll < 7 ? 4 : roll < 9 ? 5 : 6, random.Next(2) == 0 ? -1 : 1);
            swimmers.Add(rareFish);
        }
    }

    private void End(bool happy)
    {
        phase = Phase.Finale;
        finaleTime = 7.5;
        StartReaction(happy);
        // ParticalManager.showMorebubble constructs and patches a CCParticleSnow emitter at runtime.
        finaleBubbles = new(new ParticleDefinition
        {
            MaxParticles = 200, Position = new(512, -5), PositionVariance = new(520, 60),
            Life = 3, LifeVariance = .5f, AngleVariance = 5, Gravity = new(0, 70),
            Speed = 5, SpeedVariance = 2, StartSize = 40, StartSizeVariance = 10,
            EndSize = 70, EndSizeVariance = 15, StartColor = new(1, 1, 1, .15f),
            // On this opaque pond surface GL_DST_ALPHA is one.
            EndColor = new(1, 1, 1, 0), BlendSource = 770, BlendDestination = 1
        }, (uint)random.Next(1, int.MaxValue)) { EmissionRate = 100 };
    }

    private static string SpriteName(int kind, int frame) => FishFrames[kind][frame];
    private static readonly string[][] FishFrames = Enumerable.Range(0, 10)
        .Select(kind => Enumerable.Range(0, 3).Select(f => $"fish{(kind >= 8 ? kind : kind + 1)}_{f}").ToArray()).ToArray();
}
