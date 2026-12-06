using System.Text.Json;

namespace MoleWorld.Simulation;

public sealed record ManorRecord(int Id, string Name, int Level, int Coins, int Shells, string Asset);

public sealed partial class FarmGame
{
    public const int MusicHallId = 6011;
    public static IReadOnlyList<ManorRecord> MusicRecords { get; } = LoadRecords();
    private byte ownedRecords;
    public int CurrentRecord { get; private set; }

    private static IReadOnlyList<ManorRecord> LoadRecords()
    {
        using var stream = typeof(FarmGame).Assembly.GetManifestResourceStream("MoleWorld.MusicHall.json")!;
        using var document = JsonDocument.Parse(stream);
        return Array.AsReadOnly(document.RootElement.EnumerateArray().Select(r => new ManorRecord(
            r.GetProperty("id").GetInt32(), r.GetProperty("name").GetString()!, r.GetProperty("level").GetInt32(),
            r.GetProperty("coins").GetInt32(), r.GetProperty("shells").GetInt32(), r.GetProperty("asset").GetString()!)).ToArray());
    }

    public bool OwnsRecord(int id) => id is >= 1 and <= 4 && (ownedRecords & (1 << (id - 1))) != 0;

    public bool ChooseRecord(int id, bool confirmPurchase)
    {
        var record = MusicRecords.FirstOrDefault(r => r.Id == id);
        if (record == null || OwnedCount(MusicHallId) == 0) return false;
        if (!OwnsRecord(id))
        {
            if (!confirmPurchase || Level < record.Level || Coins < record.Coins || BonusCurrency < record.Shells) return false;
            Coins -= record.Coins;
            BonusCurrency -= record.Shells;
            ownedRecords |= (byte)(1 << (id - 1));
        }
        if (CurrentRecord != id) { CurrentRecord = id; Revision++; }
        return true;
    }

    public void ResetRecord()
    {
        if (CurrentRecord == 0) return;
        CurrentRecord = 0;
        Revision++;
    }

    private void WriteMusicHall(BinaryWriter writer)
    {
        writer.Write(ownedRecords);
        writer.Write((byte)CurrentRecord);
    }

    private bool ReadMusicHall(BinaryReader reader)
    {
        if (reader.BaseStream.Length - reader.BaseStream.Position < 2 + sizeof(uint)) return false;
        ownedRecords = reader.ReadByte();
        CurrentRecord = reader.ReadByte();
        return ownedRecords <= 15 && (CurrentRecord == 0 || OwnsRecord(CurrentRecord));
    }
}
