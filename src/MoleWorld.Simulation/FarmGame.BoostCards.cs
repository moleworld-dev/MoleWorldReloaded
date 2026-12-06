namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    private readonly record struct ActiveBoostCard(CatalogItem Item, long StartedAt)
    {
        internal long Remaining(long time) => StartedAt + Item.WiltSeconds * 1000L - time;
    }

    private ActiveBoostCard? experienceCard, goldCard;

    private ActiveBoostCard? ActiveCard(bool experience, long time)
    {
        var card = experience ? experienceCard : goldCard;
        return card is {} active && active.Remaining(time) > 0 ? active : null;
    }

    public int GetActiveBoostCard(bool experience, DateTimeOffset now) =>
        ActiveCard(experience, Math.Max(lastTime, now.ToUnixTimeMilliseconds()))?.Item.Id ?? 0;

    public int BoostCardRemainingSeconds(bool experience, DateTimeOffset now)
    {
        long time = Math.Max(lastTime, now.ToUnixTimeMilliseconds());
        return ActiveCard(experience, time) is {} card ? (int)((card.Remaining(time) + 999) / 1000) : 0;
    }

    public bool BuyBoostCard(int id, DateTimeOffset now)
    {
        if (ManorCatalog.Default.FindItem(id) is not { Type: 28, ShopType: 1, WiltSeconds: > 0 } item) return false;
        Observe(now);
        bool experience = item.RewardExperience > 0;
        if (ActiveCard(experience, lastTime).HasValue || !Pay(item)) return false;
        var card = new ActiveBoostCard(item, lastTime);
        if (experience) experienceCard = card;
        else goldCard = card;
        Status = item.Name + "已生效";
        Revision++;
        return true;
    }

    private int BoostedExperience(int amount) => BoostedAmount(amount, true, lastTime);
    private int BoostedGold(int amount) => BoostedAmount(amount, false, lastTime);

    private int BoostedAmount(int amount, bool experience, long time)
    {
        if (ActiveCard(experience, time) is not {} card) return amount;
        int percent = experience ? card.Item.RewardExperience : card.Item.RewardGold;
        return (int)Math.Min(int.MaxValue, ((long)amount * percent + 99) / 100);
    }

    private void WriteBoostCard(BinaryWriter writer, bool experience)
    {
        var card = ActiveCard(experience, lastTime);
        writer.Write(card?.Item.Id ?? 0);
        if (card.HasValue) writer.Write(card.Value.StartedAt);
    }

    private static bool ReadBoostCard(BinaryReader reader, bool experience, long timestamp, out ActiveBoostCard? card)
    {
        card = null;
        // The final four bytes belong to the save checksum.
        if (reader.BaseStream.Length - reader.BaseStream.Position < 8) return false;
        int id = reader.ReadInt32();
        if (id == 0) return true;
        if (reader.BaseStream.Length - reader.BaseStream.Position < 12 ||
            ManorCatalog.Default.FindItem(id) is not { Type: 28, ShopType: 1, WiltSeconds: > 0 } item ||
            (item.RewardExperience > 0) != experience) return false;
        long start = reader.ReadInt64();
        if (!ValidTime(start) || start > timestamp) return false;
        card = new(item, start);
        return true;
    }
}
