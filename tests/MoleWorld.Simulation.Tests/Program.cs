using System.Diagnostics;
using System.Reflection;
using MoleWorld.Simulation;

const string usage = "单项检查可用 --boost-cards、--water-tower 等参数。完整模拟回归请用 --full。";
if (args is [] or ["--help"])
{
    Console.WriteLine(usage);
    return;
}
var clock = new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
if (args is ["--island-account"]) { IslandAccountTests.Run(clock); return; }
if (args is ["--animal-care"]) { AnimalCareTests.Run(clock); return; }
if (args is ["--wilt-revival"]) { WiltRevivalTests.Run(clock); return; }
if (args is ["--candy-residents"]) { CandyResidentTests.Run(clock); return; }
if (args is ["--candy-quest"]) { CandyResidentTests.RunQuestPlacement(clock); return; }
if (args is ["--field-workers"]) { FieldWorkerTests.Run(clock); return; }
if (args is ["--land-plowing"]) { LandPlowingTests.Run(clock); return; }
if (args is ["--ground-input"]) { GroundInputTests.Run(clock); return; }
if (args is ["--fireworks"]) { FireworkTests.Run(clock); return; }
if (args is ["--wildlife"]) { WildlifeTests.Run(clock); return; }
if (args is ["--free-shells"]) { FreeShellTests.Run(clock); return; }
if (args is ["--store-placement"]) { StorePlacementTests.Run(clock); return; }
if (args is ["--offline-decorations"]) { OfflineManorDecorationTests.Run(clock); return; }
if (args is ["--daily-sign"]) { DailyQuestTests.RunSignCalendar(); Console.WriteLine("Daily sign-in passed."); return; }
if (args is ["--daily-work"]) { DailyQuestTests.RunDailyWork(); Console.WriteLine("Daily dispatch passed."); return; }
if (args is ["--residence-work"]) { ResidenceWorkTests.Run(clock); return; }
if (args is ["--building-workers"]) { BuildingWorkTests.Run(clock); return; }
if (args is ["--crossings"]) { CrossingTests.Run(clock); return; }
if (args is ["--tutorial-quests"]) { TutorialQuestTests.Run(clock); return; }
if (args is ["--main-quest-visits"]) { ProgressionTests.RunVisits(clock); Console.WriteLine("Main quest visits passed."); return; }
if (args is ["--main-quests-14-16"]) { TutorialQuestTests.RunQuests14Through16(clock); return; }
if (args is ["--main-quests-48-53"]) { VillageQuestHandoffTests.Run(clock); return; }
if (args is ["--duck-quest"]) { DuckQuestTests.Run(clock); return; }
if (args is ["--main-quests-63-70"]) { MiningQuestHandoffTests.Run(clock); return; }
if (args is ["--main-quest-386"]) { TutorialQuestTests.RunFinalQuest(clock); return; }
if (args is ["--arcade-quests-99-100"]) { ArcadeRoomTests.RunQuestStages(clock); return; }
if (args is ["--engineering-quest"]) { ArcadeRoomTests.RunEngineeringQuest(clock); return; }
if (args is ["--bouquets"]) { BouquetTests.Run(); return; }
if (args is ["--construction"]) { ConstructionTests.Run(clock); return; }
if (args is ["--princess"]) { PrincessTests.Run(clock); return; }
if (args is ["--caribbean"]) { CaribbeanTests.Run(clock); return; }
if (args is ["--fishing-records"]) { FishingRecordTests.Run(clock); return; }
if (args is ["--bulk-storage"]) { BulkStorageTests.Run(clock); return; }
if (args is ["--member-production"]) { ProductionTests.Run(clock); return; }
if (args is ["--spacial-production"]) { SpacialProductionTests.Run(clock); return; }
if (args is ["--lumber-mill-quest"]) { ProductionTests.RunLumberMillQuest(clock); return; }
if (args is ["--boost-cards"]) { BoostCardTests.Run(clock); return; }
if (args is ["--quest-objective-credit"]) { QuestObjectiveCreditTests.Run(clock); return; }
if (args is ["--housing-ranch-quests"]) { QuestObjectiveCreditTests.RunHousingAndRanch(clock); return; }
if (args is ["--work-recall"]) { WorkRecallTests.Run(clock); return; }
if (args is ["--yali-gift"]) { YaliGiftTests.Run(clock); return; }
if (args is ["--vip-tools"]) { VipToolTests.Run(clock); return; }
if (args is ["--house-sweep"]) { HouseSweepTests.Run(clock); return; }
if (args is ["--house-upgrade"]) { HousingTests.Run(clock); return; }
if (args is ["--water-tower"]) { WaterTowerTests.Run(clock); return; }
if (args is ["--green-rice"]) { GreenRiceTests.Run(clock); return; }
if (args is ["--lahm-spring"]) { LahmSpringTests.Run(clock); return; }
if (args is ["--kite"]) { KiteTests.Run(); return; }
if (args is ["--quest95"]) { Quest95Tests.Run(clock); return; }
if (args is ["--reminders"]) { ReminderTests.Run(clock); return; }
if (args is ["--seabed"]) { SeabedTests.Run(clock); return; }
if (args is ["--alice"]) { AliceTests.Run(clock); return; }
if (args is ["--spring-poem"]) { SpringPoemTests.Run(clock); return; }
if (args is ["stamp-exchange"]) { StampExchangeTests.Run(); return; }
if (args is ["crop-houses"]) { CropHouseTests.Run(); return; }
Check(ManorCatalog.Default.LevelPercent(0) == 0 && ManorCatalog.Default.LevelPercent(49) == 98 &&
    ManorCatalog.Default.LevelPercent(50) == 0 && ManorCatalog.Default.LevelPercent(151574250) == null,
    "native HUD percentage resets at a level boundary and is hidden at the last level");
