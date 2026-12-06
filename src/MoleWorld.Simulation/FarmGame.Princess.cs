namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    public const int PrincessVillaId = 6009, PrincessId = 23001;
    private long? princessCooldown;
    public bool PrincessInManor => princessCooldown.HasValue;

    private int PrincessVillaGrade()
    {
        foreach (var pair in upgrades)
            if (GetStructureId(pair.Key) == PrincessVillaId && land.Contains(pair.Key)) return pair.Value;
        return 0;
    }

    // MCNpcActor.enterGiftMode truncates the upgraded diameter before multiplying by tileWidth.
    public int PrincessRadiusInTileWidths => (Item(PrincessId).Field("affected_x") + PrincessVillaGrade()) / 2;

    public int PrincessGiftRemaining(DateTimeOffset now)
    {
        if (princessCooldown is not long previous) return -1;
        int grade = PrincessVillaGrade();
        int interval = Item(PrincessId).Field("use_cool_down") / (grade == 1 ? 2 : grade == 2 ? 4 : 1);
        long elapsed = Math.Max(lastTime, now.ToUnixTimeMilliseconds()) - previous;
        return (int)Math.Max(0, (interval * 1000L - elapsed + 999) / 1000);
    }

    public int ReceivePrincessGift(int nearbyResidents, DateTimeOffset now)
    {
        Observe(now);
        if (PrincessGiftRemaining(now) != 0) return 0;
        int recipients = Math.Clamp(nearbyResidents, 0, Math.Min(6, ResidentCount));
        if (recipients == 0)
        {
            Status = "摩尔们离么么公主太远了，等靠近些才能得到么么公主的奖励哦！";
            return 0;
        }
        int experience = recipients * BoostedExperience(Item(PrincessId).Field("update_out_exp"));
        Experience = AddReward(Experience, experience);
        princessCooldown = lastTime;
        Status = FormatMessage($"么么公主为 {recipients} 位摩尔赐福，获得 {experience} 经验");
        Revision++;
        return experience;
    }

    private void WritePrincess(BinaryWriter writer) => writer.Write(princessCooldown ?? long.MinValue);

    private bool ReadPrincess(BinaryReader reader, long timestamp)
    {
        if (reader.BaseStream.Length - reader.BaseStream.Position < 12) return false;
        long value = reader.ReadInt64();
        if (value == long.MinValue) return true;
        if (!ValidTime(value) || value > timestamp) return false;
        princessCooldown = value;
        return true;
    }
}
