namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    // ObjectManager.checkFishDegree uses cumulative catches, in the same order as the trophy book.
    private static readonly int[][] FishingTrophyTargets = [[3], [6, 3], [10, 6, 6], [20, 10, 10, 6]];
    private readonly int[] specialFish = new int[4];
    public IReadOnlyList<int> SpecialFishHistory => Array.AsReadOnly(specialFish);
    public int FishingTrophyDegree => EarnedFishingTrophy(specialFish);

    public static int FishingTrophyTarget(int degree, int species) => FishingTrophyTargets[degree - 1][species];

    public static int EarnedFishingTrophy(IReadOnlyList<int> history)
    {
        for (int level = 0; level < FishingTrophyTargets.Length; level++)
        {
            var targets = FishingTrophyTargets[level];
            for (int species = 0; species < targets.Length; species++)
                if (history[species] < targets[species]) return level;
        }
        return FishingTrophyTargets.Length;
    }

    internal void RecordSpecialFish(IReadOnlyList<int> catches)
    {
        if (catches.Count != specialFish.Length || catches.Any(n => n < 0))
            throw new ArgumentException("Expected four nonnegative rare fish counts.", nameof(catches));
        for (int i = 0; i < specialFish.Length; i++)
            specialFish[i] = (int)Math.Min(int.MaxValue, (long)specialFish[i] + catches[i]);
    }

    private void WriteSpecialFish(BinaryWriter writer)
    {
        writer.Write(specialFish.Length);
        foreach (int count in specialFish) writer.Write(count);
    }

    private bool ReadSpecialFish(BinaryReader reader)
    {
        if (reader.BaseStream.Length - reader.BaseStream.Position < sizeof(uint) + 5 * sizeof(int))
            return false;
        if (reader.ReadInt32() != specialFish.Length) return false;
        for (int i = 0; i < specialFish.Length; i++)
        {
            int count = reader.ReadInt32();
            if (count < 0) return false;
            specialFish[i] = count;
        }
        return true;
    }
}
