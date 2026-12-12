using WindEngine.Graphics.Imaging;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Plow;

/// <summary>The engineering house's wooden-stake route puzzle (Plow in the original binary).</summary>
public sealed class PlowGame : ArcadeBoard
{
    private enum Ground { Outside, Rock, Stake, Driven }
    private static readonly Level[] Levels = [
        new(9,50,"第一关","spiling1",2,6,20), new(12,50,"第二关","spiling2",3,7,23),
        new(15,50,"第三关","spiling3",4,8,27), new(18,50,"第四关","spiling4",5,10,31)];
    private static readonly (int BaseRow, int Width, int Height, int Rocks)[] Fields =
        [(1, 6, 4, 4), (0, 6, 5, 6), (0, 6, 6, 8), (0, 7, 6, 8)];
    private const int Left = 310, Bottom = 145, CellWidth = 76, CellHeight = 72;
    private readonly Ground[,] cells = new Ground[7, 6];
    private int x, y, facing = 3, remainingBreaks = 3;
    private float hitAge = 1, untilDone = -1;
    private bool struckRock;
    private int PoseFrames => facing == 0 ? 6 : 7;
    private float StrikeDuration => PoseFrames * 2/24f;
    private float RockBreakDuration => .2f+5/24f;

    private PlowGame(Stream metadata, Image atlas, int? seed, int manorLevel)
        : base(metadata, atlas, seed, manorLevel, "打木桩", "background", Levels) { }
    public static PlowGame Load(Stream metadata, Image atlas, int? seed = null, int manorLevel = 1)
        => new(metadata, atlas, seed, manorLevel);
    protected override int Score => HitCount;
    protected override bool UseScoreStars => true;
    protected override string Hud => TimedArcadeUi.Format(ArcadeUi, $"已打 {HitCount}　碎石 {remainingBreaks}");
    protected override string Summary => TimedArcadeUi.Format(ArcadeUi, $"完成 {HitCount} 格　　{Rating} 星");
    private static Vector2 Center(int col, int row) => new(Left + (col + .5f) * CellWidth, 768 - Bottom - (row + .5f) * CellHeight);

    protected override void StartRound()
    {
        var f = Fields[StageNumber - 1];
        y = f.BaseRow;
        Pointer = Center(x, y);
        var slots = new List<(int X, int Y)>();
        for (int col = 0; col < f.Width; col++)
            for (int row = f.BaseRow; row < f.BaseRow + f.Height; row++)
            {
                cells[col, row] = Ground.Stake;
                // Plow.initFarm chooses (rand()%40+1)/7 and its remainder, excluding the starting edges.
                if (col > 0 && row > f.BaseRow && col * 7 + row <= 40) slots.Add((col, row));
            }
        Random.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(slots));
        // If all previously chosen rocks share a row or column, avoid placing the last in the same line.
        var chosen = slots.Take(f.Rocks - 1).ToArray();
        var last = slots.Skip(f.Rocks - 1).First(p => !chosen.All(s => s.X == p.X) && !chosen.All(s => s.Y == p.Y));
        foreach (var (col, row) in chosen.Append(last)) cells[col, row] = Ground.Rock;
    }

    private bool Legal(int col, int row)
    {
        if (col is < 0 or >= 7 || row is < 0 or >= 6) return false;
        if (cells[col, row] is Ground.Outside or Ground.Driven || cells[col, row] == Ground.Rock && remainingBreaks == 0) return false;
        int dx = col - x, dy = row - y;
        if (HitCount == 0) return dx == 0 && dy == 0;
        if (Math.Abs(dx) + Math.Abs(dy) != 1) return false;
        return !(dx < 0 && facing == 3 || dx > 0 && facing == 2 || dy < 0 && facing == 0 || dy > 0 && facing == 1);
    }

    protected override void Hit(Vector2 where)
    {
        if (untilDone >= 0 || hitAge < (struckRock ? RockBreakDuration : StrikeDuration)) return;
        int col = (int)MathF.Floor((where.X - Left) / CellWidth);
        int row = (int)MathF.Floor((768 - where.Y - Bottom) / CellHeight);
        if (!Legal(col, row)) { Play(91); return; }
        if (col != x) facing = col > x ? 3 : 2;
        if (row != y) facing = row > y ? 0 : 1;
        struckRock = cells[col, row] == Ground.Rock;
        x = col;
        y = row;
        if (struckRock) remainingBreaks--;
        Play(struckRock ? 90 : 89);
        cells[x, y] = Ground.Driven;
        HitCount++;
        hitAge = 0;
        if ((!Legal(x - 1, y) && !Legal(x + 1, y) && !Legal(x, y - 1) && !Legal(x, y + 1)) || !cells.Cast<Ground>().Contains(Ground.Stake))
            untilDone = 1;
    }

    protected override void Step(float dt)
    {
        hitAge += dt;
        if (untilDone < 0) return;
        untilDone -= dt;
        if (untilDone <= 0) Finish(true);
    }

    protected override void Settle(bool naturalEnd)
    {
        if (!naturalEnd) { HitCount = 0; RewardXp = 0; return; }
        if (HitCount == 0) return;
        int work = HitCount * (5 + 2 * (StageNumber - 1));
        RewardXp = (int)(Math.Ceiling(SecondsLeft) * 1.5 + 10 * remainingBreaks + work);
    }

    protected override void PaintCounters(Canvas c)
    {
        c.Sprite("timeleft1",116,472);
        BoardDigits(c,remainingBreaks,130,284);
        BoardDigits(c,HitCount,130,344);
        int time = (int)Math.Ceiling(SecondsLeft);
        BoardDigits(c,time,117-(time<10?12:24),489);
    }

    protected override void Paint(Canvas c)
    {
        for (int row = 5; row >= 0; row--)
            for (int col = 0; col < 7; col++)
            {
                Vector2 at = Center(col, row);
                Ground ground = cells[col, row];
                string key = ground switch { Ground.Stake => "muzhuang1", Ground.Driven => "muzhuang2", Ground.Rock => "plow_stone", _ => "jingshi" };
                bool current = x == col && y == row;
                if (current && HitCount != 0)
                {
                    if (struckRock && hitAge < RockBreakDuration)
                    {
                        int rockFrame = (int)((hitAge-.2f)*24);
                        key = rockFrame <= 0 ? "plow_stone" : $"plow_stone{Math.Min(4,rockFrame)}";
                    }
                    else if (!struckRock && hitAge < StrikeDuration) key = "muzhuang1";
                }
                c.Sprite(key, at.X, at.Y);
                if (current) c.Sprite(HitCount == 0 && Stage.Seconds-SecondsLeft >= 1 ? "soil2" : "soil1",at.X,at.Y);
                else if (Legal(col,row)) c.Sprite("soil2",at.X,at.Y);
            }
        Vector2 mole = Center(x, y);
        string pose = HitCount == 0 ? "molehit" : facing switch { 0 => "molehit", 1 => "moledown", _ => "moleleft" };
        int frame = HitCount == 0 ? 6 : hitAge < StrikeDuration ? 1+(int)(hitAge*24)%PoseFrames : facing < 2 ? 6 : 3;
        var offset = facing switch
        {
            0 => new Vector2(0, 26),
            1 => new Vector2(0, -56),
            2 => new Vector2(33, -30),
            _ => new Vector2(-33, -30)
        };
        c.Sprite(pose + frame, mole.X + offset.X, mole.Y + offset.Y, flip: HitCount != 0 && facing == 3);
    }
}
