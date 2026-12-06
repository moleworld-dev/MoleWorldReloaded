#:property AssemblyName=MoleWorld.Client.Tests
#:property JsonSerializerIsReflectionEnabledByDefault=false
#:project ../../src/MoleWorld.Client/MoleWorld.Client.csproj

using System.Numerics;
using System.Text.Json;
using MoleWorld.Client.Regions;
using MoleWorld.Simulation;

if (args.Length != 2 || args[0] is not ("arrive" or "reopen"))
    throw new ArgumentException("Pass arrive or reopen and the same writable profile directory to each process.");
string folder = Path.GetFullPath(args[1]);
Directory.CreateDirectory(folder);
const string fixtures = "outputs/verification/island-ship-model/fixtures";
string fixture(string name) => File.ReadAllText(Path.Combine(fixtures, name + ".json"));
string profile = Path.Combine(folder, "partial-cargo.json");
var map = JsonSerializer.Deserialize(File.ReadAllBytes("assets/regions/golden-island/GoldenIslandMap.json"),IslandJson.Default.IslandMap)!;
var legacyTicket = JsonSerializer.Deserialize(fixture("island-returning"),IslandJson.Default.IslandSave)!;
long now = legacyTicket.SailReady;
GoldenIslandGame Open(string save, int xp = 0) => new(map,save,xp,() => now);
static void Check(bool value,string description)
{
    if (!value) throw new InvalidOperationException(description);
}
static void Place(GoldenIslandGame game, int id)
{
    var d=game.Decor(id);
    if (d.Kind==36)
    {
        var water=game.NearestWaterSite(d) ?? throw new Exception("No water site");
        game.ToPoint(water.Center);
    }
    else
    {
        var available=game.Map.Walkable.Concat(game.Map.Economy.Expansions.SelectMany(e=>e.Extra))
            .Select(IslandTile.Read).Distinct().OrderBy(t=>Vector2.DistanceSquared(t.Center,game.Position));
        foreach (var t in available)
        {
            game.ToPoint(t.Center);
            while(game.Walking) game.Step(1);
            if (game.PendingShipGift==0) break;
        }
    }
    Check(game.PendingShipGift==0 && !game.State.Cargo.Contains(id), "Committed gift "+id);
}

if (args[0]=="arrive")
{
    now--;
    var ship=Open(fixture("island-returning"));
    int staff=ship.AvailableStaff;
    Check(ship.State.Cargo.SequenceEqual(legacyTicket.Cargo) && ship.State.SailReady==legacyTicket.SailReady &&
        ship.State.SailingCrew==1 && !ship.HasReturnedCargo && !ship.ClaimShipGift(701,now), "An actual old voyage retains ticket and hidden cargo");
    now++;
    ship.AdvanceTimers(now);
    Check(ship.HasReturnedCargo && ship.State.SailingCrew==0 && ship.AvailableStaff==staff+1 &&
        ship.State.NextSail==now+43_200 && ship.State.LastCargo.SequenceEqual(legacyTicket.Cargo), "Original old-ticket resupply and freed crew");
    int coins=ship.State.Coins, amount=ship.ReturnedGift(701)!.Count;
    Check(ship.ClaimShipGift(701,now) && !ship.ClaimShipGift(701,now) && ship.State.Coins==coins+amount,
        "First cargo payment is one atomic transaction");
    Check(ship.ClaimShipGift(14236,now) && ship.PendingShipGift==14236, "Select physical cargo");
    ship.ToPoint(new(-1000,-1000));
    Check(ship.PendingShipGift==14236 && ship.State.Cargo.Contains(14236), "Invalid site leaves the gift aboard");
    ship.CancelPlacement();
    Check(ship.PendingShipGift==0 && ship.State.Cargo.Contains(14236), "Cancelling preserves the cargo");
    Check(ship.ClaimShipGift(14236,now), "Reselect returned gift");
    foreach (var t in ship.Map.Walkable.Select(IslandTile.Read).OrderByDescending(t=>Vector2.DistanceSquared(t.Center,ship.Position)))
    {
        ship.ToPoint(t.Center);
        if(ship.Walking) break;
    }
    Check(ship.Walking, "Selected a reachable placement that requires walking");
    ship.CancelPlacement();
    ship.Step(60);
    Check(!ship.Walking && ship.PendingShipGift==0 && ship.State.Cargo.Contains(14236), "Cancelling an active walk discards its placement callback");
    Check(ship.ClaimShipGift(14236,now), "Select gift before suspend");
    File.WriteAllText(profile, ship.ExportSave());
    Console.WriteLine($"Legacy ticket {legacyTicket.SailStart}..{now} returned its crew, paid {amount} gold once, retained {ship.State.Cargo.Count} gifts on disk.");
    return;
}

