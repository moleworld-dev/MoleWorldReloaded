#:property AssemblyName=MoleWorld.Client.Tests
#:property JsonSerializerIsReflectionEnabledByDefault=false
#:project ../../src/MoleWorld.Client/MoleWorld.Client.csproj

using System.Text.Json;
using MoleWorld.Client.Regions;

if (JsonSerializer.IsReflectionEnabledByDefault) throw new Exception("Reflection should be disabled.");
var path = args.Length == 0 ? "assets/regions/golden-island/GoldenIslandMap.json" : args[0];
var map = JsonSerializer.Deserialize(File.ReadAllBytes(path),IslandJson.Default.IslandMap)!;
string? snapshotDirectory=args.Length>=2 ? Path.GetFullPath(args[1]) : null;
void Snapshot(string name,string json)
{
    if (snapshotDirectory==null) return;
    Directory.CreateDirectory(snapshotDirectory);
    File.WriteAllText(Path.Combine(snapshotDirectory,name),json);
}
long now = 123456789;
var game = new GoldenIslandGame(map,null,clock:()=>now);

void Require(bool result, string message)
{
    if (!result) throw new Exception(message);
}
void VerifyApartmentQueue()
{
    long start = now;
    long clock = start;
    var apartment = new GoldenIslandGame(map, null, clock: () => clock);
    for (int i = 0; i < 6; ++i) apartment.Hire(clock);
    int seconds = map.Economy.HireSeconds;
    long firstDue = apartment.State.HireReady;
    Require(apartment.State.Hiring == 5 && firstDue == start + seconds && apartment.State.Staff == 0,
        "Apartment recruitment reserves at most five places");
    Require(apartment.HireSpeedCost(start) == 5 && apartment.HireSpeedCost(firstDue - 7200) == 2 &&
        apartment.HireSpeedCost(firstDue - 7199) == 1 && apartment.HireSpeedCost(firstDue - 1) == 1 &&
        apartment.HireSpeedCost(firstDue) == 0, "Apartment charges whole hours, capped at five shells");
    apartment.State.Potatoes = 0;
    Require(!apartment.SpeedHire(start, firstDue) && apartment.State.Hiring == 5, "Insufficient shells preserve every place");
    apartment.State.Potatoes = 10;
    clock = firstDue + 1;
    Require(!apartment.SpeedHire(clock, firstDue) && apartment.State.Potatoes == 10 &&
        apartment.State.Hiring == 4 && apartment.State.Staff == 1, "An expired confirmation cannot speed the next worker");
    long secondDue = apartment.State.HireReady;
    clock = secondDue - 7199;
    Require(apartment.SpeedHire(clock, secondDue) && apartment.State.Hiring == 3 && apartment.State.Staff == 2 &&
        apartment.State.Potatoes == 9 && apartment.State.HireReady == clock + seconds,
        "Speeding the head of a queue starts one fresh interval for the next worker");
    string saved = apartment.ExportSave();
    clock += 2L * seconds + 90;
    apartment = new(map, saved, clock: () => clock);
    Require(apartment.State.Hiring == 1 && apartment.State.Staff == 4 && apartment.State.HireReady == clock + seconds - 90,
        "Two recruits arrive offline while the remaining recruit keeps 90 seconds of progress");
    clock -= 2L * seconds;
    apartment.AdvanceTimers(clock);
    Require(apartment.State.HireReady == clock + seconds && apartment.State.Staff == 4,
        "Moving the clock behind the start resets the current interval once");
    clock += seconds;
    apartment = new(map, apartment.ExportSave(), clock: () => clock);
    Require(apartment.State.Staff == 5 && apartment.State.Hiring == 0 && apartment.State.HireReady == 0,
        "The last recruit is credited exactly once");
}
VerifyApartmentQueue();
void Arrive()
{
    for (int i=0; i<60 && game.Walking; i++) game.Step(1);
    Require(!game.Walking,"Could not reach destination");
}
void Visit(int id)
{
    game.ToBuilding(map.Objects.Single(o => o.Id==id),()=>now);
    Arrive();
}

