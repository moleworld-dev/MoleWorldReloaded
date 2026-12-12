using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Rendering;
using System.Text.Json;
using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Resources;
using WindEngine.Particles.Cocos;
using Matrix3x2 = System.Numerics.Matrix3x2;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Bouquet;

internal enum StudioAction { Stay, Close, Place }

internal sealed class GreenhouseView
{
    private static readonly Rect Inventory = new(124, 100, 159, 668), Recipes = new(320, 121, 699, 647);
    private static readonly Rect FlowersTab = new(4, 97, 110, 104), BouquetsTab = new(4, 201, 110, 104);
    private static readonly Rect GiftButton = new(9, 330, 91, 39);
    private static readonly Color Brown = new(102, 0, 0), Missing = new(219, 0, 17);
    private static readonly int[] FlowerIds = ManorCatalog.Default.Items.Where(item => item.Type == 26 && !FarmGame.IsBouquet(item.Id))
        .Select(item => item.Id).Order().ToArray();
    private Dictionary<string, Rect> frames = [];
    private string tip = "", shortage = "";
    private Action<int> sound = null!;
    private bool bouquets, giftMode, inventoryFocus, keyboard;
    private int selectedRecipe, selectedInventory, giftId;
    private int[] stockButtons = [];
    private FarmGame? stockButtonsGame;
    private Action<StudioAction> finish = null!;
    private readonly ManorListScroll inventoryList = new(Inventory), recipeList = new(Recipes);
    private double sinceCraft = double.PositiveInfinity;
    private ResidentMessageBox? dialog;
    private ParticleDefinition starDefinition = null!;
    private ParticleRenderer starRenderer = null!;
    private readonly List<(int Recipe, ParticleSystem Burst)> stars = [];

    internal void Open(ManorContent content, Action<int> play, ResourceManager resources, RenderContext render, FarmGame game,
        Action<StudioAction> completed)
    {
        if (frames.Count == 0)
        {
            using var data = JsonDocument.Parse(content.Data("GreenhouseFrames"));
            frames = data.RootElement.GetProperty("frames").EnumerateObject().ToDictionary(p => p.Name,
                p => new Rect(p.Value[0].GetInt32(), p.Value[1].GetInt32(), p.Value[2].GetInt32(), p.Value[3].GetInt32()));
            tip = data.RootElement.GetProperty("tip").GetString()!;
            shortage = data.RootElement.GetProperty("shortage").GetString()!;
            using var effect = resources.Get<ParticleAsset>(new("mole", "GreenhouseBurst")).Load();
            starDefinition = effect.Value.Definition;
            starRenderer = new(render);
        }
        sound = play;
        finish = completed;
        bouquets = giftMode = inventoryFocus = keyboard = false;
        selectedRecipe = selectedInventory = giftId = 0;
        RefreshStockControls(Stock(game), game);
        recipeList.SetContentLength((FarmGame.BouquetRecipes.Count + 1) * 189);
        recipeList.SetRows(FarmGame.BouquetRecipes.Count, 189, i => Item(FarmGame.BouquetRecipes[i].Id).Name, i =>
        {
            keyboard = false;
            Craft(game, i);
        }, firstRow: 1);
        inventoryList.ScrollTo(0);
        recipeList.ScrollTo(0);
        dialog = null;
        stars.Clear();
        sinceCraft = double.PositiveInfinity;
    }

    internal void Update(double dt)
    {
        sinceCraft += dt;
        foreach (var (_, burst) in stars) burst.Update((float)dt);
        stars.RemoveAll(effect => effect.Burst.IsFinished);
    }
    private static CatalogItem Item(int id) => ManorCatalog.Default.FindItem(id)!;
    private int[] Stock(FarmGame game) => (bouquets ? FarmGame.BouquetRecipes.Select(r => r.Id).Order() : FlowerIds.AsEnumerable())
        .Where(id => game.InventoryCount(id) > 0).ToArray();
    private void Tab(bool products, FarmGame game)
    {
        bouquets = products;
        giftMode = false;
        selectedInventory = 0;
        RefreshStockControls(Stock(game), game);
        inventoryList.ScrollTo(0);
        inventoryFocus = true;
    }

