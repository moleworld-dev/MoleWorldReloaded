using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Bugs;

public sealed class BugGame : ArcadeBoard
{
    private sealed class Bug(int kind, int slot, int hp, Vector2 at)
    {
        public readonly int Kind = kind, Slot = slot;
        public int Life = hp;
        public Vector2 Position = at, From = at, Target = at, Takeoff = at;
        public float Elapsed, Travel, Interval, Angle, Age, Speed = kind == 5 ? 280 : 51.2f;
        public float Heading = -MathF.PI / 4;
        public double WoundedAt;
        public bool Flip;
        public void MoveTo(Vector2 destination, float duration, float interval)
        {
            From = Position; Target = destination;
            Travel = Math.Max(.001f, duration); Interval = Math.Max(.001f, interval); Elapsed = 0;
            Flip = destination.X < From.X;
        }
    }

    private static readonly float[] BeetleSpawn = [1f/3, .5f, .5f, .2f, .125f, .125f, 2f/3];
    private static readonly int[] BeetleSteps = [100, 80, 120, 100, 120, 120, 120];
    private static readonly float[] BeetleMoves = [1.2f, .4f, .6f, .6f, .6f, .6f, .6f];
    private static readonly float[] BeetleWaits = [1.5f, .5f, .7f, .7f, .7f, .7f, .7f];
    private static readonly float[] BeetleAnimation = [.2f, .3f, .15f, .15f, .15f, .15f, .15f];

    private static readonly Level[] Levels = [
        new(4, 50, "甲虫与瓢虫", "wormgrade1", 2, 5, 7), new(6, 50, "蜗牛", "wormgrade2", 1, 4, 6),
        new(8, 50, "蚊子", "wormgrade3", 1, 3, 5), new(10, 60, "蜜蜂", "wormgrade4", 1, 3, 4)];
    private static readonly int[] Experience = [5, 15, 25, 40], Ambience = [97, 74, 71, 69];
    // Level1.init's iPad positions use Cocos lower-left anchors.
    private static readonly (string Name, int X, int Y)[] Props = [
        ("tiepan",160,462),("tiepan",551,461),("tiepan",334,216),
        ("food1",319,592),("food1",626,585),("food1",812,585),("food2",717,484),("food2",218,591),
        ("food3",429,491),("food1",812,487),("food2",589,346),("food2",319,483),("food3",720,590),
        ("food3",626,490),("food3",493,360),("food3",500,245),("food3",600,245),("food4",416,587),
        ("food4",219,485),("food4",404,246),("food1",408,356),("shoutao",63,81),("paizi",179,280),
        ("flour1",-100,339),("huomian",689,46),("ganmianzhang",562,120)];
    private readonly List<Bug> insects = [];
    private Vector2 swat;
    private bool landed;
    private readonly double[] propTouched = Enumerable.Repeat(double.NegativeInfinity, Props.Length).ToArray();
    private readonly bool[] foodFlipped = new bool[Props.Length];
    private readonly float[] propKick = new float[Props.Length];
    private int shownStars, lastTick;
    private float swatAge = 1;
    private int clearAt = -1;
    private readonly List<(Vector2 At, int Kind, double Time)> caught = [];

    private BugGame(Stream metadata, Image atlas, int? seed, int manorLevel)
        : base(metadata, atlas, seed, manorLevel, "拍虫子", "bg_3", Levels) { }
    public static BugGame Load(Stream metadata, Image atlas, int? seed = null, int manorLevel = 1)
        => new(metadata, atlas, seed, manorLevel);
    public event Action<int>? AmbienceChanged;
    protected override int Score => HitCount;
    protected override string Hud => TimedArcadeUi.Format(ArcadeUi, $"捉到 {HitCount} / {Stage.Third}");
    protected override string Summary => TimedArcadeUi.Format(ArcadeUi, $"捉到 {HitCount} 只　　{Rating} 星");
    protected override bool InputOnRelease => true;
    protected override bool UseScoreStars => true;
    protected override bool ShowMultipleStarsAtOnce => false;
    protected override int ScoreStarCount => shownStars;

