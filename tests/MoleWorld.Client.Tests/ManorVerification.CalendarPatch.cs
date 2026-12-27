using WindEngine.Input;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal bool CalendarPatchSession { get; init; }

    private IEnumerable<bool> VerifyCalendarPatch()
    {
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        testTime = testTime.AddDays(20);
        Require(Game.MonthlyPatchLimit == 3, "Ordinary calendar starts with three make-up stamps");
        Require(Game.BeginFishing() && Game.CompleteFishing(1, IslandStoryLevelXp(15) - Game.Experience) &&
            Game.MonthlyPatchLimit == 6, "Tier three opens the first three shell prices");
        Require(Game.BeginCutFruit() && Game.CompleteCutFruit(1, IslandStoryLevelXp(24) - Game.Experience, 2000) &&
            Game.MonthlyPatchLimit == 9, "Tier four opens the six shell prices");
        yield return true;
        Key(KeyCode.Tab); Key((KeyCode)'A'); Tap(new(986,384));
        yield return true;
        var calendar = Capture("calendar-patch-coins");
        MatchScreenArt(calendar,"QuestPatch200",414,514,9);
        MatchScreenArt(calendar,"QuestMonthRewardUnavailable",744,541,9);
        Tap(new(516,525)); Tap(new(516,464));
        int coins = Game.Coins, shells = Game.BonusCurrency;
        void Select(int day) => Tap(new((float)Math.Round(66.5+891*(.159+(day-1)%7*.078)),
            (float)Math.Round(108.5+551*(.306+(day-1)/7*.0875))));
        foreach (int day in Enumerable.Range(1,3))
        {
            Select(day); Tap(new(516,525));
            Require(Game.IsDateSigned(day), "Coin make-up stamps selected the correct date");
            Tap(new(521,480));
        }
        Require(Game.Coins == coins-1400 && Game.BonusCurrency == shells && Game.PatchShellCost == 2,
            "The first three prices use only 200, 400 and 800 regular coins");
        Select(4); yield return true;
        MatchScreenArt(Capture("calendar-patch-shells"),"QuestPatchShell2",425,514,9);
        Tap(new(516,525)); yield return true;
        Capture("calendar-patch-confirm");
        Tap(new(612,464));
        Require(!Game.IsDateSigned(4) && Game.BonusCurrency==shells, "Cancel kept the date and currency");
        for (int day=4;day<=9;day++)
        {
            Select(day);
            int due = 2*(day-3), before = Game.BonusCurrency;
            Require(Game.PatchShellCost == due,"Displayed shell price advances once per signed day");
            Tap(new(516,525)); Tap(new(447,464));
            Require(Game.IsDateSigned(day) && Game.BonusCurrency==before-due, "Confirmed the selected date once");
            Tap(new(521,480));
        }
        Select(10); Tap(new(516,525));
        Require(Game.Footprints == 9 && !Game.IsDateSigned(10) && Game.BonusCurrency == shells-42, "Monthly cap");
        yield return true;
        MatchScreenArt(Capture("calendar-patch-limit"),"QuestPatchExhausted",396,498,9);
        Require(FarmGame.TryLoad(Game.Map,Game.Save(),CurrentTime,out var loaded) && loaded.IsDateSigned(9) &&
            loaded.Footprints==9 && loaded.PatchShellCost==0, "The original one-byte counter preserves paid dates on reload");
        loaded.OpenDaily(CurrentTime.AddMonths(1));
        Require(loaded.Footprints==9 && !loaded.IsDateSigned(9) && loaded.PatchCost==200, "Next month resets only the calendar");
        Console.WriteLine("Calendar: 3/6/9 limits, 200/400/800 coins, 2–12 shell confirmations, month rollover and reload passed.");
    }
}
