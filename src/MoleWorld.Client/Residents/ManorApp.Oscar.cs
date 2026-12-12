using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Residents;
using MoleWorld.Client.Tasks;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private static readonly IpadUi.Placement OscarReclaimButton = new(IpadUi.QuestOkButton.X, IpadUi.QuestOkButton.Y + 150);
    private FarmGame? oscarEstate;
    private long oscarInventoryRevision;
    private bool oscarHasGoods;
    internal (Vector2 Screen, bool Prompt, int Action)? OscarOnMap =>
        crowd.OscarHitCenter is {} center && crowd.OscarAction is {} action
            ? (center - camera, crowd.OscarPromptWorld.HasValue, action) : null;

    private bool OscarHasGoods()
    {
        if (oscarEstate != Game || oscarInventoryRevision != Game.Revision)
        {
            oscarEstate = Game;
            oscarInventoryRevision = Game.Revision;
            oscarHasGoods = Game.HasReclaimableGoods && Game.OwnedCount(FarmGame.GoodsWarehouseId) > 0;
        }
        return oscarHasGoods;
    }

    private void VisitOscar()
    {
        if (Game.OwnedCount(FarmGame.GoodsWarehouseId) == 0)
            manorNotice = ResidentMessageBox.ForWarehouse(BuildingLabel("NO_STORAGE_FOR_JUNK"));
        else if (!OscarHasGoods())
            manorNotice = ResidentMessageBox.Notice(BuildingLabel("NO_JUNK_IN_STORAGE"));
        else
            page = Page.Oscar;
    }

    private void DrawOscarDialogue(DrawingContext g)
    {
        DrawScene(g);
        g.SetColorizeImages(false);
        QuestDialog.Image(g, content, "DialogBack", IpadUi.QuestBox);
        QuestDialog.Image(g, content, "StoryFace_oscar", IpadUi.QuestNpc);
        var text = IpadUi.QuestContent;
        hud.Wrap(g, BuildingLabel("OSCAR_NORMAL_TIPS"),
            new(text.X + 30, Height - text.Y - text.Height / 2, text.Width - 60, text.Height),
            IpadUi.QuestContentFontSize, new(102, 0, 0));
        QuestDialog.Image(g, content, "BuildingOscarReclaim", OscarReclaimButton);
        QuestDialog.Image(g, content, "TravelCancel", IpadUi.QuestOkButton);
    }

    private void OpenOscarReclaim()
    {
        if (crowd.OscarFootWorld is not {} position) return;
        buildingInfoSite = null;
        OpenBuildingReclaim(position);
    }
}
