#:property AssemblyName=MoleWorld.Client.Tests
#:property JsonSerializerIsReflectionEnabledByDefault=false
#:project ../../src/MoleWorld.Client/MoleWorld.Client.csproj

using System.Text.Json;
using MoleWorld.Client.Regions;

if (args.Length != 2 || args[0] is not ("arrive" or "reopen")) throw new ArgumentException("Pass arrive or reopen and a profile folder.");
Directory.CreateDirectory(args[1]);
string partial = Path.Combine(args[1], "partial-cafe.json");
const string fixtures = "outputs/verification/island-cafe-model/fixtures/";
var map = JsonSerializer.Deserialize(File.ReadAllBytes("assets/regions/golden-island/GoldenIslandMap.json"), IslandJson.Default.IslandMap)!;
string oldFile = File.ReadAllText(fixtures + "872-active.json");
var old = JsonSerializer.Deserialize(oldFile, IslandJson.Default.IslandSave)!;
long due = old.CafeJobs.Single(j => j.Id == 17).Due, now = due - 1;
GoldenIslandGame Load(string json) => new(map, json, clock: () => now);
static void Check(bool ok, string message)
{
    if (!ok) throw new InvalidOperationException(message);
    Console.WriteLine("PASS " + message);
}
static void Remaining(GoldenIslandGame game, int id, params int[] expected) =>
    Check(game.CafeRemainingGifts(id).SequenceEqual(expected), $"remaining #{id}: [{string.Join(',', expected)}]");
