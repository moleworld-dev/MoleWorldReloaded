using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Tasks;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private WiltWarningView? wiltWarning;
    private bool pendingLoadedWilt;
    internal bool InWiltWarning => page == Page.WiltWarning;
    internal bool InWiltConfirmation => InWiltWarning && wiltWarning!.IsPrompt;
    internal Vector2? MasonPromptWorld => crowd.MasonPromptWorld;
    internal int? MasonAction => crowd.MasonAction;

    private void ReturnToManorMap()
    {
        page = Page.Manor;
        PrepareMasonCommission(CurrentTime);
        Game.RestoreLivePetQuest();
        // Farm.createCropForMapData requests the window. Withering in a live map only marks Mason.
        pendingLoadedWilt = Game.WitheredCropCount(CurrentTime) > 0;
    }

    private void PrepareMasonCommission(DateTimeOffset now)
    {
        if (estate != Estate.Home || preparedDailyQuests == (Game, Game.DailyDate)) return;
        Game.OpenDaily(now);
        preparedDailyQuests = (Game, Game.DailyDate);
    }

    private void TryShowLoadedWiltWarning()
    {
        if (!pendingLoadedWilt || page != Page.Manor || editing || stockOpen || candyToDrop != 0 ||
            manorNotice != null || upgradeDialog != null || mouseDown || finger != null) return;
        pendingLoadedWilt = false;
        if (Game.WitheredCropCount(CurrentTime) != 0) OpenWiltWarning();
    }

    private void VisitMason()
    {
        if (Game.WitheredCropCount(CurrentTime) > 0) OpenWiltWarning();
        else if (estate == Estate.Home)
        {
            Game.OpenDaily(CurrentTime);
            if (Game.CurrentDailyQuest == null && Game.DailyQueue.Count > 0)
            {
                manorNotice = Residents.ResidentMessageBox.Notice(FieldString("FINISH_ALL_DAILYQUEST_TIPS"));
                return;
            }
            OpenTasks();
            questBook!.ShowDaily(Game, CurrentTime);
        }
    }

    private void OpenWiltWarning()
    {
        wiltWarning = new(content, PlayFarmSound);
        page = Page.WiltWarning;
    }

    private void DrawWiltWarning(DrawingContext g)
    {
        DrawScene(g);
        if (InWiltConfirmation) DrawManorHud(g);
        wiltWarning!.Draw(g, hud);
    }

    private void FinishWiltWarning(WiltWarningAction action)
    {
        if (action == WiltWarningAction.None) return;
        wiltWarning = null;
        page = Page.Manor;
        // The original went to paid top-up. Manor quests supply the same currency offline.
        if (action == WiltWarningAction.OpenShellStore) OpenTasks();
        else if (action == WiltWarningAction.Revive && Game.ReviveWiltedCrops(CurrentTime) > 0)
        {
            // A GoldSprite without a target starts two tile heights above screen centre.
            farmAmounts.Add((camera + new Vector2(Width / 2, Height / 2 - 2 * scene.TileHeight),
                -Simulation.FarmGame.CropRevivalShells, "HudShell", animationTime));
            SaveProgress();
        }
    }
}
