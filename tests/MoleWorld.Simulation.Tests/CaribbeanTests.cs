using MoleWorld.Simulation;

internal static class CaribbeanTests
{
    private sealed class Roll(int value):Random { public override int Next(int maxValue)=>value; }
    internal static void SupplySeaSouls(FarmGame game, int amount)
    {
        int index = ManorCoupons.Offers.Select((o, i) => (o, i)).Single(e => e.o.RewardId == FarmGame.SeaSoulItemId).i;
        game.AddCoupons(100014, amount);
        for (int n = 0; n < amount; n += 5)
            if (!game.ExchangeCoupons(index)) throw new InvalidOperationException("Could not exchange flowers for sea souls.");
    }
    internal static void Run(DateTimeOffset now)
    {
        var map=new FarmMap(20,18,new(8,8),[]);
        var game=LivestockTests.FundedProfile(map,now,shells:180);
        void Check(bool ok,string reason) { if(!ok) throw new InvalidOperationException(reason); }
        void Reload()
        {
            Check(FarmGame.TryLoad(map,game.Save(),now,out var copy),"Caribbean save rejected");
            game=copy;
        }
        void EarnSouls()
        {
            Check(game.BeginDivine(now, new Roll(55)) && game.ClaimDivine(),"Native divination could not supply sea souls");
        }
        Check(FarmGame.CaribbeanSites.Count==5 && FarmGame.CaribbeanSites.All(s=>s.Pools.Length==3 &&
            s.Pools.All(p=>p.Sum(g=>g.Weight)==100)),"Caribbean 15 original pools");
        Check(!game.CaribbeanStarted && !game.AdvanceCaribbean(5,now),"Activity must be entered first");
        game.EnterCaribbean();
        Reload();
        Check(game.CaribbeanStarted && game.CaribbeanReached==0 && game.CaribbeanAttempts(1,0,now)==0 &&
            !game.DiveCaribbean(1,0,now) && !game.AdvanceCaribbean(5,now),"Fresh Caribbean voyage starts before Moonlight Ridge");
        int[] distances=[3000,4000,3000,5000,4000];
        for(int site=1;site<=5;site++)
        {
            int distance=distances[site-1];
            Check(game.CaribbeanDistanceLeft==distance && game.CaribbeanLegMiles==distance && !game.DiveCaribbean(site,0,now),
                "Segment length and locked site");
            EarnSouls();
            int gold=game.Coins,xpBefore=game.Experience;
            Check(game.AdvanceCaribbean(5,now) && game.Coins==gold+50 && game.Experience==xpBefore+50 && game.CaribbeanMiles==500,
                "Five sea souls donation and payout");
            Reload();
            game.EnterCaribbean();
            Check(game.CaribbeanReached==site-1 && game.CaribbeanDistanceLeft==distance-500,"Resume a partial leg");
            SupplySeaSouls(game,distance/100-5+(site==1 ? 5 : 0));
            while(game.CaribbeanDistanceLeft>500)
            {
                int before=game.Coins, previous=game.CaribbeanMiles, experience=game.Experience;
                Check(game.AdvanceCaribbean(10,now) && game.Coins==before+120 && game.Experience==experience+120 &&
                    game.CaribbeanMiles==previous+1000,"Thousand mile donation and payout");
                Reload();
            }
            Check(game.CaribbeanDistanceLeft==500 && game.AdvanceCaribbean(site==1 ? 10 : 5,now) &&
                game.CaribbeanReached==site && game.CaribbeanMiles==0 && game.SeaSouls==0,"Unlock a single port, even on overshoot");
            Reload();
            Check(game.CaribbeanRestSeconds(now)==(site==5 ? 0 : 64800),"Rest at all intermediate ports");
            Check(game.CaribbeanAttempts(site,0,now)==3 && game.CaribbeanAttempts(site,2,now)==1,"New port counters");
            for(int depth=0;depth<3;depth++)
            {
                var gifts=FarmGame.CaribbeanSites[site-1].Pools[depth];
                int index=Array.FindIndex(gifts,g=>g.Id>1000);
                int roll=gifts.Take(index).Sum(g=>g.Weight)+1;
                int id = gifts[index].Id;
                bool pet = FarmGame.IsManorPet(ManorCatalog.Default.FindItem(id));
                int before = game.OwnedCount(id);
                int money=game.Coins,shells=game.BonusCurrency;
                Check(game.DiveCaribbean(site,depth,now,new Roll(roll)) && game.CaribbeanPrizeId==gifts[index].Id &&
                    game.Coins==money-(depth==0 ? 500 : 0) && game.BonusCurrency==shells-5*depth,"Original depth cost/object");
                Reload();
                Check(!game.DiveCaribbean(site,depth,now) && game.ClaimCaribbean() && !game.ClaimCaribbean(),
                    "Pending physical loot is paid once");
                if (!pet)
                {
                    Check(game.PlacingCaribbeanPrize && !game.PlaceConstruction(new Tile(-3,-3),now) &&
                        game.CaribbeanPrizeId==id && game.InventoryCount(id)==0,"Invalid sites keep the paid prize pending");
                    Reload();
                    Check(!game.PlacingCaribbeanPrize && game.CaribbeanPrizeId==id && game.ClaimCaribbean(),
                        "A restart before committing restores the exact draw");
                    var siteTile=(from y in Enumerable.Range(0,map.Height) from x in Enumerable.Range(0,map.Width)
                                  let t=new Tile(x,y) where game.CanPreviewPlacement(null,t,id,false,false) select t).First();
                    int coins=game.Coins, paidShells=game.BonusCurrency;
                    Check(game.PlaceConstruction(siteTile,now) && game.GetStructureId(siteTile)==id && game.Coins==coins &&
                        game.BonusCurrency==paidShells && !game.ClaimCaribbean(),"Place once for free");
                }
                Reload();
                Check(game.OwnedCount(id)==before+1 && game.CaribbeanPrizeId==0 && game.InventoryCount(id)==0 &&
                    (!pet || game.ActivePets.Any(actor=>actor.Id==id)),"The claimed prize survives reload in its original location");
            }
            Check(!game.DiveCaribbean(site,2,now),"Deep search exceeded source slot's daily quota");
            if(site==5) break;
            Check(game.CaribbeanDeparturePrice(now)==19 && game.CaribbeanDeparturePrice(now.AddSeconds(1))==18 &&
                game.CaribbeanDeparturePrice(now.AddHours(18))==0 && !game.AdvanceCaribbean(5,now),"Original eighteen-hour stop");
            if(site==1)
            {
                int funds=game.BonusCurrency;
                Check(game.ResumeCaribbean(now) && game.BonusCurrency==funds-19 && !game.ResumeCaribbean(now),"Paid departure price");
            }
            now=now.AddDays(1);
            Check(!game.ResumeCaribbean(now) && game.CaribbeanRestSeconds(now)==0,"Expired prompt cannot charge again");
            Check(game.CaribbeanAttempts(site,2,now)==1,"China date did not refresh treasure counts");
        }
        Check(game.CaribbeanReached==5 && game.CaribbeanDistanceLeft==0 && !game.AdvanceCaribbean(10,now),"Final port stays open for salvage");
        now=now.AddDays(1);
        int beforeTickets=game.RewardTickets;
        foreach(var prize in new[] {701,702,705,712})
        {
            var pool=FarmGame.CaribbeanSites[0].Pools[0];
            int i=Array.FindIndex(pool,p=>p.Id==prize);
            var p=pool[i];
            now=now.AddDays(1);
            int money=game.Coins,xp=game.Experience,soul=game.SeaSouls;
            Check(game.DiveCaribbean(1,0,now,new Roll(pool.Take(i).Sum(x=>x.Weight)+(i==0 ? 0 : 1))) &&
                game.ClaimCaribbean(),"Native currency award lost");
            Check(game.Coins==money-500+(prize==701?p.Count:0) && game.Experience==xp+(prize==702?p.Count:0) &&
                game.SeaSouls==soul+(prize==712?p.Count:0),"Wrong treasure currency amount");
        }
        Check(game.RewardTickets==beforeTickets+1,"Divine ticket was not added to the existing ticket balance");
        now=now.AddDays(1);
        int balance=game.Coins, owned=game.OwnedCount(16007);
        Check(game.DiveCaribbean(1,0,now,new Roll(98)) && game.ClaimCaribbean() && game.PlacingCaribbeanPrize &&
            game.AbandonCaribbeanPlacement() && !game.AbandonCaribbeanPlacement(),"Explicit discard is single use");
        Reload();
        Check(game.CaribbeanPrizeId==0 && game.OwnedCount(16007)==owned && game.Coins==balance-500 &&
            game.CaribbeanAttempts(1,0,now)==2,"Discarding a prize does not issue a refund");
        Console.WriteLine("PASS Red Maple departure, five distances, 15 pools, stops, placement, discard, and save recovery.");
    }
}
