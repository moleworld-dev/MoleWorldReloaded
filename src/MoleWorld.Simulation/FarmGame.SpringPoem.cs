using System.Text.Json;

namespace MoleWorld.Simulation;

public readonly record struct SpringChapter(int Item, int Bonus, int Pink, int Blue, int Yellow)
{
    public int Total => Pink + Blue + Yellow;
    public int ColorAt(int position) => position < 0 || position >= Total ? -1 :
        position < Pink ? 0 : position < Pink + Blue ? 1 : 2;
    public int Price(int position) => 5 * (ColorAt(position) + 1);
    public int FullMask => (1 << Total) - 1;
}

public static class SpringPoem
{
    // Stage 0, 1, 2 in setRewardButtonStateWihtStageIndex: and onButtonGetReward.
    public static IReadOnlyList<SpringChapter> Chapters { get; } = Array.AsReadOnly<SpringChapter>(
        [new(16352, 300, 2, 2, 1), new(16364, 500, 3, 2, 2), new(16348, 800, 4, 3, 3)]);
    public const int FirstSpirit = 100033, FirstNote = 100036;
    public static bool IsCoupon(int id) => id is >= FirstSpirit and < FirstNote + 3;

    public static IReadOnlyList<ManorCoupon> Coupons { get; } = LoadCoupons();
    private static IReadOnlyList<ManorCoupon> LoadCoupons()
    {
        using var stream = typeof(SpringPoem).Assembly.GetManifestResourceStream("MoleWorld.SpringCoupons.json")!;
        using var doc = JsonDocument.Parse(stream);
        return Array.AsReadOnly(doc.RootElement.EnumerateArray().Select(r =>
            new ManorCoupon(r[0].GetInt32(), r[1].GetString()!, r[2].GetString()!, 0, 0, 0)).ToArray());
    }

    // Exchange ratios were downloaded. The offline event trades one spirit for
    // its own note, leaving the permanent Lahm Home offers and their order intact.
    internal static IReadOnlyList<CouponOffer> Offers { get; } = Array.AsReadOnly(ManorCoupons.Offers.Concat(
        Enumerable.Range(0, 3).Select(i => new CouponOffer(FirstNote + i, 1, [new(FirstSpirit + i, 1)]))).ToArray());
}

public sealed partial class FarmGame
{
    private int[]? springCoupons;
    private int springDraft = -1;
    public bool SpringStarted => springCoupons != null;
    public int SpringStage { get; private set; }
    public int SpringNotes { get; private set; }
    public int SpringPendingItem => springDraft < 0 ? 0 : SpringPoem.Chapters[springDraft].Item;

    public bool SpringCanPlay(int chapter) => (uint)chapter < SpringPoem.Chapters.Count &&
        (chapter < SpringStage || chapter == SpringStage && SpringNotes == SpringPoem.Chapters[chapter].FullMask);

    public bool SpringFilled(int chapter, int position) => (uint)chapter < SpringPoem.Chapters.Count &&
        (uint)position < SpringPoem.Chapters[chapter].Total &&
        (chapter < SpringStage || chapter == SpringStage && (SpringNotes & (1 << position)) != 0);

    private void EarnSpringSpirit(bool friendGift)
    {
        if (!SpringStarted || SpringStage == SpringPoem.Chapters.Count) return;
        // The event service chose the drops. Only active replays participate.
        AddCoupons(SpringPoem.FirstSpirit + (friendGift ? 2 : Random.Shared.Next(2)), 1);
    }

    // sendNotesAndNumToServer (0x1abf84) uses no more than the current score
    // requires. Unused notes stay in the exchange center for the next chapter.
    public int OpenSpringPoem()
    {
        if (!SpringStarted)
        {
            springCoupons = new int[6];
            Revision++;
        }
        if (SpringStage >= SpringPoem.Chapters.Count) return 0;
        var chapter = SpringPoem.Chapters[SpringStage];
        int used = 0;
        for (int i = 0; i < chapter.Total; ++i)
        {
            if (SpringFilled(SpringStage, i)) continue;
            int slot = chapter.ColorAt(i) + 3;
            if (springCoupons![slot] == 0) continue;
            springCoupons[slot]--;
            SpringNotes |= 1 << i;
            used++;
        }
        if (used != 0) Revision++;
        return used;
    }

    public bool BuySpringNote(int chapter, int position)
    {
        if (!SpringStarted || chapter != SpringStage || (uint)chapter >= SpringPoem.Chapters.Count ||
            springDraft >= 0 || SpringFilled(chapter, position)) return false;
        int price = SpringPoem.Chapters[chapter].Price(position);
        if (price == 0 || BonusCurrency < price) return false;
        BonusCurrency -= price;
        SpringNotes |= 1 << position;
        Revision++;
        return true;
    }

    public bool BeginSpringPlacement(int chapter)
    {
        if (chapter != SpringStage || !SpringCanPlay(chapter) || HasActivityPlacement) return false;
        springDraft = chapter;
        SelectedConstructionId = SpringPendingItem;
        Revision++;
        return true;
    }

    public void CancelSpringPlacement()
    {
        if (springDraft < 0) return;
        springDraft = -1;
        SelectedConstructionId = LandId;
        Revision++;
    }

    private bool PlaceSpringItem(Tile site, bool flipped)
    {
        if (springDraft != SpringStage || !SpringCanPlay(SpringStage) || SpringPendingItem != SelectedConstructionId) return false;
        var reward = SpringPoem.Chapters[SpringStage];
        var item = Item(reward.Item);
        if (flipped && !AllowsFlip(item) || !FitsEdit(null, site, item, flipped)) return false;
        // EditMenuLayer.onButtonOkSelected: (0x4d964) awards both balances here.
        land.Add(site);
        InstallSite(site, item, 0, flipped, IsTimedProducer(item) ? lastTime : null);
        RecordQuestAction("req_building", item.Id);
        RecordDailyAction("build", item.Id);
        Coins = AddReward(Coins, reward.Bonus);
        Experience = AddReward(Experience, reward.Bonus);
        SpringStage++;
        SpringNotes = 0;
        CancelSpringPlacement();
        Status = FormatMessage($"已摆放{item.Name}");
        return true;
    }

    private void WriteSpringPoem(BinaryWriter writer)
    {
        if (springCoupons == null) return;
        writer.Write((byte)SpringStage);
        writer.Write((ushort)SpringNotes);
        foreach (int balance in springCoupons) writer.Write(balance);
    }

    private bool ReadSpringPoem(BinaryReader reader)
    {
        if (reader.BaseStream.Length - reader.BaseStream.Position < 3 + 6 * sizeof(int) + sizeof(uint)) return false;
        SpringStage = reader.ReadByte();
        SpringNotes = reader.ReadUInt16();
        if (SpringStage > SpringPoem.Chapters.Count || SpringNotes >
            (SpringStage == SpringPoem.Chapters.Count ? 0 : SpringPoem.Chapters[SpringStage].FullMask)) return false;
        springCoupons = new int[6];
        for (int i = 0; i < springCoupons.Length; ++i)
        {
            springCoupons[i] = reader.ReadInt32();
            if (springCoupons[i] < 0) return false;
        }
        return true;
    }
}
