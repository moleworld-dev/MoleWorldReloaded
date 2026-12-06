using MoleWorld.Simulation;

internal static class StampExchangeTests
{
    internal static void Run()
    {
        var time = new DateTimeOffset(2026,1,16,12,0,0,TimeSpan.Zero);
        var map = new FarmMap(22,20,new(3,3),[new(12,12)]);
        var game = new FarmGame(map, time.AddDays(-1));
        Check(game.SignDaily(time.AddDays(-1)) && game.SignDaily(time) &&
              FarmGame.TryLoad(map, game.Save(), time, out game) && game.Footprints == 2 &&
              game.StampOfferCount == 4 && !game.ExchangedStampRow(1), "current save retains a two-day stamp balance");
        var friday = game.DailyDate;
        var gift = game.StampOfferAt(1);
        Check(gift.Quantity == 2 && gift.Cost == 2 && !game.RedeemStampOffer(friday,3,time) &&
              game.Footprints == 2 && game.StoredStructures.Count == 0,"insufficient balance keeps both ledgers unchanged");
        Check(game.RedeemStampOffer(friday,1,time) && !game.RedeemStampOffer(friday,1,time) &&
              game.StoredCount(gift.ItemId)==2 && game.Footprints==0,"atomic two-piece reward and same-day deduplication");
        Check(FarmGame.TryLoad(map,game.Save(),time.AddHours(-5),out game) &&
              game.ExchangedStampRow(1) && game.StoredCount(gift.ItemId)==2,"restart before placing any item");
        Check(game.PlaceStored(gift.ItemId,0,new(8,8),false,time) && game.StoredCount(gift.ItemId)==1 &&
              game.GetStructureId(new(8,8))==gift.ItemId,"shared warehouse redeploys a single unit");
        time=time.AddDays(1);
        Check(!game.RedeemStampOffer(friday,1,time) && game.StampOfferCount==8 && !game.ExchangedStampRow(1) &&
              game.StampOfferAt(1).ItemId!=gift.ItemId && game.SignDaily(time),"old confirmation cannot buy tomorrow's slot");
        Check(game.RedeemStampOffer(game.DailyDate,0,time) && game.Footprints==0 &&
              !game.RedeemStampOffer(friday,0,time.AddDays(-1)),"a single daily stamp can always buy a gift");
        var seen = new HashSet<int>();
        for (int day=1;day<=16;day++)
        {
            var now=time.AddDays(day);
            game.OpenDaily(now);
            for (int row=0;row<game.StampOfferCount;row++)
            {
                var offer=game.StampOfferAt(row);
                var item=ManorCatalog.Default.FindItem(offer.ItemId)!;
                Check(item.IsStructure && item.Type==14 && (item.Field("store_able")&1)!=0 && !FarmGame.IsTimedProducer(item) &&
                      item.BuildSeconds==0 && item.Field("limit_count")==0,"shelf items can enter and leave shared stock");
                seen.Add(item.Id);
            }
            Check(game.SignDaily(now) && game.RedeemStampOffer(game.DailyDate,0,now),"sustainable affordable daily row");
        }
        Check(seen.Count==16 && FarmGame.TryLoad(map,game.Save(),time.AddDays(16),out _) ,"all 16 retail objects are valid stock");
        Console.WriteLine("Stamp exchange: stamp balance persistence, atomic multi-unit debit, shared warehouse, date rollback, and 16-day rotation passed.");
    }

    private static void Check(bool ok,string what)
    {
        if (!ok) throw new InvalidOperationException("Stamp exchange: "+what);
    }
}