    private float Between(float low, float high) => low + Random.NextSingle() * (high - low);
    private float Corner(float full) => full * (Between(0, .25f) + (Random.Next(2) == 0 ? 0 : .75f));
    protected override void StartRound()
    {
        lastTick = Stage.Seconds;
        for (int i = 0; i < Stage.Third; i++)
        {
            int kind = StageNumber switch { 1 => i < 3 ? 1 : 2, 2 => 7, 3 => 3, _ => 5 };
            int hp = kind switch { 7 => 19, 3 => 1, _ => 2 };
            Vector2 pos;
            if (kind <= 2) pos = new(1024 * BeetleSpawn[i], 768 * (1 - BeetleSpawn[i]));
            else if (kind == 7)
            {
                float outside = .08f * (i + Between(.3f, .7f));
                pos = new((Random.Next(2) == 0 ? -outside : 1 + outside) * 1024, Between(.1f, .9f) * 768);
            }
            else pos = new(Corner(1024), Corner(768));
            var bug = new Bug(kind, i, hp, pos);
            insects.Add(bug);
            if (StageNumber <= 2) NextMove(bug);
        }
        if (StageNumber >= 3) StartFlight();
        AmbienceChanged?.Invoke(Ambience[StageNumber - 1]);
    }

    private void NextMove(Bug bug)
    {
        if (bug.Kind <= 2)
        {
            float angle = Between(0, MathF.Tau);
            int step = bug.Life == 2 ? BeetleSteps[bug.Slot] : bug.Slot == 0 ? 400 : 200;
            Vector2 next = bug.Target + new Vector2(MathF.Sin(angle), -MathF.Cos(angle)) * step;
            if (next.X is < 30 or > 984 || next.Y is < 30 or > 738) { next = bug.Target; angle += MathF.PI; }
            bug.MoveTo(next, BeetleMoves[bug.Slot], bug.Life == 1 && bug.Slot != 0 ? .5f : BeetleWaits[bug.Slot]);
            bug.Angle = angle * 180 / MathF.PI;
        }
        else if (bug.Kind == 7)
        {
            var destination = new Vector2(bug.Position.X < 50 ? 1124 : -100, Between(0, 768));
            float time = Vector2.Distance(bug.Position, destination) / 20;
            // Level2.snailFallDown starts one screen crossing at 20 px/s.
            bug.MoveTo(destination, time, float.PositiveInfinity);
        }
    }

    // Level3.moving and Level4.moving start all flights together. Only the last
    // surviving sprite schedules the next group, even if other flights are shorter.
    private void StartFlight()
    {
        bool bees = StageNumber == 4;
        var swarmTarget = bees ? new Vector2(512 + Between(-250, 250), 384 + Between(-250, 250)) : default;
        foreach (var bug in insects)
        {
            float spread = bees ? 2 : 6;
            Vector2 jitter = new(Between(-spread, spread), Between(-spread, spread));
            if (!bees) bug.Heading += Between(-MathF.PI / 2, MathF.PI / 2);
            Vector2 direction = new(MathF.Cos(bug.Heading), MathF.Sin(bug.Heading));
            if (bug.Position.X <= 40 && direction.X < 0 || bug.Position.X >= 984 && direction.X > 0) direction.X *= -1;
            if (bug.Position.Y <= 40 && direction.Y < 0 || bug.Position.Y >= 728 && direction.Y > 0) direction.Y *= -1;
            bug.Heading = MathF.Atan2(direction.Y, direction.X);
            Vector2 target = swarmTarget - bug.Position;
            if (bees && target.Length() is > 40 and var distance)
            {
                // BugObject.changeDirectionTo: uses counterclockwise angles in the original bottom-left space.
                float heading = bug.Heading <= 0 ? -bug.Heading : MathF.Tau - bug.Heading;
                float desired = MathF.Asin(-target.Y / distance);
                if (target.X < 0) desired = MathF.PI - desired;
                float turn = desired - heading;
                if (turn > MathF.PI) turn = -turn;
                bug.Heading = -(heading + turn * .15f * bug.Speed / distance);
                direction = new(MathF.Cos(bug.Heading), MathF.Sin(bug.Heading));
            }
            // BugObject.setCount: increases deviceSpeedControll by .5 at one remaining hit.
            float factor = bees && bug.Life == 1 ? 1.5f : 1;
            float change = bees ? 409.6f : 400;
            bug.Speed += Between(-change, change);
            if (bug.Speed < 230.4f * factor || bug.Speed > 921.6f * factor)
                bug.Speed = (768 + Between(-256, 256)) * factor;
            float duration = bees ? .15f : Between(.25f, .35f);
            Vector2 next = Vector2.Clamp(bug.Position + direction * bug.Speed * duration, new(40), new(984, 728));
            // Level3 starts its short jitter concurrently with the absolute move.
            // Level4 sequences a .01 s takeoff before the .15 s flight.
            if (!bees) duration = Vector2.Distance(bug.Position, next) / bug.Speed;
            bug.MoveTo(next, duration, bees ? .16f : duration);
            bug.Takeoff = bees ? Vector2.Clamp(bug.From + jitter, new(20), new(1004, 748)) : bug.From;
            bug.Flip = !bees && jitter.X > 0;
        }
    }

