using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Tasks;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private TutorialGiftView? leleGift;
    private int? leleGiftItem;
    private double leleGiftOpened;
    internal Vector2? PutiQuestWorld => crowd.PutiQuestWorld;
    internal Vector2? PutiScreenPosition => crowd.PutiTouchWorld - camera;
    private void ClosePutiHelp()
    {
        page = Page.Manor;
        PlayFarmSound(37);
    }
    internal (Vector2 Foot, int Action, double Elapsed, bool Flip)? PutiActorPose => crowd.PutiActorPose;
    internal Vector2? PutiPromptScreenPosition => crowd.PutiPromptWorld - camera;
    internal Vector2? MasonTouchWorld => crowd.MasonTouchWorld;
    internal Vector2? LeleScreenPosition => crowd.LeleHitCenter - camera;
    internal bool InLeleGift => page == Page.LeleGift;

    private void OpenLeleGift()
    {
        leleGiftItem = null;
        if (!Game.CanClaimTutorialLeleGift)
        {
            if (Game.PreviewLeleDailyGift(CurrentTime) is not {} id) return;
            leleGiftItem = id;
            SaveProgress();
        }
        leleGift = new(content, leleGiftItem.HasValue ? ManorCatalog.Default.FindItem(leleGiftItem.Value)!.Name : null);
        leleGiftOpened = animationTime;
        page = Page.LeleGift;
    }

    private void ClaimHomeLeleGift()
    {
        bool received = leleGiftItem is {} id ? Game.ClaimLeleDailyGift(id, CurrentTime) : Game.ClaimTutorialLeleGift(CurrentTime);
        PlayFarmSound(37);
        crowd.CloseLeleGift();
        leleGift = null;
        page = Page.Manor;
        if (!received) return;
        SaveProgress();
        if (leleGiftItem != null) BeginEdit(true);
        else farmAmounts.Add((camera + new Vector2(Width / 2, Height / 2 - 2 * scene.TileHeight), 1, "FieldShell", animationTime));
    }

    private void DrawHomeLeleGift(DrawingContext g)
    {
        DrawScene(g, showFarmAmounts: true);
        DrawManorHud(g);
        leleGift!.Draw(g, hud, animationTime - leleGiftOpened);
    }
}