    private void Sprite(DrawingContext g, ManorContent art, string frame, int x, int y, int width = 0, int height = 0)
    {
        Rect src = frames[frame];
        if (width == 0) width = src.Width;
        if (height == 0) height = src.Height;
        g.DrawImage(art.Picture("GreenhouseAtlas"), new(x - width / 2, y - height / 2, width, height), src);
    }
    private static void Picture(DrawingContext g, ManorContent art, string name, int x, int y)
    {
        var image = art.Picture(name);
        g.DrawImage(image, x - image.Width / 2, y - image.Height / 2);
    }
    private static void Icon(DrawingContext g, ManorContent art, int id, int x, int y, float scale)
    {
        if (art.Catalog.Icon(id) is not {} icon) return;
        int w = (int)MathF.Round(icon.Source.Width * scale), h = (int)MathF.Round(icon.Source.Height * scale);
        icon.Draw(g, art, new(x - w / 2, y - h / 2, w, h));
    }
    private static void Label(DrawingContext g, ManorHud hud, string value, int x, int y, int size, Color color) =>
        hud.Text(g, value, x - hud.TextWidth(value, size) / 2, y - hud.LineHeight(size) / 2, size, color);

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent art, FarmGame game)
    {
        g.SetColorizeImages(false);
        g.Clear(new(239, 170, 66));
        Sprite(g, art, "storebottom_2", 207, 576, 211, 1152);
        int[] stock = Stock(game);
        RefreshStockControls(stock, game);
        inventoryList.Draw(g, graphics => DrawStockRows(graphics, hud, art, game, stock));
        recipeList.Draw(g, graphics => DrawRecipeRows(graphics, hud, art, game));
        g.DrawImage(art.Picture("IpadStoreBack"), 0, 0);
        Picture(g, art, "StudioTitle", 512, 49);
        g.DrawImage(art.Picture("IpadButtonClose"), 945, 10);
        DrawTab(g, art, FlowersTab, !bouquets, "StudioFlower");
        DrawTab(g, art, BouquetsTab, bouquets, "StudioBouquet");
        if (bouquets && stock.Any(game.CanSendBouquet))
        {
            Sprite(g, art, "buttonsend", GiftButton.X + GiftButton.Width/2, GiftButton.Y + GiftButton.Height/2, GiftButton.Width, GiftButton.Height);
            if (giftMode)
            {
                Outline(g, GiftButton.X, GiftButton.Y, GiftButton.Width, GiftButton.Height);
                hud.Wrap(g, "选择要送给丝尔特的作品", new(11, 379, 92, 95), 17, Brown);
            }
        }
        if (sinceCraft < 1.5)
        {
            var shine = art.Picture("GreenhouseShine");
            float scale = (float)(sinceCraft < .5 ? 1 + 4*sinceCraft : sinceCraft < 1 ? 3 : Math.Max(.01, 9 - 6*sinceCraft));
            float a = (float)(Math.Min(1, sinceCraft) * Math.Tau);
            Transform2D rotation = Transform2D.Identity;
            rotation.M00 = rotation.M11 = scale * MathF.Cos(a);
            rotation.M01 = -scale * MathF.Sin(a);
            rotation.M10 = -rotation.M01;
            g.DrawImageMatrix(shine, ref rotation, new(0, 0, shine.Width, shine.Height), 90, 228);
        }
        dialog?.Draw(g, hud, art);
    }

    private void DrawTab(DrawingContext g, ManorContent art, Rect bounds, bool active, string icon)
    {
        int width = active ? 110 : 99, x = bounds.X + width / 2, y = bounds.Y + 52;
        Sprite(g, art, active ? "studio_button1" : "studio_button2", x, y);
        Picture(g, art, icon, x, y);
    }

    private void DrawStockRows(DrawingContext g, ManorHud hud, ManorContent art, FarmGame game, int[] stock)
    {
        float offset = inventoryList.Offset;
        for (int i = (int)(offset / 169); i < stock.Length; i++)
        {
            int top = Inventory.Y + i * 169;
            if (top - offset >= ManorApp.Height) break;
            int id = stock[i], x = Inventory.X + 80, y = top + 94;
            Sprite(g, art, bouquets ? "cropitemback" : "cropitemback_2", x, y, 128, 136);
            Icon(g, art, id, x, y, bouquets ? .8f : .7f);
            if (bouquets) Label(g, hud, Item(id).Name, x, top + 49, 20, Brown);
            Label(g, hud, "X " + game.InventoryCount(id), x + 17, top + 145, 20, Brown);
            if (keyboard && inventoryFocus && selectedInventory == i) Outline(g, x - 64, y - 69, 128, 138);
        }
    }

    private void DrawRecipeRows(DrawingContext g, ManorHud hud, ManorContent art, FarmGame game)
    {
        float offset = recipeList.Offset;
        for (int row = (int)(offset / 189); row <= FarmGame.BouquetRecipes.Count; row++)
        {
            int top = Recipes.Y + row * 189;
            if (top - offset >= ManorApp.Height) break;
            if (row == 0)
            {
                Sprite(g, art, "studio_tip", 660, top + 119);
                hud.Wrap(g, tip, new(447, top + 58, 446, 130), 25, new(80, 4, 0), 28);
            }
            else DrawRecipe(g, hud, art, game, row - 1, top);
        }
    }
    private void DrawRecipe(DrawingContext g, ManorHud hud, ManorContent art, FarmGame game, int index, int top)
    {
        var recipe = FarmGame.BouquetRecipes[index];
        Sprite(g, art, "studio_ditiao", 670, top + 95);
        for (int i = 0; i < recipe.Materials.Count; i++)
        {
            var m = recipe.Materials[i];
            bool three = recipe.Materials.Count >= 3;
            int x = Recipes.X + (three ? 40 + i * 150 : 90 + i * 180);
            int sign = Recipes.X + (i + 1) * (three ? 160 : 240);
            Icon(g, art, m.Id, x + 60, top + 95, .75f * .75f);
            Label(g, hud, m.Count.ToString(), x + 86, top + 129, 22, game.InventoryCount(m.Id) >= m.Count ? Color.Black : Missing);
            Sprite(g, art, i + 1 == recipe.Materials.Count ? "denghao" : "plus", sign, top + 109);
        }
        Icon(g, art, recipe.Id, 878, top + 115, .85f);
        Label(g, hud, Item(recipe.Id).Name, 878, top + 55, 20, Brown);
        foreach (var (recipeIndex, burst) in stars)
        {
            if (recipeIndex == index)
                starRenderer.Draw(g, burst, art.Picture("GreenhouseStars"),
                    Matrix3x2.CreateScale(1, -1) * Matrix3x2.CreateTranslation(880, top + 89));
        }
        if ((Item(recipe.Id).Field("store_able") & 4) != 0) Sprite(g, art, "storeitemback_new", 964, top + 40);
        if (keyboard && !inventoryFocus && selectedRecipe == index) Outline(g, 334, top + 15, 671, 159);
    }
    private static void Outline(DrawingContext g, int x, int y, int w, int h)
    {
        g.SetColor(new(255, 252, 170)); g.DrawRect(x, y, w, h);
    }

    internal ManorListScroll? ListAt(Vector2 point) => dialog == null
        ? ManorHud.Inside(Inventory, point) ? inventoryList : ManorHud.Inside(Recipes, point) ? recipeList : null
        : null;

    private void RefreshStockControls(int[] stock, FarmGame game)
    {
        if (ReferenceEquals(stockButtonsGame, game) && stock.AsSpan().SequenceEqual(stockButtons)) return;
        stockButtonsGame = game;
        stockButtons = stock;
        inventoryList.SetContentLength(stock.Length * 169);
        inventoryList.SetRows(stock.Length, 169, i => Item(stock[i]).Name, i =>
        {
            keyboard = false;
            selectedInventory = i;
            inventoryFocus = true;
            finish(TakeStock(game, stock[i]));
        });
    }

    internal ResidentMessageBox? Prompt => dialog;
    internal bool HasGiftControl(FarmGame game) => bouquets && FarmGame.BouquetRecipes.Any(recipe => game.CanSendBouquet(recipe.Id));

    internal void AddControls(FarmGame game, Action<Rect, string, Action> add, Action close)
    {
        add(new(945, 10, 69, 69), "关闭", close);
        add(FlowersTab, "鲜花", () => ChooseTab(false));
        add(BouquetsTab, "花束", () => ChooseTab(true));
        if (HasGiftControl(game)) add(GiftButton, "赠送", () => { keyboard = false; giftMode = !giftMode; });

        void ChooseTab(bool products)
        {
            keyboard = false;
            Tab(products, game);
        }
    }

    private void Craft(FarmGame game, int index)
    {
        if (sinceCraft < .5) return;
        selectedRecipe = index;
        var recipe = FarmGame.BouquetRecipes[index];
        if (!game.ComposeBouquet(recipe.Id))
        {
            sound(58);
            dialog = ResidentMessageBox.Notice(shortage);
            return;
        }
        sound(59);
        stars.Add((index, new ParticleSystem(starDefinition, (uint)Random.Shared.Next(1, int.MaxValue))
            { PositionType = ParticlePositionType.Grouped }));
        sinceCraft = 0;
        Tab(true, game);
        selectedInventory = Math.Max(0, Array.IndexOf(Stock(game), recipe.Id));
        Reveal(false);
    }

    private StudioAction TakeStock(FarmGame game, int id)
    {
        if (!bouquets) return StudioAction.Stay;
        if (giftMode)
        {
            if (game.CanSendBouquet(id))
            {
                giftId = id;
                dialog = ResidentMessageBox.Confirm(game.FormatMessage($"把「{Item(id).Name}」送给丝尔特吗？"));
            }
            else dialog = ResidentMessageBox.Notice("这件作品不能赠送。");
            return StudioAction.Stay;
        }
        if (!game.SelectConstruction(id) || game.InventoryCount(id) <= 0) return StudioAction.Stay;
        sound(36);
        return StudioAction.Place;
    }

    internal void AnswerDialog(bool? response, FarmGame game)
    {
        if (!response.HasValue) return;
        dialog = null;
        if (giftId != 0 && response.Value)
        {
            game.SendBouquetToSilt(giftId);
            giftMode = false;
            var stock = Stock(game);
            selectedInventory = Math.Clamp(selectedInventory, 0, Math.Max(0, stock.Length - 1));
            RefreshStockControls(stock, game);
        }
        giftId = 0;
    }

    private void Reveal(bool recipes)
    {
        int top = recipes ? (1 + selectedRecipe) * 189 : selectedInventory * 169;
        (recipes ? recipeList : inventoryList).Reveal(top, top + (recipes ? 189 : 169));
    }
    internal StudioAction Key(KeyCode key, FarmGame game)
    {
        if (dialog != null) { AnswerDialog(dialog.Key(key), game); return StudioAction.Stay; }
        keyboard = true;
        if (key is KeyCode.Escape or KeyCode.Back)
        {
            if (!giftMode) return StudioAction.Close;
            giftMode = false;
        }
        else if (key == KeyCode.Tab) Tab(!bouquets, game);
        else if (key == (KeyCode)'G' && bouquets && Stock(game).Any(game.CanSendBouquet)) { giftMode = !giftMode; inventoryFocus = true; }
        else if (key is KeyCode.Left or KeyCode.Right) inventoryFocus = key == KeyCode.Left;
        else if (key is KeyCode.Up or KeyCode.Down or KeyCode.Prior or KeyCode.Next)
        {
            int step = key switch { KeyCode.Up => -1, KeyCode.Down => 1, KeyCode.Prior => -3, _ => 3 };
            if (inventoryFocus) selectedInventory = Math.Clamp(selectedInventory + step, 0, Math.Max(0, Stock(game).Length - 1));
            else selectedRecipe = Math.Clamp(selectedRecipe + step, 0, FarmGame.BouquetRecipes.Count - 1);
            Reveal(!inventoryFocus);
        }
        else if (key is KeyCode.Return or KeyCode.Space)
        {
            if (!inventoryFocus) Craft(game, selectedRecipe);
            else if (Stock(game) is {} stock && selectedInventory < stock.Length) return TakeStock(game, stock[selectedInventory]);
        }
        return StudioAction.Stay;
    }
}
