using WindEngine.Input;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private enum CandyLesson { None, BananaPear, Cancel, BananaPineapple, Compose }
    private const int ComposeCandy = 1, CancelCandy = 2, CloseCandy = 3;
    private const int ShelfTop = 100, ShelfHeight = 638, CandyRowHeight = 181;
    private static readonly Rect CandyGiftOk = new(459, 438, 122, 52);
    private readonly HashSet<int> ingredients = [];
    private readonly List<int> fruitShelf = [], sweetShelf = [], candyControls = [];
    private readonly List<(int Id, double Born)> fallingFruit = [];
    private CandyLesson candyLesson;
    private int candyFocus, candyToDrop;
    private readonly ManorListScroll fruitList = MakeCandyList(true), sweetList = MakeCandyList(false);
    private int pendingSweet;
    private double composeStarted;
    private bool candyGiftNotice, candyKeyboard, candyOutSound;
    private string kitchenText = "";
    private CandyKitchenArt? kitchenArt;

    private bool OpenCandyKitchen()
    {
        bool received = Game.CandyGiftReceived;
        if (!Game.EnterCandyHouse()) return false;
        kitchenArt ??= new(content);
        ingredients.Clear();
        fallingFruit.Clear();
        pendingSweet = candyToDrop = 0;
        fruitList.ScrollTo(0);
        sweetList.ScrollTo(0);
        candyGiftNotice = !received;
        candyKeyboard = false;
        candyLesson = Game.CandyGuideComplete ? CandyLesson.None : CandyLesson.BananaPear;
        kitchenText = candyLesson == CandyLesson.None ? "CANDY_INFOBOARD_CONTENT" : "CANDY_GUIDE_FIRST";
        RefreshCandyShelves();
        candyFocus = candyControls[0];
        page = Page.Candy;
        SaveProgress();
        return true;
    }

    private int KitchenCount(int id) => id < 1200
        ? Game.InventoryCount(id) - (pendingSweet == 0 && ingredients.Contains(id) ? 5 : 0)
        : Game.CandyCount(id) - (id == pendingSweet ? 1 : 0);

    private void RefreshCandyShelves()
    {
        fruitShelf.Clear();
        sweetShelf.Clear();
        for (int id = 1101; id <= 1106; id++)
            if (KitchenCount(id) > 0) fruitShelf.Add(id);
        for (int id = 1201; id <= 1208; id++)
            if (KitchenCount(id) > 0) sweetShelf.Add(id);
        fruitList.SetContentLength(fruitShelf.Count * CandyRowHeight);
        sweetList.SetContentLength(sweetShelf.Count * CandyRowHeight);
        BindCandyShelf(fruitList, fruitShelf);
        BindCandyShelf(sweetList, sweetShelf);
        candyControls.Clear();
        candyControls.AddRange(fruitShelf);
        candyControls.Add(CancelCandy);
        candyControls.Add(ComposeCandy);
        candyControls.AddRange(sweetShelf);
        candyControls.Add(CloseCandy);
        if (!candyControls.Contains(candyFocus)) candyFocus = candyControls[0];
    }

    private static Rect CandyShelfBounds(bool fruit) => new(fruit ? 10 : 820, ShelfTop, 174, ShelfHeight);
    private static ManorListScroll MakeCandyList(bool fruit)
    {
        var bounds = CandyShelfBounds(fruit);
        return new(new(bounds.X - 6, ShelfTop, 204, ShelfHeight), inputBounds: bounds);
    }

    private void BindCandyShelf(ManorListScroll list, List<int> items)
    {
        Rect area = list.InputBounds;
        list.SetButtons(items.Select((id, i) => new ManorListButton(new(area.X, ShelfTop + i * CandyRowHeight,
            area.Width, CandyRowHeight), ManorCatalog.Default.FindItem(id)!.Name, _ => ActivateCandy(id))));
    }

    private void ActivateCandy(int control)
    {
        if (candyGiftNotice || pendingSweet != 0) return;
        candyKeyboard = false;
        candyFocus = control;
        ChooseCandy(control);
    }

    private void DismissCandyGift() { candyGiftNotice = false; PlayFarmSound(37); }

    private Rect KitchenControlBounds(int id)
    {
        if (id == ComposeCandy) return kitchenArt!.Bounds("CandyHandleStop", content);
        if (id == CancelCandy) return kitchenArt!.Bounds("CandyCancel1", content);
        if (id == CloseCandy)
        {
            var image = content.Picture("QuestClose");
            return new(1014 - image.Width, 10, image.Width, image.Height);
        }
        bool fruit = id < 1200;
        var shelf = fruit ? fruitShelf : sweetShelf;
        return new(fruit ? 10 : 820, ShelfTop + shelf.IndexOf(id) * CandyRowHeight - (int)(fruit ? fruitList : sweetList).Offset,
            174, CandyRowHeight);
    }

    private void CandyKey(KeyCode key)
    {
        if (pendingSweet != 0) return;
        if (candyGiftNotice)
        {
            if (key is KeyCode.Back or KeyCode.Escape or KeyCode.Return or KeyCode.Space) DismissCandyGift();
            return;
        }
        if (key is KeyCode.Back or KeyCode.Escape) { ChooseCandy(CloseCandy); return; }
        if (key is KeyCode.Return or KeyCode.Space) { ChooseCandy(candyFocus); return; }
        int direction = key switch
        {
            KeyCode.Right or KeyCode.Down or KeyCode.Tab => 1,
            KeyCode.Left or KeyCode.Up => -1,
            _ => 0
        };
        if (direction == 0) return;
        candyKeyboard = true;
        int index = candyControls.IndexOf(candyFocus);
        candyFocus = candyControls[(index + direction + candyControls.Count) % candyControls.Count];
        if (candyFocus < 1100) return;
        bool fruit = candyFocus < 1200;
        int top = (fruit ? fruitShelf : sweetShelf).IndexOf(candyFocus) * CandyRowHeight;
        (fruit ? fruitList : sweetList).Reveal(top, top + CandyRowHeight);
    }

    private void ChooseCandy(int control)
    {
        if (control == CloseCandy)
        {
            PlayFarmSound(38);
            ingredients.Clear();
            page = Page.Manor;
        }
        else if (control == CancelCandy)
        {
            PlayFarmSound(38);
            if (candyLesson is not (CandyLesson.None or CandyLesson.Cancel)) return;
            ingredients.Clear();
            fallingFruit.Clear();
            if (candyLesson == CandyLesson.Cancel) candyLesson = CandyLesson.BananaPineapple;
            RefreshCandyShelves();
        }
        else if (control == ComposeCandy) StartCandyMix();
        else if (control < 1200) AddCandyFruit(control);
        else if (candyLesson == CandyLesson.None && Game.CandyCount(control) > 0)
        {
            PlayFarmSound(38);
            PlayFarmSound(37);
            ingredients.Clear();
            candyToDrop = control;
            BeginEdit(false);
            placing = true;
            selected = scene.Pick(camera + new Vector2(Width/2, Height/2));
            newDraftAwaitingTap = true;
            page = Page.Manor;
        }
    }

    private void AddCandyFruit(int id)
    {
        if (ingredients.Contains(id)) { PlayFarmSound(58); return; }
        if (KitchenCount(id) < 5) { kitchenText = "CANDY_INFOBOARD_WARNING"; PlayFarmSound(58); return; }
        if (candyLesson == CandyLesson.BananaPear && id is not (1101 or 1105) ||
            candyLesson == CandyLesson.BananaPineapple && id is not (1101 or 1102) ||
            candyLesson is CandyLesson.Cancel or CandyLesson.Compose) return;
        ingredients.Add(id);
        fallingFruit.Add((id, animationTime));
        kitchenText = "CANDY_INFOBOARD_CONTENT";
        PlayFarmSound(37);
        if (ingredients.Count == 2 && candyLesson != CandyLesson.None)
        {
            bool trial = candyLesson == CandyLesson.BananaPear;
            candyLesson = trial ? CandyLesson.Cancel : CandyLesson.Compose;
            kitchenText = trial ? "CANDY_GUIDE_SEDOND" : "CANDY_GUIDE_THIRD";
        }
        RefreshCandyShelves();
    }

    private void StartCandyMix()
    {
        if (ingredients.Count < 2) { kitchenText = "CANDY_KIND_WARNING"; PlayFarmSound(58); return; }
        if (candyLesson is not (CandyLesson.None or CandyLesson.Compose)) return;
        // Reserve in the open window, then persist both the debit and the finished candy in one save.
        pendingSweet = Game.MixCandy(ingredients.ToArray());
        if (pendingSweet == 0) return;
        composeStarted = animationTime;
        candyLesson = CandyLesson.None;
        candyOutSound = false;
        PlayFarmSound(124);
        SaveProgress();
        RefreshCandyShelves();
    }

    private void UpdateCandyKitchen()
    {
        fallingFruit.RemoveAll(fruit => animationTime - fruit.Born >= .7);
        if (pendingSweet == 0) return;
        double age = animationTime - composeStarted;
        if (age >= 3 && !candyOutSound) { candyOutSound = true; PlayFarmSound(100); }
        if (age < 5.2) return;
        pendingSweet = 0;
        ingredients.Clear();
        kitchenText = "CANDY_INFOBOARD_CONTENT";
        RefreshCandyShelves();
    }
}