Visit(30002);
Require(game.State.Coins==63_680 && game.State.Experience==63_260,"First VIP3 harvest and task 1");
Visit(30002);
Require(game.State.Coins==63_680,"House cooldown");
Visit(30101);
Require(game.State.MelonReady==0,"Fruit shop needs a worker");
int attempts=0;
foreach (var pair in map.Walkable.OrderBy(p => Math.Abs(p[0]-83)+Math.Abs(p[1]-16)))
{
    if (game.State.Cacti.Count==4) break;
    if (!game.Planting) game.TogglePlanting();
    game.ToPoint(IslandTile.Read(pair).Center);
    Arrive();
    if (++attempts>100) throw new Exception("Cannot plant four legal cacti");
}
Require(game.State.Cacti.Count==4 && game.State.Coins==61_280 && game.State.CactusQuestDone,"Cactus task");
Require(game.State.Popularity==63_260 && game.State.Potatoes==13 && game.State.Experience==64_284,
    "Four cacti receive the tier-three placement rates, followed by the quest reward");
Visit(30001);
Require(game.State.Hiring==0,"Walking up to the apartment must not recruit anyone");
game.Hire(now);
Require(game.State.NextQuest==4 && game.State.Hiring==1 && game.State.HireReady==now+21600,"Real six-hour hiring queue");
game.SpeedHire(now);
Require(game.State.Staff==1 && game.State.NextQuest==5 && game.State.Potatoes==9,"First hire and quest speed-up");
Visit(30101);
Require(game.State.MelonReady==now+300 && game.AvailableStaff==0,"Worker and stock reserved");
Visit(30101);
Require(game.State.Coins==61_230,"Cannot collect early");
game.SpeedSale(game.State.Shops[0],now);
Visit(30101);
Require(game.State.NextQuest==7 && game.State.Potatoes==8 && game.State.Coins==61_289 && game.State.Popularity==63_346,
    "First watermelon income and accelerated sale quests");
string original=game.ExportSave();
game=new GoldenIslandGame(map,original,clock:()=>now);
Require(game.ExportSave()==original,"Save round trip");
Visit(30002);
Require(game.State.Coins==61_289,"House timer survives reload");

void Income()
{
    now+=43200;
    Visit(30002);
}
void Build(int id, int number)
{
    var blueprint=game.Blueprint(id);
    game.ToggleBlueprint(blueprint);
    Require(game.PendingBuild==blueprint,"Cannot afford store "+id);
    foreach (var cell in map.Walkable.Reverse())
    {
        game.ToPoint(IslandTile.Read(cell).Center);
        Arrive();
        if (game.PendingBuild==null) break;
    }
    Require(game.State.Shops.Count==number && game.State.Shops[^1].ConstructionReady==now+blueprint.Seconds,
        "Store placement and real construction timer");
}

Income(); Income();
Build(30101,2);
Require(game.State.NextQuest==7,"An unfinished shop satisfied the construction task");
game=new GoldenIslandGame(map,game.ExportSave(),clock:()=>now);
now+=1800; game.AdvanceTimers(now);
Require(game.State.NextQuest==8 && game.State.Shops[1].ConstructionReady==0,"Completed construction after reload");
for (int i=0;i<5;i++)
{
    var shop=game.State.Shops[i%2];
    game.Trade(shop,now);
    now+=300;
    game.Trade(shop,now);
}
Require(game.State.NextQuest==9 && game.State.TaskMelons==5,"Five watermelon sales");
game.Dispatch(now);
Require(game.AvailableStaff==0 && game.State.DispatchReady==now+21600,"Dispatch exclusive assignment");
now+=21600; game.Dispatch(now);
Require(game.State.NextQuest==10 && game.AvailableStaff==1,"Completed original quest 9");

