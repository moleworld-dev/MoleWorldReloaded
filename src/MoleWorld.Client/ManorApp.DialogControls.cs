using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Residents;
using MoleWorld.Client.Tasks;
using WindEngine;
using WindEngine.UI.Containers;
using WindEngine.UI.Controls;
using WindEngine.UI.Core;
using WindEngine.UI.Input;
using WindEngine.UI.Layout;
using WindEngine.UI.Overlays;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private enum ControlPage { None, Title, Campaign, MainQuest, DispatchQuest, RecallQuest, FreeShells, QuestBook, Activities, Service, Travel, Caribbean, Games, Building, Construction, CandyResident, StoryArchive, ArcadeRoom, WaterTower, Profile, Residents, Visits, Island, Management, Painting, WashRoom, Divine, Vip, Oscar, PutiHelp, LeleGift, LevelUp }

    private sealed class ArtControl : UiButtonNode
    {
        internal bool DrawFocus { get; init; }
        internal bool TitleFocus { get; init; }
        internal required Func<UiPointerEvent, bool> OwnsPointer { get; init; }
        internal Action<UiPointerEvent>? PointerPressed { get; init; }

        protected override bool OnPointerEvent(UiInputRouter router, UiPointerEvent e)
        {
            if (e.Button == UiPointerButton.Secondary || !OwnsPointer(e)) return false;
            if (e.Phase == UiPointerPhase.Down) PointerPressed?.Invoke(e);
            // Captured releases bypass hit testing. UiButtonNode checks only the bounding box on Up.
            if (e.Phase == UiPointerPhase.Up && ClipMask != null && HitTest(e.Position) == null)
                e = e with { Phase = UiPointerPhase.Cancel };
            return base.OnPointerEvent(router, e);
        }

        protected override void DrawSelf(DrawingContext g)
        {
            if ((!DrawFocus && !TitleFocus) || !IsFocusVisible) return;
            Rect ring = GetAbsoluteBounds().ToRect();
            if (TitleFocus) DrawTitleFocus(g, ring);
            else
            {
                g.Color = ManorHud.Cream;
                g.DrawRect(ring.X - 2, ring.Y - 2, ring.Width + 4, ring.Height + 4);
            }
        }
    }

    private sealed class TitleToggle(Func<UiPointerEvent, bool> ownsPointer) : UiToggleNode
    {
        protected override bool OnPointerEvent(UiInputRouter router, UiPointerEvent pointer) =>
            pointer.Button != UiPointerButton.Secondary && ownsPointer(pointer) && base.OnPointerEvent(router, pointer);

        protected override void DrawSelf(DrawingContext g)
        {
            if (IsFocusVisible) DrawTitleFocus(g, GetAbsoluteBounds().ToRect());
        }
    }

    private static void DrawTitleFocus(DrawingContext g, Rect ring)
    {
        g.Color = Color.White;
        g.DrawRect(ring.X + 1, ring.Y + 1, ring.Width - 2, ring.Height - 2);
    }

    private sealed class PromptLayer : UiModalLayerNode
    {
        internal Action? Cancel;

        protected override bool OnCommand(UiInputRouter router, UiCommand command)
        {
            if (HasModal && command is UiCommand.Back or UiCommand.Cancel)
            {
                Cancel?.Invoke();
                return true;
            }
            return base.OnCommand(router, command);
        }
    }

    private readonly UiPanelNode dialogButtons = new() { Layout = UiLayoutSpec.Fill() };
    private readonly PromptLayer promptLayer = new() { DrawScrim = false, DismissOnBack = false, DismissOnCancel = false };
    private UiRootHandle? dialogControls;
    private Rect dialogViewport = DesignViewport;
    private Rect dialogSafeViewport = DesignViewport;
    private ControlPage shownControls;
    private int shownVariant = -1;
    private object? shownBookState;
    private ResidentMessageBox? shownPrompt;
    private Action? queuedDialogAction;
    private long? dialogTouchId;

    private ControlPage CurrentControls => page switch
    {
        Page.Title => ControlPage.Title,
        Page.FreeShells => ControlPage.FreeShells,
        Page.Menu => ControlPage.Service,
        Page.Travel => ControlPage.Travel,
        Page.Painting => ControlPage.Painting,
        Page.WashRoom => ControlPage.WashRoom,
        Page.Caribbean => ControlPage.Caribbean,
        Page.Divine => ControlPage.Divine,
        Page.Story => ControlPage.StoryArchive,
        Page.Games => ControlPage.Games,
        Page.ArcadeRoom => ControlPage.ArcadeRoom,
        Page.WaterTower => ControlPage.WaterTower,
        Page.Vip => ControlPage.Vip,
        Page.Oscar => ControlPage.Oscar,
        Page.PutiHelp => ControlPage.PutiHelp,
        Page.LeleGift => ControlPage.LeleGift,
        Page.LevelUp => ControlPage.LevelUp,
        Page.BuildingInfo when !petHomeOpen && !buildingReclaimOpen => ControlPage.Building,
        Page.ConstructionInfo => ControlPage.Construction,
        Page.CandyResidentInfo => ControlPage.CandyResident,
        Page.Profile when nicknameEditor == null => ControlPage.Profile,
        Page.Residents when workRecall?.IsOpen != true => ControlPage.Residents,
        Page.Visits when visits.HasMenuControls => ControlPage.Visits,
        Page.Campaign => ControlPage.Campaign,
        Page.Tasks when questBook?.ShowingMainQuest == true && !questBook.RecallPromptOpen =>
            questBook.OffersDispatch(Game) ? ControlPage.DispatchQuest :
            Game.QuoteWorkRecall(CurrentTime) != null ? ControlPage.RecallQuest : ControlPage.MainQuest,
        Page.Tasks when questBook?.ShowingMainQuest == false => ControlPage.QuestBook,
        Page.ActivityCenter => ControlPage.Activities,
        Page.Island when island?.HasPointerControls == true => ControlPage.Island,
        _ when IsManagementPage => ControlPage.Management,
        _ => ControlPage.None
    };

    private ResidentMessageBox? CurrentPrompt => upgradeDialog ?? (page switch
    {
        Page.Vip => vipDialog,
        Page.ArcadeRoom => arcadePrompt,
        Page.Divine => divinePrompt,
        Page.Manor => manorNotice,
        Page.Tasks => workRecall?.Prompt ?? questBook?.Prompt,
        Page.Residents => workRecall?.Prompt,
        Page.ActivityCenter => activityCenter?.Prompt,
        Page.ConstructionInfo => constructionPrompt,
        Page.WaterTower => towerDialog,
        _ => ManagementPrompt
    });

    private void AttachDialogControls()
    {
        var panel = new UiPanelNode();
        panel.AddChild(dialogButtons);
        panel.AddChild(promptLayer);
        var root = new UiRoot(panel) { AutoUpdateViewportFromScreen = false, UpdateWithManager = true };
        root.BindHost(null, () => shownControls != ControlPage.None || shownPrompt != null, null,
            () => shownControls != ControlPage.Visits || visits.UsesLegacyPointer || dialogTouchId == null);
        dialogControls = UI.AddRoot(root);
        SynchronizeDialogControls();
    }

    private ArtControl AddDialogButton(UiNode parent, Rect area, string name, Action action, bool focusable = true,
        bool drawFocus = false, bool titleFocus = false, Action<UiPointerEvent>? pointerPressed = null)
    {
        var button = new ArtControl
        {
            Layout = DialogLayout(area),
            AccessibleName = content.Text(name),
            Focusable = focusable,
            DrawFocus = drawFocus,
            TitleFocus = titleFocus,
            OwnsPointer = OwnsDialogPointer,
            PointerPressed = pointerPressed,
            Activated = _ => queuedDialogAction = action
        };
        parent.AddChild(button);
        return button;
    }

    private UiLayoutSpec DialogLayout(Rect area) =>
        UiLayoutSpec.Absolute(area.X - dialogViewport.X, area.Y - dialogViewport.Y, area.Width, area.Height);

    private bool? TitleToggleState(ManorTitle.Control control) => control switch
    {
        ManorTitle.Control.Music => !MusicMuted,
        ManorTitle.Control.Sound => !SoundMuted,
        ManorTitle.Control.Night => options.HasFlag(ManorOptions.Night),
        ManorTitle.Control.Wither => CropWitherNotificationsEnabled,
        ManorTitle.Control.Mature => CropMatureNotificationsEnabled,
        ManorTitle.Control.Dispatch => DispatchReturnNotificationsEnabled,
        _ => null
    };

    private void BuildTitleControls()
    {
        if (title.ActiveHandbook == null)
            dialogControls!.Root.RootNode.GamepadCommandRequested = (_, command) =>
            {
                if (command is GamepadCommand.Back or GamepadCommand.Pause)
                    queuedDialogAction = () => ApplyTitleAction(title.Key(KeyCode.Escape));
                else if (!title.UsesNativeNavigation && command is GamepadCommand.MoveLeft or GamepadCommand.MoveRight
                    or GamepadCommand.MoveUp or GamepadCommand.MoveDown or GamepadCommand.SecondaryAction)
                    queuedDialogAction = () => ApplyTitleAction(title.Activate(ManorTitle.Control.Corner));
                else return false;
                return true;
            };

        var order = title.NavigationOrder;
        var controls = new Dictionary<ManorTitle.Control, UiNode>();
        var toggles = new List<(ManorTitle.Control Control, UiToggleNode Node)>();
        foreach (var (bounds, label, action) in title.PointerButtons())
        {
            bool focusable = order.Contains(action) && !controls.ContainsKey(action);
            UiNode control;
            if (TitleToggleState(action) is bool isChecked)
            {
                var toggle = new TitleToggle(OwnsDialogPointer)
                {
                    Layout = DialogLayout(bounds), AccessibleName = content.Text(label), Focusable = focusable,
                    CheckedChanged = (_, enabled) => queuedDialogAction = () =>
                    {
                        ApplyTitleAction(title.Activate(action), enabled);
                        foreach (var (setting, node) in toggles) node.SetChecked(TitleToggleState(setting) == true, notify: false);
                    }
                };
                toggle.SetChecked(isChecked, notify: false);
                toggles.Add((action, toggle));
                dialogButtons.AddChild(toggle);
                control = toggle;
            }
            else
            {
                control = AddDialogButton(dialogButtons, bounds, label, () => ApplyTitleAction(title.Activate(action)),
                    focusable, titleFocus: focusable && title.UsesNativeNavigation);
                control.ClipMask = title.ControlMask(action, bounds);
            }
            if (focusable) controls.Add(action, control);
        }
        if (controls.Count == 0) return;

        dialogButtons.Navigation.DefaultFocus = controls.GetValueOrDefault(title.PreferredControl, controls[order[0]]);
        for (int i = 0; i < order.Count; i++)
        {
            var navigation = controls[order[i]].Navigation;
            navigation.TabIndex = i;
            navigation.Left = navigation.Up = controls[order[(i + order.Count - 1) % order.Count]];
            navigation.Right = navigation.Down = controls[order[(i + 1) % order.Count]];
        }
        if (title.NavigationRows is not { } rows) return;
        for (int i = 0; i < rows.Length; ++i)
        {
            var group = new UiNavigationGroup();
            var row = rows[i];
            for (int j = 0; j < row.Length; ++j)
            {
                var navigation = controls[row[j]].Navigation;
                navigation.Group = group;
                navigation.Left = controls[row[(j + row.Length - 1) % row.Length]];
                navigation.Right = controls[row[(j + 1) % row.Length]];
                navigation.Up = controls[rows[(i + rows.Length - 1) % rows.Length][0]];
                navigation.Down = controls[rows[(i + 1) % rows.Length][0]];
            }
        }
    }

    private void AddSidePaneDismiss(Action outside, Action close)
    {
        AddDialogButton(dialogButtons, SidePaneBackdrop(FieldLeft), "返回庄园", outside, focusable: false);
        AddDialogButton(dialogButtons, AtManorSidePane(FieldClose), "关闭", close, focusable: false);
    }

    private Rect SidePaneBackdrop(int edge) => new(MapViewport.X, MapViewport.Y,
        edge + ManorSidePaneOffset - MapViewport.X, MapViewport.Height);

    private void SynchronizeDialogControls()
    {
        if (dialogControls == null) return;
        var controls = CurrentControls;
        int variant = controls switch
        {
            ControlPage.Title => title.PointerPage,
            ControlPage.Service => helpSection,
            ControlPage.StoryArchive => journalView!.ContentsPage,
            ControlPage.Travel => (int)travelScreen * 2 + (Game.Level >= 18 ? 1 : 0),
            ControlPage.Painting => painting!.Editing ? 1 : 0,
            ControlPage.WashRoom => washRoom!.ControlState,
            ControlPage.Caribbean => CaribbeanControlsVariant,
            ControlPage.Divine => DivineControlsVariant,
            ControlPage.Games => menuGame / 4,
            ControlPage.ArcadeRoom => ArcadeControlsVariant,
            ControlPage.WaterTower => (int)towerPage,
            ControlPage.Vip => VipControlsVariant,
            ControlPage.Building when buildingInfoSite is {} site => Game.GetStructureId(site) * 16 + Game.GetUpgradeLevel(site),
            ControlPage.Profile => portraits.DisplayNickname.GetHashCode(StringComparison.Ordinal),
            ControlPage.Residents => residents!.ControlRevision(Game, CurrentTime),
            ControlPage.Visits => visits.ControlRevision(Game, CurrentTime),
            _ => -1
        };
        var prompt = CurrentPrompt;
        object? bookState = controls switch
        {
            ControlPage.QuestBook => questBook!.ControlState(Game),
            ControlPage.Activities => activityCenter!.ControlState(Game),
            ControlPage.Island => island!.PointerControlState,
            ControlPage.Management => ManagementControlState,
            _ => null
        };
        Rect viewport = page switch
        {
            Page.Title when title.ShowsCover => ScreenViewport,
            Page.Island => IslandViewport,
            Page.Visits => visits.Viewport,
            Page.Camera => CameraViewport,
            Page.WashRoom or Page.Divine or Page.FreeShells => ScreenViewport,
            _ => MapViewport
        };
        Rect safeViewport = SafeUiViewport(viewport);
        bool pageChanged = controls != shownControls || variant != shownVariant || !Equals(bookState, shownBookState) ||
            viewport != dialogViewport || safeViewport != dialogSafeViewport;
        if (!pageChanged && prompt == shownPrompt) return;

        var router = dialogControls.InputRouter;
        if (promptLayer.HasModal) promptLayer.PopTopModal(router);
        dialogViewport = viewport;
        dialogSafeViewport = safeViewport;
        shownPrompt = prompt;
        if (pageChanged)
        {
            shownControls = controls;
            shownVariant = variant;
            shownBookState = bookState;
            int sidePaneOffset = ManorSidePaneOffset;
            fieldList.SetInputXOffset(sidePaneOffset);
            petHomeList.SetInputXOffset(sidePaneOffset);
            recordList.SetInputXOffset(sidePaneOffset);
            remodelList.SetInputXOffset(sidePaneOffset);
            stockList.SetInputXOffset(sidePaneOffset);
            dialogButtons.ClearChildren();
            dialogButtons.Navigation.DefaultFocus = null;
            dialogButtons.CommandRequested = null;
            dialogControls.Root.RootNode.GamepadCommandRequested = null;
            switch (controls)
            {
                case ControlPage.Island:
                    island!.AddPointerControls((area, name, action) =>
                        AddDialogButton(dialogButtons, area, name, () => { action(); FinishIslandInput(); }, focusable: false));
                    break;
                case ControlPage.FreeShells: BuildFreeShellControls(); break;
                case ControlPage.Service: BuildServiceControls(); break;
                case ControlPage.StoryArchive:
                    journalView!.AddArchiveControls(content, safeViewport, (area, name, action) =>
                        AddDialogButton(dialogButtons, area, name, () => { action(); if (page == Page.Story) PlayStoryTrack(Journal.PlaybackMusic); }, focusable: false), CloseJournal);
                    break;
                case ControlPage.Travel: BuildTravelControls(); break;
                case ControlPage.Painting:
                    painting!.AddControls((area, name, action) => AddDialogButton(dialogButtons, area, name,
                        () => { action(); FinishPaintingInput(); }, focusable: false));
                    break;
                case ControlPage.WashRoom:
                    foreach (var control in washRoom!.Controls(safeViewport))
                        AddDialogButton(dialogButtons, control.Bounds, control.Label, control.Activate, focusable: false);
                    break;
                case ControlPage.Caribbean when !CaribbeanModal: BuildCaribbeanControls(dialogButtons); break;
                case ControlPage.Divine: BuildDivineControls(); break;
                case ControlPage.Management: BuildManagementControls(); break;
                case ControlPage.Games: BuildGameMenuControls(); break;
                case ControlPage.ArcadeRoom: BuildArcadeControls(); break;
                case ControlPage.WaterTower: BuildTowerControls(); break;
                case ControlPage.Vip: BuildVipControls(); break;
                case ControlPage.Building: BuildHouseControls(); break;
                case ControlPage.PutiHelp:
                    AddDialogButton(dialogButtons, Tasks.QuestDialog.Ok, "确定", ClosePutiHelp);
                    break;
                case ControlPage.Oscar:
                    AddDialogButton(dialogButtons, Tasks.QuestDialog.At(OscarReclaimButton, 122, 53), "回收", OpenOscarReclaim);
                    AddDialogButton(dialogButtons, Tasks.QuestDialog.Ok, "取消", () => page = Page.Manor);
                    break;
                case ControlPage.Construction: BuildConstructionControls(); break;
                case ControlPage.Profile: BuildProfileControls(); break;
                case ControlPage.Residents:
                    residents!.AddControls(Game, () => CurrentTime, (area, name, action) =>
                        AddDialogButton(dialogButtons, area, name, () => { if (action()) page = Page.Manor; }, focusable: false));
                    break;
                case ControlPage.Visits:
                    visits.AddControls(Game, () => CurrentTime, dialogButtons, (parent, area, name, action, focusable) =>
                        AddDialogButton(parent, area, name, () => { if (action()) CloseVisits(); }, focusable));
                    break;
                case ControlPage.CandyResident:
                    AddSidePaneDismiss(() => page = Page.Manor, CloseCandyResidentInfo);
                    break;
                case ControlPage.Title: BuildTitleControls(); break;
                case ControlPage.LeleGift:
                    AddDialogButton(dialogButtons, TutorialGiftView.ConfirmBounds, "领取礼物", ClaimHomeLeleGift);
                    break;
                case ControlPage.LevelUp:
                    AddDialogButton(dialogButtons, QuestDialog.Ok, "确定", DismissLevelUp);
                    BindDialogBack(DismissLevelUp);
                    break;
                case ControlPage.QuestBook:
                    foreach (var button in questBook!.Controls(Game, () => CurrentTime, viewport, estate == Estate.Home))
                        AddDialogButton(dialogButtons, button.Bounds, button.Label, () => ApplyQuestControl(button.Activate), focusable: false);
                    break;
                case ControlPage.Activities:
                    foreach (var button in activityCenter!.Controls(Game, () => CurrentTime, viewport))
                        AddDialogButton(dialogButtons, button.Bounds, button.Label, () => ApplyActivityControl(button.Activate), focusable: false);
                    break;
                case ControlPage.Campaign:
                    AddDialogButton(dialogButtons, viewport, "继续对话", () => CampaignInput(campaignView!.Advance()));
                    break;
                case ControlPage.MainQuest:
                    AddDialogButton(dialogButtons, QuestDialog.Ok, "确定", ConfirmQuestControl);
                    break;
                case ControlPage.RecallQuest:
                    var ok = AddDialogButton(dialogButtons, QuestDialog.Ok, "确定", ConfirmQuestControl, drawFocus: true);
                    var recall = AddDialogButton(dialogButtons, WorkRecallView.Button, "召回", () => WorkRecall.Open(Game, CurrentTime), drawFocus: true);
                    ok.Navigation.Right = ok.Navigation.Up = recall;
                    recall.Navigation.Left = recall.Navigation.Down = ok;
                    break;
                case ControlPage.DispatchQuest:
                    AddDialogButton(dialogButtons, QuestDialog.Send, "派遣", ConfirmQuestControl, drawFocus: true);
                    AddDialogButton(dialogButtons, QuestDialog.Later, "稍后", () => QuestAction(QuestBookAction.Close), drawFocus: true);
                    break;
            }
        }
        if (prompt != null)
        {
            var dialog = new UiDialogNode { Layout = UiLayoutSpec.Fill(), DragEnabled = false };
            var confirm = AddDialogButton(dialog, prompt.ConfirmBounds, "确定", () => AnswerPrompt(!prompt.IsNotice), drawFocus: true);
            if (!prompt.IsNotice)
            {
                var cancel = AddDialogButton(dialog, prompt.CancelBounds, "取消", () => AnswerPrompt(false), drawFocus: true);
                confirm.Navigation.Right = cancel;
                cancel.Navigation.Left = confirm;
            }
            promptLayer.Cancel = () => queuedDialogAction = () => AnswerPrompt(false);
            promptLayer.PushModal(router, dialog);
        }
        bool caribbeanModal = controls == ControlPage.Caribbean && CaribbeanModal;
        bool managementModal = controls == ControlPage.Management && ActiveManagementModal != ManagementModal.None;
        if (caribbeanModal && prompt == null)
        {
            var dialog = new UiDialogNode { Layout = UiLayoutSpec.Fill(), DragEnabled = false };
            BuildCaribbeanControls(dialog);
            promptLayer.Cancel = () => queuedDialogAction = BackCaribbean;
            promptLayer.PushModal(router, dialog);
        }
        if (managementModal && prompt == null)
        {
            var dialog = new UiDialogNode { Layout = UiLayoutSpec.Fill(), DragEnabled = false };
            var cancel = BuildManagementModal(dialog);
            promptLayer.Cancel = () => queuedDialogAction = cancel;
            promptLayer.PushModal(router, dialog);
        }
        dialogControls.Root.BlocksPointerInput = prompt != null || caribbeanModal || managementModal;
        dialogControls.Root.UpdateViewport(viewport.X, viewport.Y, viewport.Width, viewport.Height);
        if (prompt != null || managementModal && page == Page.Camera || controls != ControlPage.None && !UsesLegacyDialogPointer)
        {
            dialogControls.SetFocused();
            if (pageChanged || router.FocusedNode == null)
            {
                if (controls == ControlPage.Visits && !visits.UsesLegacyPointer) router.SetFocus(null);
                else if (controls is ControlPage.Title or ControlPage.Profile or ControlPage.FreeShells or ControlPage.Games && prompt == null) router.FocusDefault(dialogButtons);
                else dialogControls.FocusDefault();
            }
        }
        else dialogControls.ClearFocused();
    }

    private void BindDialogBack(Action action) => dialogButtons.CommandRequested = (_, command) =>
    {
        if (command is not (UiCommand.Back or UiCommand.Cancel)) return false;
        queuedDialogAction = action;
        return true;
    };

    private void AnswerPrompt(bool accepted)
    {
        if (shownPrompt == null || shownPrompt != CurrentPrompt) return;
        if (upgradeDialog != null) AnswerBuildingUpgrade(accepted);
        else if (page == Page.Vip) AnswerVip(accepted);
        else if (page == Page.ArcadeRoom) AnswerArcadeReset(accepted);
        else if (page == Page.Divine) AnswerDivinePrompt(accepted);
        else if (page == Page.ConstructionInfo) AnswerConstruction(accepted);
        else if (page == Page.WaterTower) AnswerTowerDialog(accepted);
        else if (page == Page.ActivityCenter)
            ApplyActivityControl(() => activityCenter!.AnswerPrompt(accepted, Game, CurrentTime));
        else if (page == Page.Tasks && questBook?.Prompt == shownPrompt)
            ApplyQuestControl(() => questBook.AnswerPrompt(accepted, Game, CurrentTime));
        else if (page is Page.Tasks or Page.Residents)
        {
            WorkRecall.Answer(accepted, Game, CurrentTime);
            if (WorkRecall.ReturnToManor) page = Page.Manor;
        }
        else if (IsManagementPage && shownPrompt == ManagementPrompt) AnswerManagementPrompt(accepted);
        else if (manorNotice is {} notice) AnswerManorNotice(notice, accepted);
    }

    private void ConfirmQuestControl() => ApplyQuestControl(() => questBook!.ActivateMainControl(Game, CurrentTime));

    private void ApplyQuestControl(Func<QuestBookAction> activate)
    {
        long before = Game.Revision;
        QuestAction(activate());
        if (Game.Revision != before && Game.Revision != savedRevision) SaveProgress();
    }

    private void ApplyActivityControl(Func<QuestBookAction> activate)
    {
        long before = Game.Revision;
        ActivityAction(activate(), before);
    }

    private bool RunDialogAction()
    {
        var action = queuedDialogAction;
        queuedDialogAction = null;
        if (action == null) return false;
        action();
        SynchronizeDialogControls();
        return true;
    }

    private bool ConsumeDialogInput(InputEvent e)
    {
        bool managementPress = ConsumeManagementPointer(e);
        if (e.Kind == InputEventKind.Touch)
        {
            var touch = e.TouchState;
            if (touch.State == InputTouchState.Pressed && (shownControls != ControlPage.None || shownPrompt != null))
                dialogTouchId ??= touch.Id;
            if (touch.State == InputTouchState.Released && dialogTouchId == touch.Id)
                dialogTouchId = null;
        }
        bool action = queuedDialogAction != null;
        if (e.Kind == InputEventKind.Keyboard && action)
        {
            keys = e.KeyboardState ?? InputKeyboardState.Empty;
            RunDialogAction();
            return true;
        }
        if (e.Kind is not (InputEventKind.Mouse or InputEventKind.Touch)) return false;
        if (shownPrompt == null && action && shownControls is ControlPage.Visits or ControlPage.Vip)
        {
            if (drag)
            {
                queuedDialogAction = null;
                return false;
            }
        }
        if (!action && !managementPress && shownPrompt == null &&
            (shownControls != ControlPage.Management || !promptLayer.HasModal) && UsesLegacyDialogPointer) return false;
        if (e.Kind == InputEventKind.Mouse) lastWheel = e.MouseState.ScrollWheelValue;
        CancelListPointer();
        pressedCropFlag = null;
        mouseDown = drag = manorHudPress = false;
        finger = null;
        RunDialogAction();
        return true;
    }

    private bool OwnsDialogPointer(UiPointerEvent pointer)
    {
        if (pointer.Kind != UiPointerKind.Touch) return dialogTouchId == null || pointer.Phase == UiPointerPhase.Cancel;
        // A second touch must not replace the button's captured press before the first touch releases.
        if (pointer.Phase == UiPointerPhase.Down) dialogTouchId ??= pointer.TouchId;
        return dialogTouchId == pointer.TouchId;
    }

    private bool UsesLegacyDialogPointer => shownControls switch
    {
        ControlPage.None => true,
        ControlPage.Management => true,
        ControlPage.Title => title.ActiveHandbook != null,
        ControlPage.Activities => activityCenter!.UsesLegacyPointer,
        ControlPage.Visits => visits.UsesLegacyPointer,
        ControlPage.Vip => true,
        ControlPage.Painting => painting!.Editing,
        ControlPage.Island => true,
        _ => false
    };
}