    private void AdvanceFlight(float dt)
    {
        while (dt > 0 && insects.Count != 0)
        {
            var leader = insects[^1];
            float step = Math.Min(dt, leader.Interval - leader.Elapsed);
            foreach (var bug in insects)
            {
                bug.Elapsed += step;
                bug.Age += step;
                float delay = bug.Kind == 5 ? .01f : 0;
                bug.Position = bug.Elapsed < delay ? Vector2.Lerp(bug.From, bug.Takeoff, bug.Elapsed / delay)
                    : Vector2.Lerp(bug.Takeoff, bug.Target, Math.Min(1, (bug.Elapsed - delay) / bug.Travel));
            }
            dt -= step;
            if (leader.Elapsed >= leader.Interval) StartFlight();
        }
    }

    protected override void Step(float dt)
    {
        swatAge += dt;
        int remaining = (int)Math.Ceiling(SecondsLeft);
        if (remaining != lastTick)
        {
            lastTick = remaining;
            shownStars = Rating;
            if (clearAt >= 0 && remaining <= clearAt) { Finish(true); return; }
        }
        foreach (var impact in caught)
        {
            double age = Clock - impact.Time;
            if (impact.Kind <= 2 && age >= 1.1 && age - dt < 1.1) Play(72);
        }
        caught.RemoveAll(e => Clock - e.Time > (e.Kind is 3 or 5 ? Math.Max(.01, (768 - e.At.Y) / 300) : 1.5));
        if (StageNumber >= 3) { AdvanceFlight(dt); return; }
        foreach (var bug in insects)
        {
            if (bug.Elapsed >= bug.Interval) NextMove(bug);
            bug.Elapsed += dt; bug.Age += dt;
            bug.Position = Vector2.Lerp(bug.From, bug.Target, Math.Min(1, bug.Elapsed / bug.Travel));
        }
    }

    private Vector2 PropCenter(int i)
    {
        var (name, x, y) = Props[i];
        var r = Frames[name];
        return new(x + r.Width / 2f, 768 - y - r.Height / 2f);
    }

    protected override void Hit(Vector2 where)
    {
        swat = where;
        swatAge = 0;
        landed = false;
        Play(67);
        bool restartFlight = false;
        // Levels 2–4 advance the live array index even after removal. A target
        // shifted into that index waits for the next swat. Level 1 keeps fixed slots.
        for (int i = 0; i < insects.Count; i++)
        {
            var bug = insects[i];
            var distance = Vector2.Abs(bug.Position - where);
            // Snails use size.width on both axes. Flying insects use their 20 px nominal size.
            float radius = bug.Kind == 7 ? (37 + 56) * .8f : 45.6f;
            if (distance.X > radius || distance.Y > radius) continue;
            landed = true;
            bug.Life--;
            bug.WoundedAt = Clock;
            if (bug.Life == 0)
            {
                caught.Add((bug.Position, bug.Kind, Clock));
                insects.RemoveAt(i);
                if (bug.Kind <= 2) i--;
                else if (bug.Kind is 3 or 5 && i == insects.Count && i > 0) restartFlight = true;
                HitCount++;
                if (bug.Kind == 7) Play(72);
                else if (bug.Kind is 3 or 5) Play(98);
            }
            else if (bug.Kind == 7)
            {
                if (bug.Life is >= 5 or 1) Play(76);
            }
            else if (bug.Kind == 5) bug.Speed = 1260;
        }
        if (restartFlight) StartFlight();
        for (int i = 0; i < Props.Length; i++)
        {
            var bounds = Frames[Props[i].Name];
            var d = Vector2.Abs(PropCenter(i) - where);
            bool food = Props[i].Name.StartsWith("food", StringComparison.Ordinal);
            if (d.X <= bounds.Width / 2 && d.Y <= bounds.Height / 2 && Clock - propTouched[i] >= (food ? .6f : .13f))
            {
                propTouched[i] = Clock;
                if (food) foodFlipped[i] = !foodFlipped[i];
                else propKick[i] = Between(-20, 20);
            }
        }
        if (insects.Count == 0 && clearAt < 0)
        {
            clearAt = (int)Math.Ceiling(SecondsLeft) - 1;
            AmbienceChanged?.Invoke(0);
        }
    }

    protected override void Settle(bool naturalEnd)
    {
        AmbienceChanged?.Invoke(0);
        RewardXp = HitCount * Experience[StageNumber - 1] + (naturalEnd ? (int)Math.Ceiling(SecondsLeft) : 0);
    }