var resumed=Open(File.ReadAllText(profile));
Check(resumed.HasReturnedCargo && resumed.PendingShipGift==0 && !resumed.State.Cargo.Contains(701) &&
    !resumed.ClaimShipGift(701,now), "Fresh process restores only unclaimed entries");
foreach(int id in resumed.State.Cargo.ToArray())
{
    int coins=resumed.State.Coins, shells=resumed.State.Potatoes;
    var gift=resumed.ReturnedGift(id)!;
    Check(resumed.ClaimShipGift(id,now),"Restored gift selection");
    if (id>704)
    {
        int oldStock=resumed.Stock(id);
        Place(resumed,id);
        Check(resumed.State.Coins==coins && resumed.State.Potatoes==shells && resumed.Stock(id)==oldStock, "Free placement spends no currency or stock");
    }
    Check(!resumed.ClaimShipGift(id,now) && !resumed.State.Cargo.Contains(gift.Id), "Claim replay rejected");
}
Check(!resumed.HasReturnedCargo && resumed.State.Cargo.Count==0 && resumed.State.LastCargo.SequenceEqual(legacyTicket.Cargo), "Manifest survives complete collection");
long due=resumed.State.NextSail;
resumed.State.Potatoes=9;
Check(!resumed.SpeedMaintenance(now,due) && resumed.State.NextSail==due, "Maintenance requires ten shells");
resumed.State.Potatoes=10;
Check(!resumed.SpeedMaintenance(now,due+1) && resumed.SpeedMaintenance(now,due) && !resumed.SpeedMaintenance(now,due) &&
    resumed.State.Potatoes==0 && resumed.State.NextSail==0, "One maintenance waiver for this return");
var previouslyUnloaded=JsonSerializer.Deserialize(fixture("island-unloaded-legacy"),IslandJson.Default.IslandSave)!;
var old=Open(fixture("island-unloaded-legacy"));
Check(!old.HasReturnedCargo && old.State.NextSail==previouslyUnloaded.NextSail && old.State.LastCargo.SequenceEqual(previouslyUnloaded.LastCargo) &&
    old.Stock(14236)==1 && old.Stock(22005)==1 && !old.ClaimShipGift(701,now), "Historically unloaded ship preserves warehouse and never pays again");
Check(Open(old.ExportSave()).ExportSave()==old.ExportSave(), "Repeated warehouse migration is inert");

var quest79=Open(fixture("island-before-repair"));
Check(quest79.State.NextQuest==79,"Original campaign fixture is at 79");
int crewBefore=quest79.AvailableStaff;
Check(quest79.Repair(now) && quest79.State.RepairReady==now+18_000 && quest79.AvailableStaff==crewBefore, "Repair uses the original unstaffed five-hour timer");
long repairDue=quest79.State.RepairReady;
Check(quest79.RepairSpeedCost(now)==5 && quest79.RepairSpeedCost(repairDue-3601)==2 && quest79.RepairSpeedCost(repairDue-3600)==1 &&
    quest79.RepairSpeedCost(repairDue)==0, "Repair quotes");
var natural=Open(quest79.ExportSave());
int naturalShells=natural.State.Potatoes;
now=repairDue;
Check(!natural.SpeedRepair(now,repairDue) && natural.State.ShipReady && natural.State.NextQuest==80 &&
    natural.State.Potatoes==naturalShells, "Already completed repair progresses source quest 79 once");
now=repairDue-3600;
int repairShells=quest79.State.Potatoes;
Check(!quest79.SpeedRepair(now,repairDue+1) && quest79.SpeedRepair(now,repairDue) && !quest79.SpeedRepair(now,repairDue) &&
    quest79.State.ShipReady && quest79.State.NextQuest==80 && quest79.State.Potatoes==repairShells-1, "One shell at one hour, quest 79 advances once");

var earned=Open(fixture("island-earned"));
Check(earned.State.NextQuest==92 && earned.State.ShipReady,"Actual campaign already cleared all 91 source quests");
int[][] fares=[[2250,2550,2850],[2700,3060,3420],[3150,3570,3990]];
for(int route=801;route<=803;route++)
{
    for(int crew=1;crew<=3;crew++) Check(earned.Pool(route,crew).Coins==fares[route-801][crew-1],"Original float-rounded fare");
    Check(earned.Pool(route,4) is { Coins:0,Shells:8 },"Four crew use shells");
}
var chart=earned.Voyages.Maps.Single(v=>v.Id==803);
Check(!earned.Sail(804,1,now) && !earned.Sail(803,1,now),"Fourth row and incomplete volcano chart remain locked");
while (earned.State.Potatoes<80) earned.ExchangeShell();
foreach(int id in new[] {31006,31008,31009,31011}) earned.BuyFragment(id);
earned.AcceptCafe(16,now);earned.AcceptCafe(17,now);
now+=5*3600;
earned.ClaimCafeGift(16,31010,now); earned.ClaimCafeGift(17,31012,now);
Check(earned.ChartReady(chart),"Real cafe jobs 16 and 17 supply the missing voyage fragments on a completed campaign save");