for (int i=0;i<6;i++) game.Hire(now);
Require(game.State.Hiring==5,"Five-place apartment queue");
now+=5*21600;
game=new GoldenIslandGame(map,game.ExportSave(),clock:()=>now);
Require(game.State.Hiring==0 && game.State.Staff==6,"Sequential hires during an offline interval");
while (game.NextExpansion is {} expansion)
{
    for (int harvest=0; game.Level<expansion.Level || game.State.Coins<expansion.Coins; harvest++)
    {
        Require(harvest<3000,"Island income cannot reach the next expansion.");
        Income();
    }
    game.Expand();
}
Require(game.State.Expansion==4 && game.Visible[0]==0,"Four map purchases funded by house income");
var western=map.Economy.Expansions[^1].Extra.Select(IslandTile.Read).MinBy(t=>t.X);
game.ToPoint(western.Center); Arrive();
Require(game.Position==western.Center,"Walk on the newly unlocked far west shore");
for (int id=30102;id<=30104;id++)
{
    Build(id,id-30101+2);
    now+=game.Blueprint(id).Seconds;
    game.AdvanceTimers(now);
}
foreach (var shop in game.State.Shops)
{
    game.Trade(shop,now);
    Require(shop.SaleReady>now,"A purchased shop could not sell its first product");
}
now+=7200;
foreach (var shop in game.State.Shops) game.Trade(shop,now);
while (game.State.Popularity<160000)
{
    var shop=game.State.Shops[^1];
    game.Trade(shop,now);
    Require(shop.SaleReady>now,"Cannot earn popularity from the open stores");
    now=shop.SaleReady;
    game.Trade(shop,now);
}
game.UpgradeHouse(now);
Require(game.State.HouseUpgradeReady==now+86400,"Original restaurant upgrade");
now+=86400; game.AdvanceTimers(now);
Require(game.State.HouseLevel==2 && game.House.Gold==2000,"Higher-level income");
while (game.House.Level < 5)
{
    game.ToggleBlueprint(game.Blueprint(30105));
    Require(game.PendingBuild == null, "The grill must wait for restaurant level five");
    while (game.State.Popularity < game.HousePopularityRequired) FinishSale(game.State.Shops[^1]);
    while (game.State.Coins < game.NextHouse!.Coins) Income();
    Require(game.UpgradeHouse(now), "Reach the next restaurant level before purchasing the grill");
    now = game.State.HouseUpgradeReady;
    game.AdvanceTimers(now);
}
Build(30105, 6);
now += game.Blueprint(30105).Seconds;
game.AdvanceTimers(now);
FinishSale(game.State.Shops[^1]);
var store=game.State.Shops[0];
game.UpgradeShop(store,now);
Require(store.UpgradeReady==now+43200,"Source store upgrade time");
now+=43200; game.AdvanceTimers(now);
game.SelectProduct(store,30203); game.Trade(store,now);
Require(store.Product==30203 && store.SaleReady==now+900,"New tier unlocks mango");
string final=game.ExportSave();
game=new GoldenIslandGame(map,final,clock:()=>now);
Require(game.ExportSave()==final && game.Buildings.Count==8,"All buildings and ongoing sale saved");
int coins=game.State.Coins, shells=game.State.Potatoes;
game.ExchangeShell();
Require(game.State.Coins==coins-1000 && game.State.Potatoes==shells+1,"Repeatable offline shell exchange");
var legacy=new GoldenIslandGame(map,"{\"Coins\":210,\"HasWorker\":true,\"MelonReady\":123456800}",clock:()=>123456789);
Require(legacy.State.Staff==1 && legacy.State.Shops.Count==1 && legacy.State.Shops[0].SaleReady==123456800,
    "Original single-worker/sale save migration");

void FinishSale(IslandShop shop)
{
    if (shop.SaleReady==0) game.Trade(shop,now);
    Require(shop.SaleReady>0,"Store failed to start a sale");
    now=Math.Max(now,shop.SaleReady);
    game.Trade(shop,now);
}
var land=map.Walkable.Concat(map.Economy.Expansions.SelectMany(e=>e.Extra))
    .Select(IslandTile.Read).Distinct().ToArray();
