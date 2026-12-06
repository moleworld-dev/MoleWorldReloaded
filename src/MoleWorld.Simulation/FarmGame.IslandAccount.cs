using System.Text;

namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    private static readonly UTF8Encoding IslandSaveEncoding = new(false, true);

    public string? GoldenIslandSave { get; private set; }

    public void SetGoldenIslandSave(string? json)
    {
        if (GoldenIslandSave == json) return;
        if (json != null) IslandSaveEncoding.GetByteCount(json);
        GoldenIslandSave = json;
        Revision++;
    }

    public void ApplyIslandAccountChange(int coins, int shells, int experience)
    {
        long nextCoins = (long)Coins + coins;
        long nextShells = (long)BonusCurrency + shells;
        long nextExperience = (long)Experience + experience;
        if (nextCoins < 0 || nextShells < 0 || nextExperience < 0)
            throw new InvalidOperationException("The manor account cannot cover this island transaction.");

        int coinBalance = (int)Math.Min(int.MaxValue, nextCoins);
        int shellBalance = (int)Math.Min(int.MaxValue, nextShells);
        int xp = (int)Math.Min(int.MaxValue, nextExperience);
        if (coinBalance == Coins && shellBalance == BonusCurrency && xp == Experience) return;
        Coins = coinBalance;
        BonusCurrency = shellBalance;
        Experience = xp;
        Revision++;
    }

    private void WriteGoldenIsland(BinaryWriter writer)
    {
        if (GoldenIslandSave == null)
        {
            writer.Write(-1);
            return;
        }
        writer.Write(IslandSaveEncoding.GetByteCount(GoldenIslandSave));
        writer.Write(GoldenIslandSave.AsSpan());
    }

    private bool ReadGoldenIsland(BinaryReader reader)
    {
        long remaining = reader.BaseStream.Length - reader.BaseStream.Position - sizeof(uint);
        if (remaining < sizeof(int)) return false;
        int length = reader.ReadInt32();
        if (length == -1) return true;
        if (length < 0 || length > remaining - sizeof(int)) return false;
        try
        {
            GoldenIslandSave = IslandSaveEncoding.GetString(reader.ReadBytes(length));
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }
}