if (args[0] == "arrive")
{
    var game = Load(oldFile);
    Check(!oldFile.Contains("RemainingGifts") && !oldFile.Contains("CafeVersion") && game.State.CafeVersion == 1 &&
        game.State.Coins == old.Coins && game.State.Experience == old.Experience && game.State.Fragments.SequenceEqual(old.Fragments),
        "real previous model export migrates with unchanged balances and chart");
    Check(game.State.CafeCompleted.SequenceEqual(new[] {8,16}) && !game.ClaimCafeGift(16,31010,now) && !game.AcceptCafe(8,now),
        "872 fully paid XP-only and fragment contracts stay settled");
    Check(game.CafePhase(1) == 2 && game.State.CafeJobs.Single(j => j.Id == 1).Progress == 19 &&
        game.CafePhase(6) == 3 && game.CafePhase(17) == 2 && game.CafeWorkers == 1 && game.AvailableStaff == 5,
        "old 19/20 harvest, previously owned decorations and 1-second remaining dispatch migrate");
    Check(!game.ClaimCafeGift(17,31012,now) && !game.AcceptCafe(4,now), "unready rewards and fourth job refused");
    now = due;
    game.AdvanceTimers(now);
    Check(game.AvailableStaff == 6 && game.CafeWorkers == 0 && game.CafePhase(17) == 3 && !game.AcceptCafe(4,now),
        "worker returns exactly at expiry while pending rewards keep the third slot occupied");
    Remaining(game,6,702,701); Remaining(game,17,702,31012);
    Check(game.ClaimCafeGift(6,702,now) && game.State.Experience == old.Experience + 800 && game.State.Coins == old.Coins &&
        !game.ClaimCafeGift(6,702,now) && !game.ClaimCafeGift(6,703,now) && !game.ClaimCafeGift(6,704,now), "one XP card, no duplicate or invented reward");
    Check(game.ClaimCafeGift(17,31012,now) && game.State.Fragments.Contains(31012) && game.State.Experience == old.Experience + 800 &&
        game.State.CafeJobs.Count == 3 && !game.ClaimCafeGift(17,31012,now), "claiming fragment first registers only that fragment");
    var shop = game.State.Shops.First(s => s.Id == 30102);
    Check(shop.Product == 30205 && shop.SaleReady == 0, "legacy vanilla stall is ready to restock");
    game.Trade(shop,now);
    Check(shop.SaleReady > now && game.CafePhase(1) == 2, "starting sale does not credit harvest");
    now = shop.SaleReady;
    game.Trade(shop,now);
    Check(game.CafePhase(1) == 3, "the twentieth real completed sale creates the two reward cards");
    Remaining(game,1,702,701);
    game.State.CafeBookSeen = true;
    File.WriteAllText(partial,game.ExportSave());
}
else
{
    var game = Load(File.ReadAllText(partial));
    Check(game.State.CafeBookSeen && game.CafeWorkers == 0 && game.AvailableStaff == 6 &&
        game.State.CafeJobs.Count == 3, "reopening before the former deadline keeps returned workers and read status");
    Remaining(game,1,702,701); Remaining(game,6,701); Remaining(game,17,702);
    int coins = game.State.Coins, xp = game.State.Experience, value = game.State.Popularity, shells = game.State.Potatoes;
    Check(!game.ClaimCafeGift(17,31012,now) && !game.ClaimCafeGift(6,702,now) && !game.AcceptCafe(4,now),
        "relaunch cannot reclaim prior cards or accept a fourth job");
    Check(game.ClaimCafeGift(6,701,now) && game.State.Coins == coins + 300 && game.CafePhase(6) == 0 && !game.AcceptCafe(6,now),
        "final 300 coins settle contract 6 and free exactly one slot");
    Check(game.ClaimCafeGift(17,702,now) && game.State.Experience == xp + 1800 && game.CafePhase(17) == 0 &&
        game.State.Popularity == value && game.State.Potatoes == shells, "fragment contract pays the remaining 1800 XP only");
    Check(game.AcceptCafe(4,now) && game.CafePhase(4) == 2 && game.State.Decor.Any(d => d.Id == 33003) &&
        game.State.CafeJobs.Single(j => j.Id == 4).Progress == 0, "new ownership contract excludes preexisting repeatable decorations");
    var reloaded = Load(game.ExportSave());
    Check(reloaded.CafePhase(4) == 2 && reloaded.State.CafeJobs.Single(j => j.Id == 4).Progress == 0, "migration credit never repeats on new saves");
    var decor = reloaded.Decor(33003);
    reloaded.ChooseDecor(decor);
    reloaded.ToPoint(reloaded.NearestWaterSite(decor)!.Value.Center);
    Check(reloaded.CafePhase(4) == 3 && reloaded.State.CafeJobs.Single(j => j.Id == 4).Progress == 1,
        "one paid placement on a legal water tile completes the ownership order");
    Check(reloaded.AcceptCafe(11,now) && reloaded.AvailableStaff == 5 && !reloaded.AcceptCafe(13,now),
        "a free slot and one resident are assigned to a fresh contract");
    reloaded.AdvanceTimers(now + 3600);
    Check(reloaded.AvailableStaff == 6 && reloaded.CafePhase(11) == 3 && !reloaded.AcceptCafe(13,now + 3600),
        "new-format active plus unclaimed count is still three after worker returns");
    string earlyJson = File.ReadAllText(fixtures + "872-early.json");
    var earlyState = JsonSerializer.Deserialize(earlyJson, IslandJson.Default.IslandSave)!;
    now = earlyState.CafeJobs.Single().Due;
    var early = Load(earlyJson);
    Check(early.State.Expansion == 0 && early.CafePhase(8) == 3 && early.CafePhase(4) == 0 && !early.AcceptCafe(4,now),
        "old pre-expansion resident returns offline and only his job is accessible");
    Check(early.ClaimCafeGift(8,702,now) && early.State.Experience == earlyState.Experience + 640 &&
        early.State.Coins == earlyState.Coins && early.State.CafeJobs.Count == 0 && early.CafePhase(8) == 0,
        "XP-only job has one actual reward, then legacy shortcut has no pending orders");
    Check(early.Voyages.Cafe.Sum(c => c.Xp) == early.Voyages.Cafe.Sum(c => early.CafeRewardCount(c.Id,702)) &&
        early.Voyages.Cafe.All(c => early.CafeRewardCount(c.Id,701) == c.Gold && early.CafeRewardCount(c.Id,703) == 0 &&
            early.CafeRewardCount(c.Id,704) == 0) && early.Voyages.Cafe.Where(c => c.Fragment != 0)
            .Select(c => c.Fragment).SequenceEqual(new[] {31010,31012}), "all 17 source definitions expose only their configured rewards");
    var busy = Load(File.ReadAllText("outputs/verification/island-ship-model/fixtures/island-earned.json"));
    foreach (var stall in busy.State.Shops)
    {
        if (busy.AvailableStaff == 0) break;
        busy.Trade(stall,now);
    }
    Check(busy.AvailableStaff == 0 && busy.State.CafeJobs.Count == 0 && !busy.AcceptCafe(11,now) && busy.CafePhase(11) == 1 &&
        busy.AcceptCafe(1,now), "a staffed-out island refuses a work order but accepts a harvest order without occupying a resident");
}
