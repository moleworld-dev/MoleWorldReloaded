namespace MoleWorld.Simulation;

public readonly record struct StampOffer(int Row, int ItemId, int Quantity, int Cost);
public enum StampExchangeResult { Available, Exchanged, NeedFootprints, ShelfChanged }

public sealed partial class FarmGame
{
    // The retail server supplied the rows. These are unmodified, warehouse-compatible
    // retail props offered on a deterministic offline rotation.
    private static readonly int[] stampDecorations =
    [
        14001, 14011, 14038, 14025, 14052, 14253, 14039, 14042,
        14003, 14027, 14065, 14096, 14006, 14031, 14090, 14103
    ];
    private byte exchangedStampRows;
    public int StampOfferCount => DailyDate.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? 8 : 4;

    public StampOffer StampOfferAt(int row)
    {
        if ((uint)row >= StampOfferCount) throw new ArgumentOutOfRangeException(nameof(row));
        int item = stampDecorations[(DailyDate.DayNumber + row * 3) % stampDecorations.Length];
        return new(row, item, row % 4 == 1 ? 2 : 1, 1 + row % 4);
    }

    public bool ExchangedStampRow(int row) => (uint)row < StampOfferCount && (exchangedStampRows & (1 << row)) != 0;

    public StampExchangeResult StampExchangeStatus(DateOnly offerDate, int row)
    {
        if (offerDate != DailyDate || (uint)row >= StampOfferCount) return StampExchangeResult.ShelfChanged;
        if (ExchangedStampRow(row)) return StampExchangeResult.Exchanged;
        return Footprints < StampOfferAt(row).Cost ? StampExchangeResult.NeedFootprints : StampExchangeResult.Available;
    }

    public bool RedeemStampOffer(DateOnly offerDate, int row, DateTimeOffset now)
    {
        OpenDaily(now);
        if (StampExchangeStatus(offerDate, row) != StampExchangeResult.Available) return false;
        var offer = StampOfferAt(row);
        for (int i = 0; i < offer.Quantity; i++) storedStructures.Add(new(offer.ItemId, 0, false, null));
        Footprints -= offer.Cost;
        exchangedStampRows |= (byte)(1 << row);
        Revision++;
        return true;
    }

    private bool ReadStampExchange(BinaryReader reader)
    {
        if (reader.BaseStream.Length - reader.BaseStream.Position <= sizeof(uint)) return false;
        exchangedStampRows = reader.ReadByte();
        return dailyDay < 0 ? exchangedStampRows == 0 : exchangedStampRows < (1 << StampOfferCount);
    }
}