    protected override void Paint(Canvas c)
    {
        if (StageNumber == 1) { DrawInsects(c); DrawCaught(c); }
        // The three trays are behind the food, the flying insects and snails above it.
        foreach (int i in PropDrawOrder)
        {
            var p = PropCenter(i);
            float age = (float)(Clock - propTouched[i]);
            bool food = Props[i].Name.StartsWith("food", StringComparison.Ordinal);
            float scale = food && age < .6f ? 1 + Math.Min(age, .6f - age) / .3f : 1;
            float turn = foodFlipped[i] ? 180 : 0;
            if (food && age < .3f) turn -= 180 * (1 - age / .3f);
            float kick = age < .05f ? .5f + .5f * age / .05f :
                age < .08f ? 1 - .5f * (age - .05f) / .03f :
                age < .13f ? .5f * (1 - (age - .08f) / .05f) : 0;
            float offset = propKick[i] * kick;
            c.Sprite(Props[i].Name, p.X + offset, p.Y - offset, scale, turn);
        }
        if (StageNumber != 1) { DrawInsects(c); DrawCaught(c); }
        float swatDuration = StageNumber is 2 or 4 || StageNumber == 1 && landed ? .2f : .5f;
        if (swatAge < swatDuration)
            c.Sprite($"beat{(landed ? "" : "2")}_{Math.Min(6, 1 + (int)(6 * swatAge / swatDuration))}", swat.X, swat.Y);
    }

    private void DrawCaught(Canvas c)
    {
        foreach (var e in caught)
        {
            float age = (float)(Clock - e.Time);
            if (e.Kind is 1 or 2 or 7)
            {
                float alpha = Math.Clamp((1.5f - age) / .5f, 0, 1);
                float scale = e.Kind == 7 ? .5f + .7f * Math.Min(1, age) : Math.Min(1, 2 * age);
                c.Sprite($"shit{e.Kind}", e.At.X, e.At.Y, scale, tint: new Color(255,255,255,(int)(255 * alpha)));
                if (e.Kind <= 2 && age < 1.1f)
                    c.Sprite($"patworm{e.Kind}_{Math.Min(5, 1 + (int)(age * 5))}", e.At.X, e.At.Y, Math.Clamp((1.1f - age) / .1f, 0, 1));
            }
            else
            {
                float height = Math.Max(1, 768 - e.At.Y);
                float progress = Math.Min(1, age * 300 / height);
                float finalX = e.Kind == 3 ? Math.Min(e.At.X, 924) : e.At.X;
                var position = Vector2.Lerp(e.At, new(finalX, 868), progress);
                c.Sprite($"worm{e.Kind}_1", position.X, position.Y, degrees: 180 * Math.Min(1, progress * 2));
            }
        }
    }

    private static readonly int[] PropDrawOrder = [0,1,2,21,23,24,7,3,17,18,11,8,4,12,5,13,6,9,20,14,10,19,15,16,22,25];

    private void DrawInsects(Canvas c)
    {
        foreach (var bug in insects)
        {
            if (bug.Kind == 7 && bug.Life == 1)
            {
                c.Sprite($"patworm7_{Math.Min(5, 1 + (int)((Clock - bug.WoundedAt) * 10))}", bug.Position.X, bug.Position.Y, flip: bug.Flip);
                continue;
            }
            int frames = bug.Kind switch { 7 => 12, 1 or 2 => 8, 5 => 2, _ => 5 };
            int kind = bug.Kind == 7 ? bug.Life <= 9 ? 777 : bug.Life <= 14 ? 77 : 7 : bug.Kind;
            float duration = bug.Kind switch { 1 or 2 => bug.Life == 2 ? BeetleAnimation[bug.Slot] : bug.Slot == 0 ? .08f : .1f,
                7 => .5f, 3 => .15f, _ => .08f };
            int frame = (int)(bug.Age * frames / duration) % frames + 1;
            Color? tint = bug.Life == 1 ? bug.Kind switch
            {
                1 or 2 => new Color(255, 99, 99),
                5 => new Color(213, 51, 22),
                _ => null
            } : null;
            // The beetle frames are flipped vertically by Level1.init. Horizontal flip + 180° gives the same transform.
            c.Sprite($"worm{kind}_{frame}", bug.Position.X, bug.Position.Y, degrees: bug.Kind <= 2 ? bug.Angle + 180 : 0,
                flip: bug.Kind <= 2 || bug.Flip, tint: tint);
        }
    }

    protected override void PaintCounters(Canvas c)
    {
        var timer = Frames["timeleft1"];
        c.Sprite("timeleft1", 934 - timer.Width * .5f, 20 + timer.Height * .5f);
        var seconds = ((int)Math.Ceiling(SecondsLeft)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        for (int i = 0; i < seconds.Length; i++) c.Sprite("timer" + seconds[i], 994 - (seconds.Length - i - .5f) * 24, 32);
    }
}
