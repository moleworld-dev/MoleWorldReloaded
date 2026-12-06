using MoleWorld.Simulation;

internal static class CaribbeanTests
{
    private sealed class Roll(int value):Random { public override int Next(int maxValue)=>value; }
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
            Check(game.BeginDivine(now) && game.ClaimDivine(),"Native divination could not supply sea souls");
        }
        Check(FarmGame.CaribbeanSites.Count==5 && FarmGame.CaribbeanSites.All(s=>s.Pools.Length==3 &&
            s.Pools.All(p=>p.Sum(g=>g.Weight)==100)),"Caribbean 15 original pools");
        game.EnterCaribbean();
        Check(game.CaribbeanReached==1 && !game.DiveCaribbean(2,0,now) && !game.AdvanceCaribbean(5,now),
            "Fresh Caribbean station/occupation gate");
        for(int site=1;site<=5;site++)
        {
            for(int depth=0;depth<3;depth++)
            {
                var gifts=FarmGame.CaribbeanSites[site-1].Pools[depth];
                int index=Array.FindIndex(gifts,g=>g.Id>1000);
                int roll=gifts.Take(index).Sum(g=>g.Weight)+1;
                int id = gifts[index].Id;
                bool pet = FarmGame.IsManorPet(ManorCatalog.Default.FindItem(id));
                int before = pet ? game.OwnedCount(id) : game.InventoryCount(id);
                int money=game.Coins,shells=game.BonusCurrency;
                Check(game.DiveCaribbean(site,depth,now,new Roll(roll)) && game.CaribbeanPrizeId==gifts[index].Id &&
                    game.Coins==money-(depth==0 ? 500 : 0) && game.BonusCurrency==shells-5*depth,"Original depth cost/object");
                Reload();
                Check(!game.DiveCaribbean(site,depth,now) && game.ClaimCaribbean() && !game.ClaimCaribbean(),
                    "Pending physical loot is paid once");
                Reload();
                if (pet)
                    Check(game.OwnedCount(id) == before + 1 && game.ActivePets.Any(actor => actor.Id == id) &&
                        game.InventoryCount(id) == 0, "a pet reward joins the manor and survives reload");
                else
                    Check(game.InventoryCount(id) == before + 1 && game.CanSelectConstruction(id),
                        "decorative cargo survives reload and can be placed");
            }
            Check(!game.DiveCaribbean(site,2,now),"Deep search exceeded source slot's daily quota");
            if(site==5) break;
            EarnSouls();
            int gold=game.Coins,xp=game.Experience;
            Check(game.AdvanceCaribbean(5,now) && game.Coins==gold+50 && game.Experience==xp+50 && game.CaribbeanMiles==500,
                "Five sea souls donation and payout");
            EarnSouls();
            Check(game.AdvanceCaribbean(5,now) && game.CaribbeanReached==site+1,"Next station did not open");
            Reload();
            if(site<4)
            {
                Check(game.CaribbeanRestSeconds(now)==64800 && !game.AdvanceCaribbean(5,now),"Original eighteen-hour stop");
                if(site==1) { int funds=game.BonusCurrency; Check(game.ResumeCaribbean(now) && game.BonusCurrency==funds-19,"Paid departure price"); }
            }
            now=now.AddDays(1);
            Check(game.CaribbeanAttempts(site,2,now)==1,"China date did not refresh treasure counts");
        }
        Check(game.CaribbeanReached==5 && !game.AdvanceCaribbean(10,now),"Final port should stay open for salvage");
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
    }
}