var bed = new Tile(6, 3);
var secondBed = new Tile(7, 5);
Tile[] wall = [new(3, 2), new(3, 3), new(3, 4)];
var map = new FarmMap(9, 7, new Tile(0, 3), [bed, secondBed], wall);
if (args is ["--reward-boxes"]) { RewardBoxTests.Run(clock); return; }
if (args is ["--coupons"]) { CouponTests.Run(map, clock); return; }
if (args is ["--divine-house"]) { DivineTests.Run(map, clock); return; }

if (args is ["--level-gifts"])
{
    LevelGiftTests.Run(map, clock);
    return;
}

if (args is ["reload", string path])
{
    var when = clock.AddSeconds(20);
    Check(FarmGame.TryLoad(map, File.ReadAllBytes(path), when, out var restored), "load saved file");
    Check(restored.GetPlot(bed, when) == CropStage.Mature, "offline growth");
    Check(restored.Click(bed, when), "harvest at restored position");
    Check(restored.Coins == 281 && restored.Harvested == 1 && restored.InventoryCount(FarmGame.SpinachId) == 1,
        "spinach harvest yield");
    Check(restored.CanClaimQuest && restored.ClaimQuest() && !restored.ClaimQuest(), "one quest reward");
    Check(restored.ActiveQuestId == 4 && restored.Experience == 81 && restored.BonusCurrency == 4, "quest 3 grants three shells and level 2 grants one");
    var settled = restored.Save();
    Check(FarmGame.TryLoad(map, settled, clock, out var again), "read settled reward");
    again.Update(3000, clock.AddDays(1));
    Check(again.GetPlot(bed, clock) == CropStage.Empty && again.Harvested == 1 && again.Coins == 281 && again.BonusCurrency == 4,
        "loading and waiting never duplicate settlement");
    return;
}

if (args is not ["--full"])
{
    Console.Error.WriteLine(usage);
    Environment.ExitCode = 2;
    return;
}
var game = new FarmGame(map, clock);
GroundInputTests.Run(clock);
FireworkTests.Run(clock);
WildlifeTests.Run(clock);
StorePlacementTests.Run(clock);
FreeShellTests.Run(clock);
OfflineManorDecorationTests.Run(clock);
Check(game.Click(bed, clock) && game.GetLand(bed) == LandStage.Building && game.Coins == 290 && game.QuestProgress == 0,
    "land construction charged at placement");
game.Click(bed, clock.AddMilliseconds(99));
Check(game.Coins == 290 && game.GetLand(bed) == LandStage.Building, "no duplicate construction");
Check(FarmGame.TryLoad(map, game.Save(), clock.AddSeconds(1), out var built), "reload pending plowing");
built.Update(0, clock.AddMilliseconds(1100));
Check(built.GetLand(bed) == LandStage.Ready && built.Experience == 10, "offline construction completion");
Check(FarmGame.TryLoad(map, built.Save(), clock.AddSeconds(1), out var builtAgain) &&
    builtAgain.Experience == 10, "construction XP settles once");
game.Update(0, clock.AddSeconds(1));
Check(game.Click(secondBed, clock.AddSeconds(1)), "construct another piece of land");
game.Update(10, clock.AddMilliseconds(1100));
Check(game.Coins == 280 && game.QuestProgress == 2 && game.CanClaimQuest, "two distinct construction events");
Check(game.ClaimQuest() && !game.ClaimQuest() && game.ActiveQuestId == 2, "advance to planting quest");
var sowTime = clock.AddSeconds(2);
Check(game.SowField(bed, FarmGame.SpinachId, sowTime, map.Spawn) &&
    game.GetPlot(bed, sowTime) == CropStage.Planted && game.QuestProgress == 1 && game.Coins == 280,
    "plant a free spinach seed while the resident is on the way");
Check(!game.SelectPlant(FarmGame.PotatoId), "potato requires level two");
Check(game.ClaimQuest() && game.Experience == 50 && game.Level == 2, "level threshold and second reward");
var at = DateTimeOffset.FromUnixTimeMilliseconds(game.FieldWorkers[bed].GrowsAt);
game.Update(0, at.AddSeconds(1));
Check(game.GetPlot(bed, at) == CropStage.Watered && game.SecondsUntilMature(bed, at) == 9,
    "the resident starts growth on arrival");
