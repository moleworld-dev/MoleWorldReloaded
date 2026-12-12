using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.UI.Core;
using WindEngine.UI.Input;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private enum ManagementModal { None, Field, Remodel, CandyGift, StockNotice, Photo }
    private bool managementMousePressed;
    private int? managementTouchPressed;

    private bool IsManagementPage => page switch
    {
        Page.FieldSeeds or Page.FieldInfo or Page.HouseRemodel or Page.Coupons or Page.MusicHall or
            Page.Studio or Page.Candy or Page.Camera => true,
        Page.BuildingInfo => petHomeOpen || buildingReclaimOpen,
        Page.Manor => stockOpen,
        _ => false
    };

    private ManagementModal ActiveManagementModal => page switch
    {
        Page.FieldSeeds or Page.FieldInfo when fieldDialog is not (FieldDialog.None or FieldDialog.BuyBatch) => ManagementModal.Field,
        Page.HouseRemodel when remodelDialog != RemodelDialog.None => ManagementModal.Remodel,
        Page.Candy when candyGiftNotice => ManagementModal.CandyGift,
        Page.Manor when stockOpen && stockNoWorker => ManagementModal.StockNotice,
        Page.Camera when cameraResult != null => ManagementModal.Photo,
        _ => ManagementModal.None
    };

    private (Page Page, int Variant, FieldDialog Field, ManagementModal Modal) ManagementControlState => (page, page switch
    {
        Page.FieldInfo => fieldPlant,
        Page.HouseRemodel => (int)remodelDialog,
        Page.BuildingInfo => petHomeOpen ? 1 : 0,
        Page.Studio => studio.HasGiftControl(Game) ? 1 : 0,
        Page.Candy => pendingSweet != 0 ? 1 : 0,
        Page.Coupons => couponInfo != 0 ? 1 : 0,
        Page.Camera => cameraShutterTime.HasValue ? 2 : cameraFramesOpen ? 1 : 0,
        _ => 0
    }, ChoosingSeed || ReadingCrop ? fieldDialog : FieldDialog.None, ActiveManagementModal);

    private ResidentMessageBox? ManagementPrompt => page switch
    {
        Page.FieldSeeds when fieldDialog == FieldDialog.BuyBatch => batchConfirmation,
        Page.MusicHall => recordDialog,
        Page.Coupons => couponDialog,
        Page.Studio => studio.Prompt,
        Page.Camera => cameraNotice ?? cameraResult?.Prompt,
        _ => null
    };

    private void AnswerManagementPrompt(bool accepted)
    {
        switch (page)
        {
            case Page.FieldSeeds: ConfirmField(accepted); break;
            case Page.MusicHall: SettleRecordDialog(accepted); break;
            case Page.Coupons: DismissCouponDialog(); break;
            case Page.Studio: studio.AnswerDialog(accepted, Game); break;
            case Page.Camera:
                if (cameraNotice != null) cameraNotice = null;
                else cameraResult?.DismissNotice();
                break;
        }
    }

    private void BuildManagementControls()
    {
        void Add(Rect area, string name, Action action) => AddManagementButton(dialogButtons, area, name, action);
        void AddPane(Rect area, string name, Action action) => Add(AtManorSidePane(area), name, action);
        void Dismiss(Action action, int edge, Rect close)
        {
            Add(SidePaneBackdrop(edge), "返回庄园", action);
            AddPane(close, "关闭", action);
        }

        switch (page)
        {
            case Page.FieldSeeds: Dismiss(CloseFieldSeeds, FieldLeft, FieldClose); break;
            case Page.FieldInfo:
                Dismiss(() => page = Page.Manor, FieldLeft, FieldClose);
                if (ManorCatalog.Default.FindItem(fieldPlant) is {} seed)
                {
                    if (seed.Field("destroyable") != 0) AddPane(new(696, 323, 62, 62), "铲除", () => ActOnGrowingCrop(true));
                    if (FieldCost(seed) > 0) AddPane(new(710, 627, 132, 104), "加速", () => ActOnGrowingCrop(false));
                }
                break;
            case Page.HouseRemodel: Dismiss(CloseRemodel, 800, RemodelClose); break;
            case Page.MusicHall:
                var close = content.Picture("FieldClose");
                Dismiss(CloseMusicHall, 800, new((int)MathF.Ceiling(1022 - close.Width * .9f), 0,
                    (int)MathF.Floor(close.Width * .9f) + 2, (int)MathF.Floor(2 + close.Height * .9f) + 1));
                break;
            case Page.BuildingInfo when petHomeOpen: Dismiss(ClosePetHome, FieldLeft, FieldClose); break;
            case Page.BuildingInfo:
                Add(new(950, 447, 69, 69), "关闭", CloseBuildingReclaim);
                Add(new(480, 454, 132, 52), "出售", SubmitReclaim);
                Add(new(340, 461, 118, 46), "全选", SelectAllReclaim);
                break;
            case Page.Manor: Dismiss(CloseStock, FieldLeft, FieldClose); break;
            case Page.Studio: studio.AddControls(Game, Add, () => FinishStudio(Bouquet.StudioAction.Close)); break;
            case Page.Candy when pendingSweet == 0:
                Add(KitchenControlBounds(CloseCandy), "关闭", () => ActivateCandy(CloseCandy));
                Add(KitchenControlBounds(CancelCandy), "清空", () => ActivateCandy(CancelCandy));
                Add(KitchenControlBounds(ComposeCandy), "制作", () => ActivateCandy(ComposeCandy));
                break;
            case Page.Coupons:
                if (couponInfo != 0)
                {
                    Add(new(0, 0, Width, 140), "关闭说明", () => couponInfo = 0);
                    Add(new(0, 210, Width, 12), "关闭说明", () => couponInfo = 0);
                    Add(new(0, CouponTable.Y, CouponTable.X, CouponTable.Height), "关闭说明", () => couponInfo = 0);
                    int right = CouponTable.X + CouponTable.Width;
                    Add(new(right, CouponTable.Y, Width - right, CouponTable.Height), "关闭说明", () => couponInfo = 0);
                }
                Add(new(932, 0, 92, 93), "关闭", CloseCouponCenter);
                Add(new(51, 140, 219, 70), "兑换", () => SwitchCouponTab(true));
                Add(new(311, 140, 219, 70), "图鉴", () => SwitchCouponTab(false));
                break;
            case Page.Camera when cameraShutterTime == null && cameraResult == null:
                if (cameraFramesOpen)
                {
                    var view = CameraViewport;
                    Add(new(view.X, view.Y, view.Width, FramePanelTop - view.Y), "关闭相框栏", () => cameraFramesOpen = false);
                }
                else
                {
                    Add(CameraFramesButton, "相框", OpenCameraFrames);
                    Add(CameraBackButton, "返回", () => page = cameraOrigin);
                    Add(CameraShutterButton, "拍照", TripCameraShutter);
                }
                break;
        }
    }

    private Action BuildManagementModal(UiNode dialog)
    {
        void Add(Rect bounds, string name, Action action) => AddManagementButton(dialog, bounds, name, action);
        switch (ActiveManagementModal)
        {
            case ManagementModal.Field:
                if (fieldDialog == FieldDialog.Locked) Add(DepartureOk, "确定", () => ConfirmField(false));
                else
                {
                    Add(DepartureYes, "确定", () => ConfirmField(true));
                    Add(DepartureNo, "取消", () => ConfirmField(false));
                }
                return () => ConfirmField(false);
            case ManagementModal.Remodel:
                if (remodelDialog == RemodelDialog.Level) Add(DepartureOk, "确定", () => AnswerRemodel(true));
                else
                {
                    Add(DepartureYes, "确定", () => AnswerRemodel(true));
                    Add(DepartureNo, "取消", () => AnswerRemodel(false));
                }
                return () => AnswerRemodel(false);
            case ManagementModal.CandyGift:
                Add(CandyGiftOk, "领取", DismissCandyGift);
                return DismissCandyGift;
            case ManagementModal.StockNotice:
                Add(new(459, 438, 111, 62), "确定", CloseStockNotice);
                return CloseStockNotice;
            case ManagementModal.Photo:
                cameraResult!.AddControls(dialog, (bounds, name, action) =>
                    AddDialogButton(dialog, bounds, name, action, pointerPressed: CaptureManagementPointer), CloseCameraResult);
                return CloseCameraResult;
            default: throw new InvalidOperationException("No management modal is active.");
        }
    }

    private void AddManagementButton(UiNode parent, Rect bounds, string name, Action action) =>
        AddDialogButton(parent, bounds, name, action, focusable: false, pointerPressed: CaptureManagementPointer);

    private void CaptureManagementPointer(UiPointerEvent pointer)
    {
        if (pointer.Kind == UiPointerKind.Touch) managementTouchPressed = pointer.PointerId;
        else managementMousePressed = true;
    }

    private void ResetManagementPointer()
    {
        managementTouchPressed = null;
        managementMousePressed = false;
    }

    private bool ConsumeManagementPointer(InputEvent e)
    {
        switch (e.Kind)
        {
            case InputEventKind.CancelMouse:
                managementMousePressed = false;
                return false;
            case InputEventKind.Mouse when managementMousePressed:
                if (e.MouseState.LeftButton == InputButtonState.Released) managementMousePressed = false;
                return true;
            case InputEventKind.Touch when managementTouchPressed == e.TouchState.Id:
                if (e.TouchState.State is InputTouchState.Released or InputTouchState.Invalid) managementTouchPressed = null;
                return true;
            default: return false;
        }
    }
}
