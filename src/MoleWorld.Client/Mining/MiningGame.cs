using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Mining;

public sealed class MiningGame : ArcadeBoard
{
    private static readonly Level[] Levels = [
        new(11, 59, "第一矿区", "oregrade1", 10, 40, 80), new(13, 59, "第二矿区", "oregrade2", 15, 60, 120),
        new(15, 59, "第三矿区", "oregrade3", 30, 120, 250), new(17, 59, "第四矿区", "oregrade4", 75, 300, 600)];
    private static readonly int[][] Minerals = [[0, 1, 6, 7, 8], [0, 1, 3, 6, 7, 8], [0, 1, 3, 4, 6, 7, 8], [0, 1, 3, 4, 5, 6, 7, 8]];
    private static readonly int[] Xp = [0, 0, 0, 20, 0, 100, 5, 2, 0], Coins = [2, 0, 100, 0, 50, 0, 0, 0, 10];
    private static readonly Vector2 BoxEntrance = new(860, 238);
    private readonly bool goldPick;
    private readonly int[] minedCounts = new int[9];
    internal IReadOnlyList<int> MinedCounts => minedCounts;
    internal static (int Xp,int Coins) MineralReward(int kind) => (Xp[kind],Coins[kind]);
    private sealed class Stone
    {
        public Vector2 Position;
        public int Shape, Mineral, Health;
    }
    private sealed class Delivery(Vector2 start, Vector2 slot, int mineral)
    {
        public readonly Vector2 Start = start, Slot = slot;
        public readonly int Mineral = mineral;
        public readonly float FirstLeg = Vector2.Distance(start,BoxEntrance) / 400;
        public readonly float SecondLeg = Vector2.Distance(BoxEntrance,slot) / 400;
        public float Age;
        public bool Reported;
        public float ReturnAt => Mineral == 1 ? 3.02f : FirstLeg+.01f+SecondLeg+1;
    }
    private readonly List<Stone> stones = [];
    private readonly List<Delivery> deliveries = [];
    private Vector2 impact;
    private float swingAge = 1;
    private bool chips, hasSwung;

    private MiningGame(Stream metadata, Image atlas, int? seed, int manorLevel, bool goldenPick)
        : base(metadata, atlas, seed, manorLevel, "挖矿石", "background", Levels) => goldPick = goldenPick;
    public static MiningGame Load(Stream metadata, Image atlas, int? seed = null, int manorLevel = 1, bool goldenPick = false)
        => new(metadata, atlas, seed, manorLevel, goldenPick);
    protected override int Score => RewardXp + RewardCoins;
    protected override bool UseScoreStars => true;
    protected override string Hud => TimedArcadeUi.Format(ArcadeUi, $"矿石 {HitCount}　得分 {Score}");
    protected override string Summary => TimedArcadeUi.Format(ArcadeUi, $"开采 {HitCount} 块　　{Rating} 星");

    private bool Place(Stone stone)
    {
        // Native makePoint/canBuild reject centers closer than 71 on both axes.
        for (int attempt = 0; attempt < 3000; attempt++)
        {
            Vector2 p = new(Random.Next(170, 630), 768 - Random.Next(178, 448));
            if (stones.Any(other => other != stone && MathF.Abs(other.Position.X - p.X) <= 70
                    && MathF.Abs(other.Position.Y - p.Y) <= 70)) continue;
            stone.Position = p;
            return true;
        }
        return false;
    }

    private void Fill(Stone s)
    {
        var pool = Minerals[StageNumber - 1];
        s.Mineral = pool[Random.Next(pool.Length)];
        s.Shape = Random.Next(1, 3);
        s.Health = 14;
    }

    protected override void StartRound()
    {
        // A tightly packed rejection sample can dead-end. Restart it, then use an in-bounds
        // staggered layout if necessary so a pathological seed cannot stall input.
        for (int restart = 0; restart < 8; restart++)
        {
            stones.Clear();
            while (stones.Count < 15)
            {
                var s = new Stone();
                if (!Place(s)) break;
                Fill(s);
                stones.Add(s);
            }
            if (stones.Count == 15) return;
        }
        stones.Clear();
        for (int i = 0; i < 15; i++)
        {
            var s = new Stone { Position = new(196 + (i % 5) * 89 + i / 5 * 7, 346 + (i / 5) * 100) };
            Fill(s);
            stones.Add(s);
        }
    }