void PlaceIslandItem(IslandDecor item)
{
    bool Placing() => game.PendingDecor != null || game.Planting;
    Require(Placing(), $"No placement for {item.Name} ({item.Id}) at quest {game.State.NextQuest}: {game.Status}");
    if (item.Kind==36)
    {
        var water=game.NearestWaterSite(item);
        Require(water!=null,"No water space for "+item.Name);
        game.ToPoint(water!.Value.Center);
    }
    else
    {
        var start=game.Position;
        foreach (var cell in land.OrderBy(t=>System.Numerics.Vector2.DistanceSquared(t.Center,start)))
        {
            game.ToPoint(cell.Center);
            Arrive();
            if (!Placing()) break;
        }
    }
    Require(!Placing(),"Could not place "+item.Name);
}
void BuyDecor(IslandDecor item)
{
    for (int harvest=0;game.Level<item.Level || game.State.Coins<item.Coins+1000*Math.Max(0,item.Shells-game.State.Potatoes);harvest++)
    {
        Require(harvest<30000,$"Cannot fund {item.Id}: level {game.Level}/{item.Level}, coins {game.State.Coins}, pos {game.Position}, {game.Status}");
        Income();
    }
    while (game.State.Potatoes<item.Shells) game.ExchangeShell();
    if (item.IsAnimal)
    {
        Require(game.BuyAnimal(item, game.Position), "Could not buy " + item.Name);
        return;
    }
    game.ChooseDecor(item);
    PlaceIslandItem(item);
    if (item.BuildSeconds > 0)
    {
        now = game.State.Decor.Last(p => p.Id == item.Id).ConstructionReady;
        game.AdvanceTimers(now);
    }
}
void UnlockSale(IslandShop shop,IslandProduct product)
{
    if (shop.SaleReady!=0) FinishSale(shop);
    while (game.House.Level<product.Level)
    {
        var grill=game.State.Shops.Single(s=>s.Id==30105);
        while (game.State.Popularity<game.HousePopularityRequired) FinishSale(grill);
        game.UpgradeHouse(now);
        Require(game.State.HouseUpgradeReady>now,"House could not upgrade");
        now=game.State.HouseUpgradeReady; game.AdvanceTimers(now);
    }
    while (shop.Level<product.Level)
    {
        game.UpgradeShop(shop,now);
        Require(shop.UpgradeReady>now,"Shop could not upgrade");
        now=shop.UpgradeReady; game.AdvanceTimers(now);
    }
    game.SelectProduct(shop,product.Id);
    Require(shop.Product==product.Id,"Could not select the quest product.");
}
for (int actions=0;game.CurrentQuest is {} q;actions++)
{
    Require(actions<2000,"Quest chain stalled at "+q.Id);
    game.AdvanceTimers(now);
    if (game.State.NextQuest!=q.Id) continue;
    if (q.Kind is "own" or "building")
    {
        int id=q.Targets[0];
        if (id is >=30101 and <=30105)
        {
            Build(id,game.State.Shops.Count+1);
            now+=game.Blueprint(id).Seconds; game.AdvanceTimers(now);
        }
        else BuyDecor(game.Decor(id));
    }
    else if (q.Kind=="harvest")
    {
        var p=map.Economy.Products.Single(p=>p.Id==q.Targets[0]);
        var shop=game.State.Shops.First(s=>s.Id==p.Shop);
        UnlockSale(shop,p);
        FinishSale(shop);
    }
    else if (q.Kind=="work")
    {
        game.Dispatch(now);
        Require(game.State.DispatchStaff==q.Targets[0] && game.State.DispatchSeconds==q.Count,"Wrong dispatch team at "+q.Id);
        now=game.State.DispatchReady; game.Dispatch(now);
    }
    else if (q.Id==79)
    {
        Snapshot("island-before-repair.json",game.ExportSave());
        game.Repair(now);
        Require(game.State.RepairReady==now+18000 && !game.State.ShipReady,"Incorrect wreck repair");
        game=new GoldenIslandGame(map,game.ExportSave(),clock:()=>now);
        now+=18000; game.AdvanceTimers(now);
    }
    else throw new Exception("Unsupported source quest "+q.Id);
}
Require(game.State.NextQuest==92 && game.State.ShipReady,"Did not finish the 91 source quests");
string completed=game.ExportSave();
Snapshot("island-earned.json",completed);
game=new GoldenIslandGame(map,completed,clock:()=>now);
Require(game.ExportSave()==completed && game.State.Decor.Any(d=>d.Id==33001) && game.State.Decor.Any(d=>d.Id==33003),
    "Water props/ship or quest completion changed after reload");
Require(game.State.Fragments.Order().SequenceEqual(new[] {31005,31007}) && game.State.Potatoes<31005,
    "Island quests 81 and 83 must award charts, not their item IDs as shell quantities");
var oldChart=new GoldenIslandGame(map,"{\"CactusQuestDone\":true,\"NextQuest\":92,\"Potatoes\":62017}",clock:()=>now);
Require(oldChart.State.Potatoes==62_025 && oldChart.State.Fragments.Count==2,"Legacy balance plus entry, membership and first-shop medals");
oldChart=new GoldenIslandGame(map,oldChart.ExportSave(),clock:()=>now);
Require(oldChart.State.Fragments.Count==2,"Duplicate migration chart");
game.ChooseDecor(game.Decor(32067));
Require(game.PendingDecor==null && game.Stock(32067)==0,"A ship-exclusive reward was buyable without any stock");

var actualNow=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
var windowCargo=new GoldenIslandGame(map,completed,clock:()=>actualNow-10801);
windowCargo.Sail(801,1,actualNow-10801,new Random(44));
Require(windowCargo.State.SailingCrew==1,"Could not produce a completed voyage for window testing");
Snapshot("island-returning.json",windowCargo.ExportSave());

