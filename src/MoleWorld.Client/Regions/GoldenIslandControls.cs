using MoleWorld.Client.Residents;
using WindEngine;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private enum PointerSurface { None, Map, Store, Warehouse, Dispatch, Cafe, Ship, Online, Apartment, Restaurant, Shop, Edit, Ledger, Daily, Medals, ShellTree, DecorConstruction, WashRoom }

    private PointerSurface Surface
    {
        get
        {
            if (IsReadingStory) return PointerSurface.None;
            if (InIslandStore) return PointerSurface.Store;
            if (InShellTreeWindow || InShellTreeNotice) return PointerSurface.ShellTree;
            if (InDecorConstruction) return PointerSurface.DecorConstruction;
            if (InWashRoomBuilding) return PointerSurface.WashRoom;
            if (InCafe) return PointerSurface.Cafe;
            if (InIslandWarehouse) return PointerSurface.Warehouse;
            if (InBranQuest) return PointerSurface.Dispatch;
            if (editMode) return PointerSurface.Edit;
            if (InShipWindow) return PointerSurface.Ship;
            if (InOnlineRewards) return PointerSurface.Online;
            if (InRestaurant) return PointerSurface.Restaurant;
            if (InApartment) return PointerSurface.Apartment;
            if (openShop != null) return PointerSurface.Shop;
            if (InMedalBook) return PointerSurface.Medals;
            if (dailyOpen) return PointerSurface.Daily;
            if (ledgerOpen) return PointerSurface.Ledger;
            return ShowingMap ? PointerSurface.Map : PointerSurface.None;
        }
    }

    internal bool HasPointerControls => Surface != PointerSurface.None;

    internal object PointerControlState => (Viewport, SurfaceControlState);

    private object? SurfaceControlState => Surface switch
    {
        PointerSurface.Map => (PointerSurface.Map, boardFolded, CanShowMedals, IsPlacingOnIsland,
            controlsViewport, menuMotion.BoardOffset, BottomButtonY, FreeShellSign.Y),
        PointerSurface.Store => (PointerSurface.Store, storeGroup, storeMessage, SelectedIslandShell?.ActionLabel, controlsViewport),
        PointerSurface.Warehouse => (PointerSurface.Warehouse, warehousePage),
        PointerSurface.Dispatch => (PointerSurface.Dispatch, branQuest, workPrompt, OfferingDispatch, game.State.DispatchQuest, game.BranAccepted, game.ReadyBranQuest),
        PointerSurface.Cafe => (PointerSurface.Cafe, cafeWindow, cafeNotice, cafeCards),
        PointerSurface.Ship => (PointerSurface.Ship, dockWindow, shipDialog, game.State.ShipReady, game.State.RepairReady != 0, cargoCards),
        PointerSurface.Online => (PointerSurface.Online, onlineNotice, onlineCards, game.State.OnlineReward),
        PointerSurface.Apartment => (PointerSurface.Apartment, apartmentDialog, game.State.Hiring > 0),
        PointerSurface.Restaurant => (PointerSurface.Restaurant, houseDialog, HouseCanUpgrade, game.State.HouseUpgradeReady > Now()),
        PointerSurface.Shop => (PointerSurface.Shop, openShop, shopPrompt, shopProducts, openShop!.SaleReady > 0, openShop.ConstructionReady > 0),
        PointerSurface.Edit => (PointerSurface.Edit, editNotice, editImage, editSite, editFlip, camera, EditToolCount),
        PointerSurface.Ledger => LedgerControlState,
        PointerSurface.Daily => (PointerSurface.Daily, game.State.DailyDay, dailyRequest, game.CurrentDaily?.Id,
            game.State.DailyAccepted, DailyReady),
        PointerSurface.Medals => PointerSurface.Medals,
        PointerSurface.ShellTree => (PointerSurface.ShellTree, shellTreeNotice, treeExpiryNotice, TreeCollectible),
        PointerSurface.DecorConstruction => (PointerSurface.DecorConstruction, inspectedConstruction, constructionPrompt),
        PointerSurface.WashRoom => (PointerSurface.WashRoom, washRoomPrompt, game.WashRoomRemaining(Now()) == 0),
        _ => null
    };

    internal void AddPointerControls(Action<Rect, string, Action> add)
    {
        switch (Surface)
        {
            case PointerSurface.Map: AddMapControls(add); break;
            case PointerSurface.Store: AddStoreControls(add); break;
            case PointerSurface.Warehouse: AddWarehouseControls(add); break;
            case PointerSurface.Dispatch: AddDispatchControls(add); break;
            case PointerSurface.Cafe: AddCafeControls(add); break;
            case PointerSurface.Ship: AddShipControls(add); break;
            case PointerSurface.Online: AddOnlineControls(add); break;
            case PointerSurface.Apartment: AddApartmentControls(add); break;
            case PointerSurface.Restaurant: AddRestaurantControls(add); break;
            case PointerSurface.Shop: AddShopControls(add); break;
            case PointerSurface.Edit: AddEditControls(add); break;
            case PointerSurface.Ledger: AddLedgerControls(add); break;
            case PointerSurface.Daily: AddDailyControls(add); break;
            case PointerSurface.Medals: add(Achievements.AchievementsView.CloseButton, "关闭成就", CloseMedals); break;
            case PointerSurface.ShellTree: AddShellTreeControls(add); break;
            case PointerSurface.DecorConstruction: AddDecorConstructionControls(add); break;
            case PointerSurface.WashRoom: AddWashRoomControls(add); break;
        }
    }

    private static bool AddPromptControls(ResidentMessageBox? prompt, Action<bool?> answer, Action<Rect, string, Action> add)
    {
        if (prompt == null) return false;
        add(prompt.ConfirmBounds, "确定", () => answer(true));
        if (!prompt.IsNotice) add(prompt.CancelBounds, "取消", () => answer(false));
        return true;
    }

    private Action<Rect, string, Action> AddSidePanelControls(Action<Rect, string, Action> add, int panelLeft,
        string closeLabel, Action close)
    {
        int offset = SidePanelOffset;
        add(new(Viewport.X, Viewport.Y, panelLeft + offset - Viewport.X, Viewport.Height), closeLabel, close);
        return (bounds, label, action) =>
        {
            bounds.X += offset;
            add(bounds, label, action);
        };
    }

    private bool IsPlacingOnIsland => game.Planting || game.PendingBuild != null || game.PendingDecor != null;

    private void AddMapControls(Action<Rect, string, Action> add)
    {
        if (!boardFolded)
        {
            add(AtTopLeft(ManorHud.UserBoardBounds), "岛屿资料", () => { });
            add(AtTopLeft(Locate), "定位摩尔", LocateResident);
        }
        add(AtTopLeft(ManorHud.UserBoardHandle(boardFolded)), boardFolded ? "展开岛屿资料" : "收起岛屿资料", () =>
        {
            if (IsPlacingOnIsland) return;
            boardFolded = !boardFolded;
            playUi(boardFolded ? 56 : 32);
            playUi(37);
        });
        if (CanShowMedals) add(MedalRibbon, "岛屿成就", () => OpenMedals());
        if (!IsPlacingOnIsland && RequestFreeShells != null)
            add(FreeShellSign, "免费贝壳", OpenIslandFreeShells);
        if (!IsPlacingOnIsland) add(OnlineGiftButton, "在线奖励", OpenOnlineRewards);
        if (!IsPlacingOnIsland) add(IslandFriends, "好友", () => wantsExit = openFriendsOnExit = true);
        add(LedgerButton, IsPlacingOnIsland ? "结束摆放" : "建造", () =>
        {
            if (IsPlacingOnIsland) ToggleIslandPlanting();
            else { playUi(33); OpenIslandStore(); }
        });
    }
}