    protected override void Hit(Vector2 where)
    {
        if (swingAge < .3f) return;
        swingAge = 0;
        hasSwung = true;
        impact = where;
        chips = false;
        Play(85);
        foreach (var s in stones)
        {
            var d = Vector2.Abs(where - s.Position);
            if (d.X >= 70 || d.Y >= 70) continue;
            chips = true;
            if (s.Health <= 0) continue;
            s.Health = Math.Max(0, s.Health - (goldPick ? 2 : 1));
            if (s.Health != 0) continue;
            HitCount++;
            minedCounts[s.Mineral]++;
            RewardXp += Xp[s.Mineral];
            RewardCoins += Coins[s.Mineral];
            int slot = deliveries.Count % 4;
            deliveries.Add(new(s.Position, new(845 + slot % 2 * 35, 358 - slot / 2 * 30), s.Mineral));
            if (s.Mineral != 1)
                Play(Xp[s.Mineral] >= 100 || Coins[s.Mineral] >= 50 ? 87 : 86);
        }
    }

    protected override void Step(float dt)
    {
        swingAge += dt;
        bool regenerate = false;
        foreach (var drop in deliveries)
        {
            if (drop.Reported) continue;
            drop.Age += dt;
            if (drop.Age < drop.ReturnAt) continue;
            drop.Reported = true;
            regenerate = true;
        }
        // MinerGame.regenarateStones regenerates all depleted nodes on the first return callback.
        if (!regenerate) return;
        foreach (var s in stones)
        {
            if (s.Health != 0) continue;
            Place(s);
            Fill(s);
        }
    }

    protected override void Settle(bool naturalEnd)
    {
        if (!naturalEnd) { HitCount = 0; RewardXp = 0; RewardCoins = 0; Array.Clear(minedCounts); }
    }

    protected override void PaintCounters(Canvas c)
    {
        int time = (int)Math.Ceiling(SecondsLeft);
        c.Sprite("timeleft1",882,33);
        BoardDigits(c,time,994-(time<10?24:48),20);
    }

    protected override void Paint(Canvas c)
    {
        // Tile minerals, shells, flying pickups and the front of the chest have four distinct native z layers.
        foreach (var s in stones)
            if (s.Health != 0) c.Sprite($"mine_{s.Mineral+1}",s.Position.X,s.Position.Y);
        foreach (var s in stones)
        {
            if (s.Health == 0) continue;
            int stage = 4 - s.Health / 3;
            c.Sprite(stage == 4 ? "ore" : $"ore{s.Shape}_{Math.Max(1, stage)}", s.Position.X, s.Position.Y);
        }
        foreach (var drop in deliveries)
        {
            if (drop.Mineral == 1)
            {
                if (drop.Age >= 2.01f) continue;
                var alpha=(byte)(255*(1-Math.Clamp((drop.Age-.01f)/2,0,1)));
                c.Sprite("mine_2",drop.Start.X,drop.Start.Y,tint:new Color(255,255,255,alpha));
                continue;
            }
            var position = drop.Age < drop.FirstLeg ? Vector2.Lerp(drop.Start,BoxEntrance,drop.Age/drop.FirstLeg) :
                Vector2.Lerp(BoxEntrance,drop.Slot,Math.Clamp((drop.Age-drop.FirstLeg-.01f)/drop.SecondLeg,0,1));
            c.Sprite($"mine_{drop.Mineral+1}",position.X,position.Y);
        }
        c.Sprite("minigame4_box", 860, 386.5f);
        if (hasSwung)
        {
            if (chips && swingAge < 3/24f) c.Sprite($"frag_{1+(int)(swingAge*24)}", impact.X, impact.Y);
            float angle = swingAge < .1f ? 600 * swingAge : swingAge < .3f ? 120 - 600 * swingAge :
                swingAge < .4f ? 600 * swingAge - 240 : 0;
            c.Sprite(goldPick ? "godenhoe" : "hoe", impact.X, impact.Y - 62, degrees: angle);
        }
    }
}