var poor=Open(earned.ExportSave());
poor.State.Coins=2249;
poor.State.Potatoes=7;
Check(!poor.Sail(801,1,now) && !poor.Sail(801,4,now) && poor.State.Coins==2249 && poor.State.Potatoes==7 &&
    poor.State.SailReady==0 && poor.State.Cargo.Count==0, "Refused fares keep both balances, crew and cargo untouched");
poor.State.Potatoes=8;
Check(poor.Sail(801,4,now,new Random(12)) && poor.State.Coins==2249 && poor.State.Potatoes==0 &&
    !poor.Sail(801,4,now), "A four-person booking charges exactly eight shells once");

int[] manorLevels=[18,20,25,30],seconds=[10800,10800,10800,9000],maintenance=[10800,5400,3600,3600];
for(int i=0;i<manorLevels.Length;i++)
{
    int lo=0,hi=int.MaxValue;
    while(lo<hi) { int mid=lo+(hi-lo)/2; if(ManorCatalog.Default.LevelAt(mid)<manorLevels[i]) lo=mid+1; else hi=mid; }
    var ticket=Open(earned.ExportSave(),lo);
    int coins=ticket.State.Coins,staff=ticket.AvailableStaff;
    Check(ticket.Sail(803,3,now,new Random(44)) && !ticket.Sail(803,3,now) && ticket.State.Coins==coins-3990 &&
        ticket.AvailableStaff==staff-3 && ticket.State.SailReady==now+seconds[i],"Membership at departure and a single fare");
    int[] manifest=[..ticket.State.Cargo];long arrival=ticket.State.SailReady;
    ticket=Open(ticket.ExportSave(),int.MaxValue);
    Check(ticket.State.SailReady==arrival && ticket.State.Cargo.SequenceEqual(manifest),"Membership changes do not rebook the ticket or reroll the manifest");
    now=arrival+12;
    ticket.AdvanceTimers(now);
    Check(ticket.HasReturnedCargo && ticket.AvailableStaff==staff && ticket.State.NextSail==now+maintenance[i] &&
        !ticket.SpeedMaintenance(now,ticket.State.NextSail) && !ticket.Sail(801,1,now),"New tickets retain booked maintenance and require unclaimed cargo to be collected");
    Console.WriteLine($"Mainland {manorLevels[i]}, 803/3 paid 3990 once; {seconds[i]}s at sea, {maintenance[i]}s resupply; 3 crew returned before collection.");
}
while(earned.State.Potatoes < 8) earned.ExchangeShell();
foreach(var (route,crew,id) in new[] {(802,2,32020),(801,4,33006),(801,3,703),(801,3,704)})
{
    GoldenIslandGame? haul = null;
    for(int seed=0;seed<100;seed++)
    {
        var candidate=Open(earned.ExportSave());
        Check(candidate.Sail(route,crew,now,new Random(seed)), "Departure for special cargo");
        if(candidate.State.Cargo.Contains(id)) { haul=candidate; break; }
    }
    if(haul==null) throw new Exception("Special cargo not drawn "+id);
    now=haul.State.SailReady;
    haul.AdvanceTimers(now);
    var gift=haul.ReturnedGift(id)!;
    int popularity=haul.State.Popularity,shells=haul.State.Potatoes;
    Check(haul.ClaimShipGift(id,now), "Special cargo accepted");
    if(id>704)
    {
        haul.CancelPlacement();
        Check(haul.PendingShipGift==0 && haul.ClaimShipGift(id,now),"Cancel and reselect cactus/water placement");
        int stock=haul.Stock(id),coins=haul.State.Coins;
        Place(haul,id);
        Check(haul.State.Potatoes==shells && haul.State.Coins==coins && haul.Stock(id)==stock,"Free original cactus/water placement");
    }
    else
    {
        Check(haul.State.Popularity==popularity+(id==703?gift.Count:0) && haul.State.Potatoes==shells+(id==704?gift.Count:0),
            "Popularity or shell ticket credits the original quantity");
    }
    Check(!haul.ClaimShipGift(id,now),"Unique special cargo");
}
Console.WriteLine("Original drawn cargo verified for cactus 32020, aquatic gift 33006, popularity 703 and shells 704.");
Console.WriteLine("PASS: old unpaid and paid manifests, separate-process cancellation/reclaim, repair quest 79, advanced cafe fragments, fares, member schedules and maintenance.");