var growingSave = game.Save();
Check(game.SecondsUntilMature(bed, at.AddMilliseconds(9_999)) == 1, "show partial seconds");
Check(game.GetPlot(bed, at.AddMilliseconds(9_999)) == CropStage.Watered, "not ripe one millisecond early");
Check(game.GetPlot(bed, at.AddSeconds(10)) == CropStage.Mature, "ripe after ten seconds");
game.Update(0, at.AddSeconds(10));
Check(game.GetPlot(bed, at.AddMinutes(-20)) == CropStage.Mature, "clock rollback preserves observed growth");
Check(game.GetPlot(bed, at.AddSeconds(310)) == CropStage.Withered, "wilt after maturity plus 300 seconds");
game.Click(bed, at.AddSeconds(310));
Check(game.Harvested == 0 && game.GetPlot(bed, at) == CropStage.Empty && game.QuestProgress == 0,
    "clearing a wilted plant gives no reward");
Check(game.SelectPlant(FarmGame.PotatoId), "level two unlocks potatoes");
game.Click(bed, at.AddSeconds(311));
Check(game.Coins == 279 && game.SecondsUntilMature(bed, at.AddSeconds(311)) == 300, "potato cost and growth time");
game.Click(bed, at.AddSeconds(611));
Check(game.Potatoes == 1 && game.Coins == 283 && game.Experience == 58 && game.QuestProgress == 0,
    "potato rewards do not complete spinach quest");

var invalid = (byte[])growingSave.Clone();
invalid[10] ^= 4;
Check(!FarmGame.TryLoad(map, invalid, at, out var fresh) && fresh.Coins == 300,
    "damaged snapshot returns a clean farm");
Check(!FarmGame.TryLoad(map, growingSave.AsSpan(0, 13), at, out _), "truncated snapshot");

var movedMap = new FarmMap(2, 2, new Tile(0, 0), [new Tile(1, 1)]);
Check(FarmGame.TryLoad(movedMap, growingSave, at, out var migrated) &&
    migrated.Coins == 300 && migrated.PlantedTiles.Count == 0 && migrated.FieldWorkers.Count == 0,
    "relocated farm refunds obsolete land and discards the associated crop and worker booking");


Check(!game.CompleteFishing(3, 12) && game.BeginFishing() && !game.BeginFishing(), "open a single fishing round");
Check(FarmGame.TryLoad(map, game.Save(), at.AddSeconds(611), out var fishing) && fishing.FishingPending,
    "restore pending round");
Check(fishing.CompleteFishing(3, 12) && !fishing.CompleteFishing(3, 12) && fishing.TotalFish == 3 &&
    fishing.Experience == 70 && fishing.Coins == 283, "reward fishing XP exactly once");
Check(FarmGame.TryLoad(map, fishing.Save(), at.AddSeconds(611), out var dock) &&
    !dock.CompleteFishing(3, 12) && dock.BeginFishing() && dock.CompleteFishing(3, 12) && dock.TotalFish == 6,
    "separate fishing rounds with equal results pay once each");

// The second process reads the same bytes through the public storage boundary as the client.
string tempPath = Path.GetTempFileName();
try
{
    File.WriteAllBytes(tempPath, growingSave);
    var start = new ProcessStartInfo("dotnet") { UseShellExecute = false };
    start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
    start.ArgumentList.Add("reload");
    start.ArgumentList.Add(tempPath);
    using var child = Process.Start(start) ?? throw new Exception("Failed to start the reload process.");
    child.WaitForExit();
    Check(child.ExitCode == 0, "cross-process restore and reward settlement");
}
finally
{
    File.Delete(tempPath);
}
ProgressionTests.Run(clock);
IslandAccountTests.Run(clock);
AnimalCareTests.Run(clock);
WiltRevivalTests.Run(clock);
CandyResidentTests.Run(clock);
FieldWorkerTests.Run(clock);
LandPlowingTests.Run(clock);
ResidenceWorkTests.Run(clock);
BuildingWorkTests.Run(clock);
ConstructionTests.Run(clock);
HousingTests.Run(clock);
ManorLevelTests.Run(clock);
ManorAchievementTests.Run(clock);
ArcadeRoomTests.Run(clock);
ArcadeRoomTests.RunEngineeringQuest(clock);
CrossingTests.Run(clock);
TutorialQuestTests.Run(clock);
DailyQuestTests.Run();
StampExchangeTests.Run();
EventTests.Run();
CaribbeanTests.Run(clock);
AliceTests.Run(clock);
SpringPoemTests.Run(clock);
GreenRiceTests.Run(clock);
LahmSpringTests.Run(clock);
KiteTests.Run();
RewardBoxTests.Run(clock);
BouquetTests.Run();
CropHouseTests.Run();
LivestockTests.Run(clock);
PrincessTests.Run(clock);
FishingRecordTests.Run(clock);
MusicHallTests.Run(clock);
ProductionTests.Run(clock);
SouthExpansionTests.Run(clock);
EditingTests.Run(clock);
Console.WriteLine("Farm simulation tests passed.");

static void Check(bool success, string message)
{
    if (!success) throw new InvalidOperationException(message);
}
