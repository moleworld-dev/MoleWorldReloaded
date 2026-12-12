using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    // GiftCell.cellSize on iPad. Unlike the field selector, this list has a single narrow column.
    private const int RemodelLeft = 808, RemodelTop = 100, RemodelRowHeight = 189;
    private static readonly Rect RemodelClose = new(960, 2, 62, 62);
    private enum RemodelDialog { None, Level, Coins, Shells, Confirm }
    private IReadOnlyList<CatalogItem> remodelOptions = [];
    private Tile remodelSite;
    private int remodelIndex;
    private readonly ManorListScroll remodelList = new(new(RemodelLeft, RemodelTop, Width - RemodelLeft, Height - RemodelTop));
    private bool remodelKeyboard, remodelCancel;
    private RemodelDialog remodelDialog;
    private string remodelBody = "";
    internal bool InHouseRemodel => page == Page.HouseRemodel;
    internal int FocusedRemodelId => InHouseRemodel && remodelOptions.Count != 0 ? remodelOptions[remodelIndex].Id : 0;

    private void OpenHouseRemodel(Tile site)
    {
        remodelOptions = Game.HouseRemodelOptions(site);
        if (remodelOptions.Count == 0) return;
        remodelSite = site;
        remodelIndex = 0;
        remodelList.PointerScrolled = () => remodelKeyboard = false;
        remodelList.SetContentLength(remodelOptions.Count * RemodelRowHeight);
        remodelList.SetRows(remodelOptions.Count, RemodelRowHeight, i => remodelOptions[i].Name, i =>
        {
            remodelKeyboard = false;
            SelectRemodel(i);
        });
        remodelList.ScrollTo(0);
        remodelKeyboard = remodelCancel = false;
        remodelDialog = RemodelDialog.None;
        page = Page.HouseRemodel;
        PlayFarmSound(37);
    }

    private string RemodelMessage(string key) => content.Strings("HousingMessages")[key];

    private void DrawHouseRemodel(DrawingContext g)
    {
        DrawScene(g);
        BeginManorSidePane(g, 814);
        g.DrawImage(content.Picture("FieldEdge"), 800, 0);
        remodelList.Draw(g, DrawRemodelRows);
        g.DrawImage(content.Picture("FieldHeader"), 814, 0);
        var title = content.Picture("HousingRebuild");
        int titleW = (int)MathF.Round(title.Width * .8f), titleH = (int)MathF.Round(title.Height * .8f);
        g.DrawImage(title, 891 - titleW / 2, 41 - titleH / 2, titleW, titleH);
        g.DrawImage(content.Picture("FieldClose"), RemodelClose.X, RemodelClose.Y, RemodelClose.Width, RemodelClose.Height);
        g.PopState();
        if (remodelDialog == RemodelDialog.None) return;
        g.DrawImage(content.Picture("TravelMessage"), 309, 240);
        hud.Wrap(g, remodelBody, new(379, 285, 286, 110), 20, new(255, 255, 204));
        Rect yes = remodelDialog == RemodelDialog.Level ? DepartureOk : DepartureYes;
        g.DrawImage(content.Picture("TravelConfirm"), yes.X, yes.Y);
        if (remodelDialog != RemodelDialog.Level) g.DrawImage(content.Picture("TravelCancel"), DepartureNo.X, DepartureNo.Y);
        if (remodelKeyboard) DrawArcadeFocus(g, remodelCancel ? DepartureNo : yes);
    }

    private void DrawRemodelRows(DrawingContext g)
    {
        float offset = remodelList.Offset;
        int grade = Game.GetUpgradeLevel(remodelSite);
        for (int i = (int)(offset / RemodelRowHeight); i < remodelOptions.Count; i++)
        {
            int top = RemodelTop + i * RemodelRowHeight;
            if (top - offset >= Height) break;
            int bottom = top + RemodelRowHeight;
            CatalogItem design = remodelOptions[i];
            HouseRemodelOffer offer = Game.GetHouseRemodelOffer(remodelSite, design.Id);
            FieldArt(g, "Item", 919, bottom - 90);
            if (content.Catalog.Structure(design.Id, grade) is {} sprite)
            {
                float scale = Math.Min(1f, 130f / Math.Max(sprite.Source.Width, sprite.Source.Height));
                int w = (int)MathF.Round(sprite.Source.Width * scale), h = (int)MathF.Round(sprite.Source.Height * scale);
                sprite.Draw(g, content, new(919 - w / 2, bottom - 82 - h / 2, w, h));
            }
            var coin = content.Picture(offer.UsesShells ? "FieldShell" : "FieldGold");
            g.DrawImage(coin, 856, bottom - 155 - coin.Height / 2);
            hud.Text(g, offer.Price.ToString(), 856 + coin.Width + 10, bottom - 155 - hud.LineHeight(16) / 2, 16, new(102, 0, 0));
            string locked = offer.Lock switch
            {
                HouseRemodelLock.Level => FieldString("REQUIRES_LEVEL").Replace("%d", offer.RequiredLevel.ToString()),
                HouseRemodelLock.Coins => FieldString("NO_GOLD_TITLE"),
                HouseRemodelLock.Shells => FieldString("NO_VIPGOLD_TITLE"),
                _ => ""
            };
            if (locked.Length > 0)
            {
                FieldArt(g, "Locked", 919, bottom - 90);
                const int size = IpadUi.UiFontSize - 2;
                hud.Text(g, locked, 919 - hud.TextWidth(locked, size) / 2, bottom - 90 - hud.LineHeight(size) / 2,
                    size, new(153, 51, 0));
            }
            if (remodelKeyboard && i == remodelIndex && remodelDialog == RemodelDialog.None)
                DrawArcadeFocus(g, new(839, bottom - 175, 160, 170));
        }
    }

    private void SelectRemodel(int index)
    {
        remodelIndex = index;
        CatalogItem design = remodelOptions[index];
        HouseRemodelOffer offer = Game.GetHouseRemodelOffer(remodelSite, design.Id);
        remodelCancel = false;
        (remodelDialog, remodelBody) = offer.Lock switch
        {
            HouseRemodelLock.Level => (RemodelDialog.Level, FieldString("REQUIRES_LEVEL_CROP").Replace("%d", offer.RequiredLevel.ToString())),
            HouseRemodelLock.Coins => (RemodelDialog.Coins, RemodelMessage("NO_GOLD_CONTENT")),
            HouseRemodelLock.Shells => (RemodelDialog.Shells, RemodelMessage("NO_VIPGOLD_CONTENT")),
            HouseRemodelLock.None when offer.UsesShells => (RemodelDialog.Confirm,
                RemodelMessage("USE_VIPGOLD_BUY").Replace("%d", offer.Price.ToString()).Replace("%@", design.Name)),
            HouseRemodelLock.None when offer.LeavesPremiumDesign => (RemodelDialog.Confirm, RemodelMessage("VIP_TO_COMMON_HOUSE_TIP")),
            _ => (RemodelDialog.None, "")
        };
        if (offer.Lock == HouseRemodelLock.None && remodelDialog == RemodelDialog.None) SubmitRemodel();
    }

    private void SubmitRemodel()
    {
        int id = remodelOptions[remodelIndex].Id;
        if (!Game.RemodelHouse(remodelSite, id, CurrentTime)) return;
        page = Page.Manor;
        SaveProgress();
    }

    private void OnHouseRemodeled(Tile site, HouseRemodelOffer offer, int experience)
    {
        var origin = PropertyRewardOrigin(site);
        if (offer.Price > 0)
            farmAmounts.Add((origin - new Vector2(0, 1.2f * IpadUi.FontHeight), -offer.Price,
                offer.UsesShells ? "FieldShell" : "FieldGold", animationTime));
        farmAmounts.Add((origin, experience, "FieldXp", animationTime));
        if (!offer.UsesShells) PlayFarmSound(36);
    }

    private void AnswerRemodel(bool accepted)
    {
        RemodelDialog which = remodelDialog;
        remodelDialog = RemodelDialog.None;
        if (!accepted) return;
        if (which == RemodelDialog.Confirm) SubmitRemodel();
        if (which == RemodelDialog.Coins) OpenBeanExchange();
        if (which == RemodelDialog.Shells) OpenLevelGifts();
    }

    private void CloseRemodel()
    {
        page = Page.Manor;
        PlayFarmSound(38);
    }

    private void KeyHouseRemodel(KeyCode key)
    {
        remodelKeyboard = true;
        if (remodelDialog != RemodelDialog.None)
        {
            if (key is KeyCode.Escape or KeyCode.Back) AnswerRemodel(false);
            else if (key is KeyCode.Left or KeyCode.Right or KeyCode.Tab)
                remodelCancel = remodelDialog != RemodelDialog.Level && (key == KeyCode.Tab ? !remodelCancel : key == KeyCode.Right);
            else if (key is KeyCode.Return or KeyCode.Space) AnswerRemodel(!remodelCancel);
            return;
        }
        if (key is KeyCode.Escape or KeyCode.Back) { CloseRemodel(); return; }
        if (key is KeyCode.Up or KeyCode.Down)
        {
            remodelIndex = Math.Clamp(remodelIndex + (key == KeyCode.Down ? 1 : -1), 0, remodelOptions.Count - 1);
            int top = remodelIndex * RemodelRowHeight;
            remodelList.Reveal(top, top + RemodelRowHeight);
        }
        if (key is KeyCode.Return or KeyCode.Space) SelectRemodel(remodelIndex);
    }

}
