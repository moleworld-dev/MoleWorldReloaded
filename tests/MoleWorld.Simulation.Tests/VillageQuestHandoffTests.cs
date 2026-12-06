using MoleWorld.Simulation;

internal static class VillageQuestHandoffTests
{
    private const int Level14Xp = 54_450, Level15Xp = 77_850;
    private const int Corn = 3010, Grape = 3017, Fountain = 14057, AlternateFountain = 14060;
    private const int BlueLamp = 14046, PinkLamp = 14047, Clinic = 6005;
    private static readonly Tile Field = new(83, 18), OldFountain = new(75, 12), OldLamp = new(76, 20);
    private static readonly Tile FountainSite = new(95, 10), PinkSite = new(101, 17), BlueSite = new(108, 19);
    private static readonly Tile ClinicSite = new(98, 26), ArchiveClinic = new(78, 25);
    private static readonly FarmMap Map = new(185, 36, new(89, 19), [Field, OldFountain, OldLamp, ArchiveClinic]);

    internal static void Run(DateTimeOffset now)
    {
        var original = FarmGame.CreateEstate(Map, now, [new(Field, 1001, 0, 4, 0),
            new(OldFountain, Fountain, 0, 4, 0), new(OldLamp, BlueLamp, 0, 4, 0)], startTutorial: true);
        original.ApplyIslandAccountChange(6000, 0, 0);
        var game = TutorialQuestTests.LoadQuest(now, original.Save(), 48, Level14Xp, phase: 2, map: Map);

        void Accept(int id, string action, int quantity, int xp, int story, params int[] items)
        {
            Check(game.ActiveQuest is {} job && job.Id == id && job.Action == action && job.Quantity == quantity &&
                job.TakeLevel == (id == 53 ? 15 : 14) && job.Story == story && job.Experience == xp && job.BonusCurrency == 0 &&
                job.Objects.SequenceEqual(items) && game.AwaitingQuestAcceptance && game.AcceptQuest(now),
                $"accept original job #{id}");
        }
        void Claim(int id, int reward)
        {
            int xp = game.Experience;
            Check(game.ActiveQuestId == id && game.ClaimQuest() && game.ActiveQuestId == id + 1 &&
                game.Experience == xp + reward && !game.ClaimQuest(), $"quest #{id} has one separate XP receipt");
        }
        void Grow(int cropId, int seconds)
        {
            int progress = game.QuestProgress;
            Check(game.SowField(Field, cropId, now), $"sow {cropId}: {game.Status}");
            now = now.AddSeconds(seconds);
            game.Update(0, now);
            Check(game.GetPlot(Field, now) == CropStage.Mature && game.QuestProgress == progress,
                "only harvesting a mature crop reports progress");
        }
        void Gather(int id, int seconds, int count)
        {
            int startingStock = game.InventoryCount(id);
            for (int harvest = 1; harvest <= count; harvest++)
            {
                Grow(id, seconds);
                Check(game.FinishField(Field, now) && game.QuestProgress == harvest &&
                    game.InventoryCount(id) == startingStock + harvest && game.CanClaimQuest == (harvest == count),
                    $"harvesting crop {id} reports one action, {harvest}/{count}");
            }
        }
        DateTimeOffset Order(int id, Tile site, int seconds, int coins)
        {
            int balance = game.Coins, xp = game.Experience, progress = game.QuestProgress;
            Check(game.SelectConstruction(id) && game.PlaceConstruction(site, now) && game.GetStructureId(site) == id &&
                game.GetLand(site) == LandStage.Building && game.Coins == balance - coins && game.Experience == xp &&
                game.QuestProgress == progress, $"ordering {id} charges the original price without XP or acquisition credit");
            now = now.AddMilliseconds(100);
            game.Update(0, now);
            var work = game.ResidenceWorkers[site];
            Check(work.EndsAt - work.StartedAt == 1000L * seconds, $"{id} retains the original construction duration");
            return DateTimeOffset.FromUnixTimeMilliseconds(work.EndsAt);
        }

        int residents = game.AvailableResidentCount, shells = game.BonusCurrency;
        Accept(48, "req_work", 79_200, 335, 20, 1);
        int workXp = game.Experience;
        var returnedAt = now.AddHours(22);
        byte[] dispatch = game.Save();
        var stillAway = Reload(game, returnedAt.AddMilliseconds(-1));
        Check(stillAway.MainQuestWorkingResidents == 1 && stillAway.AvailableResidentCount == residents - 1 &&
            !stillAway.CanClaimQuest, "#48 keeps one worker assigned until the exact deadline");
        now = returnedAt;
        Check(FarmGame.TryLoad(Map, dispatch, now, out game) && game.CanClaimQuest && !game.IsWorking &&
            game.AvailableResidentCount == residents && game.Experience == workXp && game.BonusCurrency == shells,
            "offline return releases the dispatcher for free before story 20's quest receipt");
        Claim(48, 335);

        Grow(Corn, 1200);
        Check(game.FinishField(Field, now) && game.InventoryCount(Corn) == 1 && game.QuestProgress == 0,
            "existing harvested corn never credits a later acceptance");
        Accept(49, "req_harvest", 17, 400, 0, Corn);
        Gather(Corn, 1200, 17);
        Claim(49, 400);

        Accept(50, "req_own", 1, 310, 0, Fountain, AlternateFountain);
        Check(game.OwnedCount(Fountain) == 1 && game.QuestProgress == 0, "an older finished fountain does not count");
        var fountainDue = Order(AlternateFountain, FountainSite, 2700, 800);
        int fountainXp = game.Experience;
        now = fountainDue;
        game.Update(0, now);
        Check(game.GetLand(FountainSite) == LandStage.Ready && game.CanClaimQuest && game.Experience == fountainXp + 315,
            "the alternative fountain finishes #50 and applies level-fourteen construction XP");

        var pinkDue = Order(PinkLamp, PinkSite, 300, 200);
        Claim(50, 310);
        Accept(51, "req_own", 2, 335, 21, BlueLamp, PinkLamp);
        Check(game.OwnedCount(BlueLamp) == 1 && game.GetLand(PinkSite) == LandStage.Building && game.QuestProgress == 0,
            "#51 excludes an old complete blue lamp and a pink worksite at acceptance");
        // Let the two accepted completion actions fall on different ticks.
        now = now.AddSeconds(2);
        var blueDue = Order(BlueLamp, BlueSite, 300, 200);
        int lampXp = game.Experience;
        now = pinkDue;
        game.Update(0, now);
        Check(game.QuestProgress == 1 && !game.CanClaimQuest && game.Experience == lampXp + 78,
            "the pink lamp ordered before acceptance counts when it finishes");
        game = Reload(game, now);
        Check(game.QuestProgress == 1 && game.GetLand(PinkSite) == LandStage.Ready && game.GetLand(BlueSite) == LandStage.Building,
            "partial mix and its remaining worksite both survive restart");
        now = blueDue.AddMilliseconds(100);
        game.Update(0, now);
        Check(game.ResidenceWorkers[BlueSite].RestoredFinalFrame && game.QuestProgress == 1 && game.Experience == lampXp + 78,
            "the two-stage lamp first resumes its archived final construction frame without paying twice");
        now = now.AddSeconds(1);
        game.Update(0, now);
        Check(game.CanClaimQuest && game.QuestProgress == 2 && game.GetLand(BlueSite) == LandStage.Ready &&
            game.Experience == lampXp + 156, "one pink and one blue complete #51 with one construction payout apiece");
        Claim(51, 335);

        Accept(52, "req_harvest", 15, 450, 22, Grape);
        Grow(Corn, 1200);
        Check(game.FinishField(Field, now) && game.QuestProgress == 0, "corn cannot substitute for grapes");
        Gather(Grape, 2400, 15);
        Claim(52, 450);

        Check(!game.CanAcceptQuest && !game.CanSelectConstruction(Clinic), "the clinic and its quest each require level fifteen");
        game.ApplyIslandAccountChange(0, 0, Level15Xp - game.Experience);
        Accept(53, "req_own", 1, 360, 0, Clinic);
        var clinicDue = Order(Clinic, ClinicSite, 86_400, 2000);
        int clinicXp = game.Experience;
        now = clinicDue.AddMilliseconds(-1);
        game = Reload(game, now);
        Check(game.GetLand(ClinicSite) == LandStage.Building && game.OwnedCount(Clinic) == 0 && !game.CanClaimQuest &&
            game.Experience == clinicXp, "an archived unfinished clinic grants neither quest credit nor XP");
        now = clinicDue.AddMilliseconds(100);
        game.Update(0, now);
        Check(game.GetLand(ClinicSite) == LandStage.Ready && game.CanClaimQuest && game.OwnedCount(Clinic) == 1 &&
            game.Experience == clinicXp + 162, "clinic completion grants 150 base XP at the active membership multiplier");
        game = Reload(game, now);
        Check(game.Experience == clinicXp + 162, "restoring an already finished clinic cannot pay its construction XP again");
        Claim(53, 360);
        CheckExistingClinic(now);
        Console.WriteLine("PASS main quests #48–53: work deadline, harvest counts, mixed alternatives, unique clinic and saved receipts.");
    }

    private static void CheckExistingClinic(DateTimeOffset now)
    {
        var estate = FarmGame.CreateEstate(Map, now, [new(ArchiveClinic, Clinic, 0, 4, 0)], startTutorial: true);
        var prior = TutorialQuestTests.LoadQuest(now, estate.Save(), 53, Level15Xp, phase: 2, map: Map);
        Check(prior.OwnedCount(Clinic) == 1 && !prior.CanClaimQuest && prior.AcceptQuest(now) &&
            prior.CanClaimQuest && prior.Experience == Level15Xp && prior.ClaimQuest() && prior.ActiveQuestId == 54 &&
            prior.Experience == Level15Xp + 360, "a unique finished clinic in an older save counts on acceptance with only the quest payout");
    }

    private static FarmGame Reload(FarmGame game, DateTimeOffset now)
    {
        Check(FarmGame.TryLoad(Map, game.Save(), now, out var restored), "restore the quest handoff snapshot");
        return restored;
    }

    private static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }
}
