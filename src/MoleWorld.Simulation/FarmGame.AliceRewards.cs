namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    // The heart is an account flag. Physical prizes enter the ordinary WindEngine
    // placement editor, with no fragment deduction until a valid site is accepted.
    public bool ExchangeAliceFragments(int index)
    {
        if (alice == null || HasActivityPlacement || (uint)index >= AliceBoard.Rewards.Count) return false;
        var offer = AliceBoard.Rewards[index];
        if (alice.Fragments < offer.Cost) return false;
        if (offer.Id == AliceBoard.Heart)
        {
            if (alice.Heart) return false;
            alice.Fragments -= offer.Cost;
            alice.Heart = true;
        }
        else
        {
            if (ManorCatalog.Default.FindItem(offer.Id) is not { IsStructure: true }) return false;
            aliceDraft = offer;
            SelectedConstructionId = offer.Id;
        }
        Revision++;
        return true;
    }

    public void CancelAlicePlacement()
    {
        if (aliceDraft == null) return;
        aliceDraft = null;
        SelectedConstructionId = LandId;
        Revision++;
    }

    private bool PlaceAliceItem(Tile destination, bool flipped)
    {
        if (alice == null || aliceDraft is not { } offer || offer.Id != SelectedConstructionId ||
            alice.Fragments < offer.Cost) return false;
        var item = Item(offer.Id);
        if (flipped && !AllowsFlip(item) || !FitsEdit(null, destination, item, flipped)) return false;
        alice.Fragments -= offer.Cost;
        land.Add(destination);
        InstallSite(destination, item, 0, flipped, null);
        RecordQuestAction("req_building", item.Id);
        RecordDailyAction("build", item.Id);
        CancelAlicePlacement();
        Status = FormatMessage($"已摆放{item.Name}");
        return true;
    }

    private void WriteAlice(BinaryWriter writer)
    {
        // Version 46 has an optional fixed-size appendix after the embedded island.
        // No pending editor transaction is serialized; exiting a preview is always free.
        if (alice == null) return;
        foreach (int dice in alice.Dice) writer.Write(dice);
        writer.Write(alice.Chests);
        writer.Write(alice.Player);
        writer.Write(alice.Queen);
        writer.Write(alice.Steps);
        writer.Write(alice.Opened);
        writer.Write(alice.PatrolAt);
        writer.Write(alice.RestUntil);
        writer.Write(alice.Fragments);
        writer.Write((byte)((alice.Heart ? 1 : 0) | (alice.Caught ? 2 : 0) | (alice.Won ? 4 : 0)));
        writer.Write((sbyte)alice.PendingChest);
    }

    private bool ReadAlice(BinaryReader reader, long timestamp)
    {
        long remaining = reader.BaseStream.Length - reader.BaseStream.Position - sizeof(uint);
        if (remaining != 7 * sizeof(int) + 2 * sizeof(long) + 10) return false;
        var run = new AliceRun();
        for (int i = 0; i < run.Dice.Length; ++i)
        {
            run.Dice[i] = reader.ReadInt32();
            if (run.Dice[i] < 0) return false;
        }
        for (int i = 0; i < run.Chests.Length; ++i)
        {
            byte position = reader.ReadByte();
            if (position is 0 or >= AliceBoard.Finish || i > 0 && position <= run.Chests[i - 1]) return false;
            run.Chests[i] = position;
        }
        run.Player = reader.ReadByte();
        run.Queen = reader.ReadByte();
        run.Steps = reader.ReadByte();
        run.Opened = reader.ReadByte();
        run.PatrolAt = reader.ReadInt64();
        run.RestUntil = reader.ReadInt64();
        run.Fragments = reader.ReadInt32();
        byte flags = reader.ReadByte();
        run.Heart = (flags & 1) != 0;
        run.Caught = (flags & 2) != 0;
        run.Won = (flags & 4) != 0;
        run.PendingChest = reader.ReadSByte();
        if (flags > 7 || run.Player >= AliceBoard.Finish || run.Queen >= AliceBoard.Finish || run.Opened > 15 ||
            run.Steps > AliceBoard.StepsPerRest || run.Fragments < 0 ||
            run.PendingChest < -1 || run.PendingChest >= AliceBoard.Treasure.Count ||
            run.PendingChest >= 0 && run.Opened == 0 ||
            (run.Caught || run.Won) && run.Player != 0 ||
            (run.Steps == AliceBoard.StepsPerRest) != (run.RestUntil != 0) ||
            run.PatrolAt == 0 && (run.Player != 0 || run.Queen != 0) ||
            !ValidDeadline(run.PatrolAt, AliceBoard.QueenInterval) ||
            !ValidDeadline(run.RestUntil, AliceBoard.RestSeconds)) return false;
        alice = run;
        return true;

        bool ValidDeadline(long deadline, int seconds) => deadline == 0 ||
            deadline >= DateTimeOffset.MinValue.ToUnixTimeMilliseconds() && deadline <= timestamp + seconds * 1000L;
    }
}
