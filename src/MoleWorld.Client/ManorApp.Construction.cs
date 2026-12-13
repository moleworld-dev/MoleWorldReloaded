using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using System.Globalization;
using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private enum ConstructionAction { Finish, Shop, Remove }
    private static readonly Rect ConstructionQuick = new(710,627,132,104), ConstructionShop = new(872,627,132,104),
        ConstructionDelete = new(696,323,62,62);
    private ConstructionQuote inspectedJob;
    private ConstructionQuote? constructionOffer;
    private ResidentMessageBox? constructionPrompt;
    private ConstructionAction constructionFocus, constructionAnswer;
    private bool constructionKeyboard;
    private readonly List<(Vector2 Origin, int Amount, string Icon, double Start)> farmAmounts = [];

    internal bool InConstructionInfo => page == Page.ConstructionInfo;
    internal bool InConstructionPrompt => InConstructionInfo && constructionPrompt != null;
    internal (int Key, Tile Site, int HouseId, int Action, Vector2 Position)[] ResidenceResidents => crowd.ResidenceResidents;
    internal (Tile House, Tile BornTile, Vector2 Position)? LastResidenceBirth => crowd.LastResidenceBirth;

    private void OnBuildingCompleted(Tile site, int objectId, int experience, int coins)
    {
        StartPlacedBuildingAnimation(site, objectId);
        var origin = PropertyRewardOrigin(site);
        if (coins > 0) farmAmounts.Add((origin - new Vector2(0, 1.2f * IpadUi.FontHeight), coins, "FieldGold", animationTime));
        if (experience > 0) farmAmounts.Add((origin, experience, "FieldXp", animationTime));
        if (FarmGame.IsResidence(objectId) && objectId != 60004)
            farmAmounts.Add((origin + new Vector2(0, 2 * IpadUi.FontHeight), 1, "HudMole", animationTime));
    }

    private void StartPlacedBuildingAnimation(Tile site, int id)
    {
        if (ManorCatalog.Default.FindItem(id)?.Field("rest_place") is 3 or 4 &&
            (FarmGame.UsesBuildingWorker(id) || scenery.HasPlacedInteraction(id)))
            buildingAnimationStarts[site] = animationTime;
    }

    private bool TryOpenConstruction(Tile tile)
    {
        var site = Game.ResolveSite(tile);
        if (Game.GetStructureId(site) == FarmGame.HighlandStepsId && Game.GetLand(site) == LandStage.Ready)
        {
            // Ladder.processTouched clears the finished stair selection without moving the player.
            selected = null;
            return true;
        }
        if (Game.GetConstructionQuote(tile,CurrentTime) is not {} quote || FarmGame.IsSeedBed(quote.ObjectId)) return false;
        var item = ManorCatalog.Default.FindItem(quote.ObjectId)!;
        // Object.processTouched4Sound only plays the property's music once isFinished is set.
        // Building supplies sound 32 during construction; Bridge and Ladder have no fallback.
        if (item.Id != 60004 && item.Type != 14 && !FarmGame.IsCrossing(item.Id)) PlayFarmSound(32);
        if (!quote.CanInspect) { selected = null; return true; }
        selected = quote.Site;
        inspectedJob = quote;
        constructionPrompt = null;
        constructionOffer = null;
        constructionFocus = quote.Shells > 0 ? ConstructionAction.Finish : ConstructionAction.Shop;
        constructionKeyboard = false;
        page = Page.ConstructionInfo;
        return true;
    }

    private ConstructionQuote? CurrentConstruction(DateTimeOffset now) =>
        Game.GetConstructionQuote(inspectedJob.Site,now) is { CanInspect:true } live &&
        inspectedJob.SameJob(live) ? live : null;

    private void CloseConstructionInfo()
    {
        constructionPrompt = null;
        constructionOffer = null;
        page = Page.Manor;
    }

    private void BuildConstructionControls()
    {
        AddSidePaneDismiss(CloseConstructionInfo, () => { PlayFarmSound(38); CloseConstructionInfo(); });
        AddDialogButton(dialogButtons, AtManorSidePane(ConstructionQuick), "立即完成", () => Select(ConstructionAction.Finish), focusable: false);
        AddDialogButton(dialogButtons, AtManorSidePane(ConstructionShop), "获取贝壳", () => Select(ConstructionAction.Shop), focusable: false);
        AddDialogButton(dialogButtons, AtManorSidePane(ConstructionDelete), "拆除", () => Select(ConstructionAction.Remove), focusable: false);
        void Select(ConstructionAction action)
        {
            constructionKeyboard = false;
            ChooseConstructionAction(action);
        }
    }

    private void OpenConstructionShells()
    {
        // The original button opens the paid shell store. The local store's free-shell button opens this task page.
        CloseConstructionInfo();
        OpenTasks();
        questBook!.ShowDaily(Game,CurrentTime);
    }

    private void ChooseConstructionAction(ConstructionAction action)
    {
        if (CurrentConstruction(CurrentTime) is not {} quote) { CloseConstructionInfo(); return; }
        var item = ManorCatalog.Default.FindItem(quote.ObjectId)!;
        if (action == ConstructionAction.Finish && quote.Shells < 1 ||
            action == ConstructionAction.Remove && item.Field("destroyable") == 0) return;
        PlayFarmSound(37);
        if (action == ConstructionAction.Shop) { OpenConstructionShells(); return; }
        constructionOffer = quote;
        constructionAnswer = action == ConstructionAction.Finish && Game.BonusCurrency < quote.Shells ? ConstructionAction.Shop : action;
        string message = constructionAnswer switch
        {
            ConstructionAction.Shop => RemodelMessage("NO_VIPGOLD_CONTENT"),
            ConstructionAction.Remove => EditText("REMOVE_BUILDING_CONTENT").Replace("%@",item.Name),
            _ => FieldString("USE_VIPGOLD_CONTENT").Replace("%d",quote.Shells.ToString(CultureInfo.InvariantCulture))
        };
        constructionPrompt = ResidentMessageBox.Confirm(message);
    }

    private void AnswerConstruction(bool? answer)
    {
        if (!answer.HasValue) return;
        var offer = constructionOffer;
        constructionPrompt = null;
        constructionOffer = null;
        PlayFarmSound(answer.Value ? 37 : 38);
        var now = CurrentTime;
        if (CurrentConstruction(now) is not {} live) { CloseConstructionInfo(); return; }
        if (!answer.Value || !offer.HasValue) return;
        if (constructionAnswer == ConstructionAction.Shop) { OpenConstructionShells(); return; }
        if (constructionAnswer == ConstructionAction.Remove)
        {
            // CropInfoView.onChooseYes removes only Bridge; for an ordinary Building it closes the panel.
            if (live.CanRemoveBridge && Game.CancelBridgeConstruction(offer.Value,now)) SaveProgress();
            CloseConstructionInfo();
            return;
        }
        if (!Game.FinishConstruction(offer.Value,now)) { CloseConstructionInfo(); return; }
        var origin = PropertyRewardOrigin(live.Site) - new Vector2(0, 1.2f * IpadUi.FontHeight);
        farmAmounts.Add((origin, -live.Shells, "FieldShell", animationTime));
        CloseConstructionInfo();
        SaveProgress();
    }

    private void KeyConstructionInfo(KeyCode key)
    {
        if (constructionPrompt != null) { AnswerConstruction(constructionPrompt.Key(key)); return; }
        if (key is KeyCode.Escape or KeyCode.Back) { PlayFarmSound(38); CloseConstructionInfo(); return; }
        if (key is KeyCode.Return or KeyCode.Space) { ChooseConstructionAction(constructionFocus); return; }
        if (key is not (KeyCode.Up or KeyCode.Down or KeyCode.Left or KeyCode.Right or KeyCode.Tab)) return;
        if (CurrentConstruction(CurrentTime) is not {} quote) { CloseConstructionInfo(); return; }
        Span<ConstructionAction> actions = stackalloc ConstructionAction[3];
        int count = 0;
        if (quote.Shells > 0) actions[count++] = ConstructionAction.Finish;
        actions[count++] = ConstructionAction.Shop;
        if (ManorCatalog.Default.FindItem(quote.ObjectId)!.Field("destroyable") != 0) actions[count++] = ConstructionAction.Remove;
        int index = 0;
        while (index < count && actions[index] != constructionFocus) index++;
        constructionFocus = actions[(index + (key is KeyCode.Left or KeyCode.Up ? count-1 : 1)) % count];
        constructionKeyboard = true;
    }

    private void DrawConstructionInfo(DrawingContext g)
    {
        DrawScene(g, showFarmAmounts: true);
        if (CurrentConstruction(CurrentTime) is not {} quote) return;
        var item = ManorCatalog.Default.FindItem(quote.ObjectId)!;
        var cream = new Color(255,255,204);
        g.SetColorizeImages(false);
        BeginManorSidePane(g, 697);
        g.DrawImage(content.Picture("FieldEdge"),FieldLeft,0);
        g.DrawImage(content.Picture("FieldInfo"),721,50);
        void Label(string text,int x,int y,int size,Color color) =>
            hud.Text(g,text,x-hud.TextWidth(text,size)/2,y-hud.LineHeight(size)/2,size,color);
        Label(item.Name,854,66,20,cream);
        if ((content.Catalog.Structure(item.Id,0) ?? content.Catalog.Icon(item.Id)) is {} image)
        {
            float scale = Math.Min(1f, Math.Min(265f/image.Source.Width,238.5f/image.Source.Height));
            int w = (int)MathF.Round(image.Source.Width*scale), h = (int)MathF.Round(image.Source.Height*scale);
            image.Draw(g,content,new(854-w/2,234-h/2,w,h));
        }
        if (item.Field("destroyable") != 0) FieldArt(g,"Delete",727,354);
        DrawInfoProgress(g, quote.ProgressPercent, quote.RemainingSeconds);
        FieldArt(g,"Note",854,543);
        hud.Wrap(g,FieldString("VIPGOLD_QUICK_WORK"),new(730,498,249,90),IpadUi.UiFontSize,new Color(239,154,74));
        g.DrawImage(content.Picture("FieldQuick"),ConstructionQuick.X,ConstructionQuick.Y);
        FieldLabel(g,quote.Shells.ToString(CultureInfo.InvariantCulture),755,696,new Color(255,0,0));
        g.DrawImage(content.Picture("IslandApartmentShop"),ConstructionShop.X,ConstructionShop.Y);
        g.DrawImage(content.Picture("FieldClose"),FieldClose.X,FieldClose.Y);
        if (constructionKeyboard && constructionPrompt == null)
            DrawArcadeFocus(g,constructionFocus switch { ConstructionAction.Finish => ConstructionQuick, ConstructionAction.Shop => ConstructionShop, _ => ConstructionDelete });
        g.PopState();
        DrawTutorialPointer(g, mapObject: false);
        constructionPrompt?.Draw(g,hud,content);
    }

    private void DrawFarmAmounts(DrawingContext g)
    {
        foreach (var entry in farmAmounts)
            if (animationTime >= entry.Start)
                DrawFarmAmount(g, entry.Origin-camera, entry.Amount, entry.Icon, animationTime-entry.Start);
    }

    private void DrawFarmAmount(DrawingContext g, Vector2 at, int amount, string icon, double elapsed)
    {
        int x = (int)MathF.Round(at.X), y = (int)Math.Round(at.Y-scene.TileHeight*elapsed);
        int alpha = (int)Math.Round(255*(1-elapsed/3));
        var currency = content.Picture(icon);
        var numbers = content.Picture("HudNumbers");
        int w = IpadUi.FontWidth, h = IpadUi.FontHeight, columns = numbers.Width/w;
        g.PushState();
        g.SetColorizeImages(true); g.SetColor(new Color(255,255,255,alpha));
        g.DrawImage(currency,x-currency.Width/2,y-currency.Height);
        int left = x+20, top = y-(currency.Height+h)/2;
        g.SetColor((amount, icon) switch
        {
            (< 0, "HudMole") => new Color(255,0,0,alpha),
            (< 0, _) => new Color(229,0,0,alpha),
            (_, "FieldXp") => new Color(0,255,255,alpha),
            (_, "HudMole") => new Color(255,127,0,alpha),
            _ => new Color(255,240,0,alpha)
        });
        foreach (char digit in amount.ToString("+0;-0;0", CultureInfo.InvariantCulture))
        {
            int index = digit-32;
            g.DrawImage(numbers,new Rect(left,top,w,h),new Rect(index%columns*w,index/columns*h,w,h));
            left += w;
        }
        g.PopState();
    }
}
