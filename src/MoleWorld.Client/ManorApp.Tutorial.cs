using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private readonly record struct TutorialPointer(int Quest, Tile? Site, Vector2 Offset, TutorialDirection Direction,
        ManorCommand? VillageCommand = null);
    private TutorialPointer? tutorialPointer;
    private double tutorialPointerSince;
    internal Vector2? TutorialGuideCenter => tutorialPointer is {} pointer ? PointerCenter(pointer) : null;
    private Vector2 PointerCenter(TutorialPointer pointer)
    {
        if (pointer.Site is {} tile)
            return scene.BedFoot(tile) - camera - new Vector2(0, TutorialArrow.ObjectLift);
        if (pointer.VillageCommand is {} command)
        {
            Rect target = hud.VillageSignBounds(command);
            return new Vector2(target.X, target.Y) + pointer.Offset;
        }
        return pointer.Offset;
    }

    private bool FollowingTutorial => estate == Estate.Home && Game.ActiveQuestId is >= 1 and <= 12 &&
        !Game.AwaitingQuestAcceptance && !Game.CanClaimQuest;

    // ObjectManager keeps the farms in object order, independently of the depth-sorted drawing list.
    private IEnumerable<Tile> TutorialSites() => Game.Map.Plots.Concat(Game.FreeSites);

    internal int? TutorialStoreObject
    {
        get
        {
            if (!FollowingTutorial) return null;
            if (Game.ActiveQuestId == 12) return 0;
            if (Game.ActiveQuest is not { Action: "req_building", Objects.Count: > 0 } quest) return null;
            int id = quest.Objects[0];
            return FirstTutorialWorksite(id).HasValue ? null : id;
        }
    }

    private TutorialPointer? FindTutorialPointer()
    {
        if (page is not (Page.Manor or Page.ConstructionInfo) || !FollowingTutorial ||
            editing || stockOpen || manorNotice != null || upgradeDialog != null) return null;
        int quest = Game.ActiveQuestId;
        if (InConstructionInfo)
            return quest == 5 && !InConstructionPrompt && inspectedJob.ObjectId == 5001 &&
                FirstTutorialWorksite(5001) == inspectedJob.Site
                ? new(quest, null, new(700 + ManorSidePaneOffset, 668), TutorialDirection.Right) : null;
        if (quest == 11)
            return new(quest, null, new(65, -16), TutorialDirection.Down, ManorCommand.Friends);
        if (TutorialStoreObject.HasValue)
            return new(quest, null, new(6, 58), TutorialDirection.Right, ManorCommand.Build);
        Tile? site = null;
        if (quest == 5) site = FirstTutorialWorksite(5001);
        else if (quest is 2 or 3)
        {
            foreach (Tile tile in TutorialSites())
            {
                if (Game.GetStructureId(tile) != FarmGame.LandId || Game.GetLand(tile) != LandStage.Ready) continue;
                var stage = Game.GetPlot(tile, CurrentTime);
                if (quest == 2 && stage == CropStage.Empty) site = tile;
                if (quest == 3 && stage == CropStage.Mature && Game.GetPlantId(tile) == FarmGame.SpinachId)
                {
                    site = tile;
                    break;
                }
            }
        }
        return site.HasValue ? new(quest, site, default, TutorialDirection.Down) : null;
    }

    private Tile? FirstTutorialWorksite(int id)
    {
        foreach (var tile in TutorialSites())
            if (Game.GetStructureId(tile) == id && Game.GetLand(tile) == LandStage.Building) return tile;
        return null;
    }

    private void UpdateTutorialPointer()
    {
        var pointer = FindTutorialPointer();
        if (pointer == tutorialPointer) return;
        tutorialPointer = pointer;
        tutorialPointerSince = animationTime;
    }

    private void DrawTutorialPointer(DrawingContext g, bool mapObject)
    {
        if (tutorialPointer is {} pointer && pointer.Site.HasValue == mapObject)
            TutorialArrow.Draw(g, content, PointerCenter(pointer), pointer.Direction, animationTime - tutorialPointerSince);
    }

}