while (game.State.Potatoes<88) game.ExchangeShell();
foreach (int id in new[] {31006,31008,31009,31011}) game.BuyFragment(id);
Require(game.ChartReady(game.Voyages.Maps[1]) && !game.ChartReady(game.Voyages.Maps[2]),"Incomplete volcano chart");
void CollectCafe(int id)
{
    game.AdvanceTimers(now);
    foreach (int gift in game.CafeRemainingGifts(id))
        Require(game.ClaimCafeGift(id,gift,now), "Actual cafe entitlement "+id+"/"+gift);
}
foreach (int id in new[] {16,17,2,1}) game.AcceptCafe(id,now);
Require(game.State.CafeJobs.Count==3 && game.AvailableStaff==3,"Cafe three-contract limit and named workers");
now+=3*3600; CollectCafe(17);
Require(game.State.Fragments.Contains(31012) && !game.State.Fragments.Contains(31010),"Three-hour cafe voyage fragment");
now+=2*3600;CollectCafe(16);
Require(game.ChartReady(game.Voyages.Maps[2]),"Five-hour cafe fragment unlocked volcano");
now+=3*3600;CollectCafe(2);
foreach (var plan in new[] {(801,1),(802,3),(803,4)})
{
    var pool=game.Pool(plan.Item1,plan.Item2);
    int gold=game.State.Coins, shellsBefore=game.State.Potatoes;
    game.Sail(plan.Item1,plan.Item2,now,new Random(plan.Item1));
    Require(game.State.SailReady==now+10800 && game.State.Coins==gold-pool.Coins && game.State.Potatoes==shellsBefore-pool.Shells,
        "Actual three-hour voyage with the matching crew price");
    int[] cargo=[..game.State.Cargo];
    Require(cargo.Length>0 && cargo.Distinct().Count()==cargo.Length,"Original weighted no-duplicate cargo");
    game=new GoldenIslandGame(map,game.ExportSave(),clock:()=>now);
    Require(cargo.SequenceEqual(game.State.Cargo),"Reload rerolled the vessel cargo");
    game.AdvanceTimers(now+10799);
    Require(game.State.SailingCrew==plan.Item2,"Voyage complete too early");
    now+=10800;game.AdvanceTimers(now);
    Require(game.HasReturnedCargo && game.State.LastCargo.SequenceEqual(cargo) && game.State.SailingCrew==0 &&
        game.State.NextSail==now+game.VoyageCooldown, "Docked crew and member maintenance");
    foreach (int id in cargo)
    {
        Require(game.ClaimShipGift(id,now),"Claim one ship reward");
        if (id > 704) PlaceIslandItem(game.Decor(id));
    }
    var unloaded=game.ExportSave();
    Require(!game.ClaimShipGift(cargo[0],now) && game.ExportSave()==unloaded,"Ship rewards can be claimed twice");
    game.Sail(plan.Item1,plan.Item2,now);
    Require(game.State.SailingCrew==0,"Ship ignored member maintenance");
    now=game.State.NextSail;
}
foreach (var c in game.Voyages.Cafe.Where(c=>!game.State.CafeCompleted.Contains(c.Id)))
{
    game.AcceptCafe(c.Id,now);
    var job=game.State.CafeJobs.Single(j=>j.Id==c.Id);
    if (c.Kind=="work") now=job.Due;
    if (c.Kind=="own")
        for (int i=0;game.CafePhase(c.Id)==2;i++)
        {
            Require(i<c.Count,"Cafe failed to recognize an owned object");
            BuyDecor(game.Decor(c.Target));
        }
    if (c.Kind=="harvest")
    {
        var product=map.Economy.Products.Single(p=>p.Id==c.Target);
        var shop=game.State.Shops.First(s=>s.Id==product.Shop);
        UnlockSale(shop,product);
        for (int i=0;game.CafePhase(c.Id)==2;i++)
        {
            Require(i<c.Count,"Cafe did not count a harvested sale");
            while (game.State.Potatoes<product.Shells) game.ExchangeShell();
            FinishSale(shop);
        }
    }
    int gold=game.State.Coins,xp=game.State.Experience;
    CollectCafe(c.Id);
    Require(game.State.CafeCompleted.Contains(c.Id) && game.State.Coins==gold+c.Gold && game.State.Experience==xp+c.Xp,
        "Cafe payout failed for contract "+c.Id);
}
Require(game.State.CafeCompleted.Count==17 && game.State.CafeJobs.Count==0,"Did not deliver every original cafe contract");
Console.WriteLine($"Golden Island verified from fresh save through all 91 source quests, {game.State.Decor.Count} purchased decorations, " +
    "four expansions, five shop types, 1–6 person dispatch, ship repair, three original voyages, 17 cafe contracts and individually claimed cargo. JSON reflection disabled.");
