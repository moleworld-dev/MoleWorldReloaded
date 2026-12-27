using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using Vector2 = System.Numerics.Vector2;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.UI.Input;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private InputKeyboardState keys = InputKeyboardState.Empty;
    private InputGamePadButtons lastPad;
    private Vector2 pressPoint, pressCamera;
    private int? finger;
    private Tile? pressedCropFlag;
    private bool mouseDown, drag;
    private bool keyboardMapFocus;
    private ManorListScroll? pointerList;
    private bool manorHudPress;
    private bool pressedOutsideBoard;
    private ManorCommand pendingHudCommand;
    private bool VillageHudInteractive => InManor && ballWipe == null && !ballMouse && ballFinger == null &&
        !editing && !stockOpen && manorNotice == null && upgradeDialog == null &&
        editDialog == EditDialog.None && !StoringEditObjects && candyToDrop == 0;
    private bool AcceptVillagePointer(UiPointerEvent pointer) => finger == null ||
        pointer.Kind == UiPointerKind.Touch && finger.Value == pointer.TouchId;

    private void ResetInput()
    {
        store?.ResetPointer();
        island?.UpdateOfferShelf(false);
        ResetManagementPointer();
        dialogTouchId = null;
        CancelListPointer();
        CancelArcadeMenuPointer();
        if (page == Page.Painting) { painting?.Cancel(); SavePainting(); }
        keys = InputKeyboardState.Empty;
        pressedCropFlag = null;
        pressedEditTool = null;
        mouseDown = drag = false;
        lastWheel = null;
        keyboardMapFocus = false;
        manorHudPress = pressedOutsideBoard = false;
        pendingHudCommand = ManorCommand.None;
        secondFinger = finger = null;
        lastPad = 0;
        ballWipe?.Cancel();
        ballMouse = false;
        ballFinger = null;
    }

    private void CancelTouch(InputTouch touch)
    {
        bool Canceled(long? id) => id.HasValue && (touch.State == InputTouchState.CanceledAll || touch.Id == id);
        store?.CancelTouch(touch);
        if (Canceled(managementTouchPressed)) managementTouchPressed = null;
        if (Canceled(dialogTouchId)) dialogTouchId = null;
        if (Canceled(ballFinger))
        {
            ballWipe?.Cancel();
            ballFinger = null;
        }
        if (secondFinger.HasValue && (Canceled(secondFinger) || Canceled(finger)))
        {
            secondFinger = finger = null;
            return;
        }
        if (!Canceled(finger)) return;
        pressedEditTool = null;
        CancelListPointer();
        CancelArcadeMenuPointer();
        pressedCropFlag = null;
        manorHudPress = pressedOutsideBoard = drag = false;
        pendingHudCommand = ManorCommand.None;
        finger = null;
        if (page == Page.Painting) { painting?.Cancel(); SavePainting(); }
    }

    private void OnInput(InputEvent e)
    {
        if (Diagnostics.Enabled) RecordInput(e);
        if (e.Kind == InputEventKind.Reset)
        {
            ResetInput();
            return;
        }
        if (e.Kind == InputEventKind.Touch && e.TouchState.State is InputTouchState.Invalid or InputTouchState.CanceledAll)
        {
            CancelTouch(e.TouchState);
            return;
        }
        if (HandleBallWipeInput(e)) return;
        if (ConsumeDialogInput(e)) return;
        if (nicknameEditor?.TakePointerChoice() is bool saveName)
        {
            FinishNicknameEdit(saveName);
            mouseDown = drag = false;
            finger = null;
            SynchronizeDialogControls();
            return;
        }
        if (page == Page.Shop && e.Kind == InputEventKind.Keyboard && store.HasActivation)
        {
            keys = e.KeyboardState ?? InputKeyboardState.Empty;
            ApplyStoreActivation();
            return;
        }
        // WindEngine routes the event into the shop controls before notifying the game.
        // Apply a completed activation here so its release cannot also click the destination page.
        if (page == Page.Shop && e.Kind is InputEventKind.Mouse or InputEventKind.Touch)
        {
            if (e.Kind == InputEventKind.Mouse) lastWheel = e.MouseState.ScrollWheelValue;
            store.ObservePointer(e);
            ApplyStoreActivation();
            return;
        }
        switch (e.Kind)
        {
            case InputEventKind.Keyboard:
                var next = e.KeyboardState ?? InputKeyboardState.Empty;
                var previous = keys;
                keys = next;
                // A snapshot can also contain unrelated hotkeys. Only suppress navigation owned by the UI.
                bool native = e.HandledByUI && (page == Page.Shop || shownPrompt != null ||
                    shownControls is ControlPage.FreeShells or ControlPage.Games || page == Page.Title && title.UsesNativeNavigation) &&
                    UI.GetInputContext().FocusedNode != null;
                foreach (KeyCode key in next.PressedKeys)
                {
                    if (native && key is KeyCode.Up or KeyCode.Down or KeyCode.Left or KeyCode.Right or
                        KeyCode.Space or KeyCode.Return or KeyCode.Tab or KeyCode.Prior or KeyCode.Next) continue;
                    if (previous.IsKeyUp(key)) KeyPressed(key);
                }
                break;
            case InputEventKind.CancelMouse:
                if (finger == null)
                {
                    CancelListPointer();
                    CancelArcadeMenuPointer();
                }
                if (mouseDown && finger == null)
                {
                    pressedCropFlag = null;
                    pressedEditTool = null;
                    drag = false;
                    if (page == Page.Painting) { painting?.Cancel(); SavePainting(); }
                }
                mouseDown = false;
                if (finger == null) manorHudPress = false;
                break;
            case InputEventKind.Mouse when finger == null:
                var m = e.MouseState;
                if (lastWheel is int previousListWheel && previousListWheel != m.ScrollWheelValue)
                {
                    Vector2 position = e.LogicalPosition;
                    int delta = unchecked(m.ScrollWheelValue - previousListWheel);
                    if (ListAt(position) is {} list) list.Wheel(position, delta);
                    else if (!mouseDown && CanZoomManor && ManorHud.Inside(MapViewport, position) &&
                        !(VillageHudInteractive && hud.HitVillage(position)))
                        ZoomManor(position, position, MathF.Pow(1.12f, Math.Clamp(delta / 120f, -10, 10)));
                }
                lastWheel = m.ScrollWheelValue;
                bool down = m.LeftButton == InputButtonState.Pressed;
                if (down && !mouseDown) PointerDown(e.LogicalPosition);
                else if (down) PointerMove(e.LogicalPosition);
                else if (mouseDown) PointerUp(e.LogicalPosition);
                mouseDown = down;
                break;
            case InputEventKind.Touch:
                var t = e.TouchState;
                if (HandlePinch(t, e.LogicalPosition)) break;
                if (t.State == InputTouchState.Pressed && finger == null)
                {
                    CancelListPointer();
                    finger = t.Id;
                    PointerDown(e.LogicalPosition);
                }
                else if (finger == t.Id)
                {
                    if (t.State == InputTouchState.Moved) PointerMove(e.LogicalPosition);
                    if (t.State == InputTouchState.Released) PointerUp(e.LogicalPosition);
                    if (t.State == InputTouchState.Released) finger = null;
                }
                break;
        }
        DispatchHudCommand();
        SynchronizeDialogControls();
    }

    private ManorListScroll? PageList => page switch
    {
        Page.Title => title.ActiveHandbook?.List,
        Page.BuildingInfo when InPetHome => petHomeList,
        Page.BuildingInfo when InBuildingReclaim => reclaimList,
        Page.Manor when stockOpen && !stockNoWorker => stockList,
        Page.Coupons when couponDialog == null => couponList,
        Page.MusicHall when recordDialog == null => recordList,
        Page.Achievements => achievements.List,
        Page.HouseRemodel when remodelDialog == RemodelDialog.None => remodelList,
        Page.FieldSeeds when fieldDialog == FieldDialog.None => fieldList,
        Page.Camera when cameraFramesOpen && cameraNotice == null && cameraResult == null && !cameraShutterTime.HasValue => cameraFrameList,
        Page.Island => island?.ActiveList,
        _ => null
    };

    private bool CandyListsActive => page == Page.Candy && !candyGiftNotice && pendingSweet == 0;

    private ManorListScroll? ListAt(Vector2 point)
    {
        if (upgradeDialog != null) return null;
        if (page == Page.Studio) return studio.ListAt(point);
        var list = CandyListsActive ? (point.X < Width / 2 ? fruitList : sweetList) : PageList;
        return list != null && ManorHud.Inside(list.InputBounds, point) ? list : null;
    }

    private bool IsActiveList(ManorListScroll list) => ReferenceEquals(ListAt(pressPoint), list);

    private void CancelListPointer()
    {
        pointerList?.Pointer(UiPointerPhase.Cancel, default, finger);
        pointerList = null;
    }

    private void CancelArcadeMenuPointer()
    {
        board?.CancelMenuPointer();
        cutFruit?.CancelMenuPointer();
    }

    private void PointerDown(Vector2 p)
    {
        pressedEditTool = null;
        pressedOutsideBoard = UsesFixedBoard && !ManorHud.Inside(DesignViewport, p);
        if (pressedOutsideBoard) return;
        keyboardMapFocus = false;
        pressedCropFlag = null;
        manorHudPress = VillageHudInteractive && hud.HitVillage(p) ||
            shownControls == ControlPage.Island && dialogControls!.Root.IsPointVisible((int)p.X, (int)p.Y);
        if (page == Page.Vip) { pressPoint = p; drag = false; return; }
        if (upgradeDialog != null) { pressPoint = p; drag = false; return; }
        if (InManor && ManorHud.Inside(MapViewport, p)) hud.Wake();
        if (page == Page.Island && ManorHud.Inside(IslandViewport, p)) island?.WakeMenu();
        pressPoint = p; pressCamera = camera; drag = false;
        if (manorHudPress) return;
        pointerList = ListAt(p);
        if (pointerList != null) { pointerList.Pointer(UiPointerPhase.Down, p, finger); return; }
        var mapPoint = ScreenToMap(p);
        if (VillageHudInteractive && ManorHud.Inside(VisibleMapBounds(), mapPoint) &&
            PickCouponDrop(mapPoint) == null) pressedCropFlag = PickCropFlag(mapPoint);
        islandPointer = p;
        if (page == Page.Visits) visits.Press(p, Game);
        if (page == Page.Manor) PrepareEditDrag(p);
        if (page == Page.Painting) { painting!.Press(p); return; }
        if (board != null) board.Press(p.X, p.Y, Width, Height);
        if (page == Page.CutFruit) cutFruit!.Press(p.X, p.Y, Width, Height);
    }
    private void PointerMove(Vector2 p)
    {
        if (pressedOutsideBoard || pressedEditTool.HasValue) return;
        if (pointerList is {} list)
        {
            if (IsActiveList(list)) list.Pointer(UiPointerPhase.Move, p, finger);
            else { CancelListPointer(); drag = true; }
            return;
        }
        if (manorHudPress) return;
        if (page == Page.Vip) { drag |= Vector2.DistanceSquared(p, pressPoint) >= 100; return; }
        if (InStoreCamera) { DragStoreCamera(p); return; }
        if (pressedCropFlag.HasValue) return;
        if (upgradeDialog != null) { drag |= Vector2.DistanceSquared(pressPoint, p) > 100; return; }
        if (page == Page.Manor && manorNotice != null) return;
        if (page == Page.Manor && DragEdit(p)) return;
        if (page == Page.Visits)
        {
            if (!drag && Vector2.DistanceSquared(pressPoint,p) < 49) return;
            drag |= visits.Pan(p - islandPointer);
            islandPointer = p;
            return;
        }
        if (page == Page.Painting) { painting!.Move(p); return; }
        if (page == Page.Island)
        {
            if (InIslandStory || !ManorHud.Inside(IslandViewport, pressPoint)) return;
            if (!drag && Vector2.DistanceSquared(pressPoint, p) < 49) return;
            bool beginDrag=!drag;
            drag = true;
            if(island!.IslandEditDrag(pressPoint,p,beginDrag)) {islandPointer=p;return;}
            Vector2 delta = p - islandPointer;
            island!.Pan((int)delta.X, (int)delta.Y);
            islandPointer = p;
            return;
        }
        if (board != null) { board.Move(p.X, p.Y, Width, Height); return; }
        if (page == Page.CutFruit) { cutFruit!.Move(p.X, p.Y, Width, Height); return; }
        if (!InManor || !ManorHud.Inside(MapViewport, pressPoint)) return;
        if (!drag && Vector2.DistanceSquared(pressPoint, p) < 49) return;
        drag = true;
        camera = ClampCamera(pressCamera + (pressPoint - p) / ManorZoom);
        if (!placing) selected = null;
    }

    private void PointerUp(Vector2 p)
    {
        // A captured edit button owns the gesture even if the finger travels
        // beyond the map pan threshold. Releasing outside cancels the action.
        if (pressedEditTool is {} index)
        {
            pressedEditTool = null;
            if (InManor && EditingObject && !stockOpen && editDialog == EditDialog.None &&
                ToolVisible(index) && ManorHud.Inside(EditToolRect(index), p))
                HandleEditToolsTap(p);
            return;
        }
        if (pressedOutsideBoard)
        {
            pressedOutsideBoard = false;
            return;
        }
        if (pointerList is {} list)
        {
            bool active = IsActiveList(list);
            bool activated = list.Pointer(active ? UiPointerPhase.Up : UiPointerPhase.Cancel, p, finger);
            pointerList = null;
            if (activated) Tap(p);
            return;
        }
        if (manorHudPress) { manorHudPress = drag = false; return; }
        if (page == Page.Vip) { ReleaseVipGesture(p); drag = false; return; }
        if (pressedCropFlag is {} site)
        {
            pressedCropFlag = null;
            if (InManor && !editing && manorNotice == null && upgradeDialog == null &&
                Game.GetPlot(site, CurrentTime) == CropStage.Mature) FieldInteraction(site, alarm: true);
            return;
        }
        if (upgradeDialog != null)
        {
            if (!drag && Vector2.DistanceSquared(pressPoint, p) <= 100) Tap(p);
            drag = false;
            return;
        }
        if (page == Page.Painting) { painting!.Release(p); FinishPaintingInput(); return; }
        if (board != null) { board.Release(p.X, p.Y, Width, Height); return; }
        if (page == Page.CutFruit) { cutFruit!.Release(p.X, p.Y, Width, Height); return; }
        Rect view = page == Page.Island ? IslandViewport : page == Page.Visits ? visits.Viewport :
            InManor && !stockOpen && editDialog == EditDialog.None && manorNotice == null ? MapViewport : DesignViewport;
        if (!drag && ManorHud.Inside(view, p) && !(VillageHudInteractive && hud.HitVillage(p)) && ListAt(p) == null) Tap(p);
        drag = false;
    }

    private void Tap(Vector2 p)
    {
        if (IsManagementPage) return;
        if (InManor && !editing && !stockOpen && ManorHud.Inside(VisibleMapBounds(), ScreenToMap(p)) && TouchCouponDrop(ScreenToMap(p))) return;
        if (page == Page.Title) { title.ActiveHandbook?.Tap(p); return; }
        if (page == Page.Island) { IslandClick(p); return; }
        if (page == Page.Caribbean) return;
        if (page == Page.Profile)
        {
            if (nicknameEditor != null)
            {
                if (nicknameEditor.TappedOutsideField(p)) FinishNicknameEdit(save: true);
                return;
            }
            return;
        }
        if (page == Page.Manor && !editing && achievements.HitNotice(p) is > 0 and var medal)
        {
            OpenAchievements(medal);
            return;
        }
        if (page == Page.Residents) { if (residents!.TapRecall(p, Game, CurrentTime)) page = Page.Manor; return; }
        if (HandlePageTap(p)) return;
        if ((editing || stockOpen) && HandleEditToolsTap(p)) return;
        TapMap(ScreenToMap(p));
    }

    private void DispatchHudCommand()
    {
        ManorCommand command = pendingHudCommand;
        pendingHudCommand = ManorCommand.None;
        if (command == ManorCommand.None || !VillageHudInteractive) return;
        switch (command)
        {
            case ManorCommand.Board: return;
            case ManorCommand.Fold: hud.ToggleBoard(); return;
            case ManorCommand.Service: OpenMenu(); return;
            case ManorCommand.Residents: OpenResidents(); return;
            case ManorCommand.Friends: OpenVisits(); return;
            case ManorCommand.Journal: ToggleJournal(); return;
            case ManorCommand.Events: OpenActivityCenter(); return;
            case ManorCommand.Club: OpenVip(); return;
            case ManorCommand.Achievements: OpenAchievements(); return;
            case ManorCommand.FreeShells: OpenFreeShells(); return;
            case ManorCommand.Exchange: OpenCouponCenter(); return;
            case ManorCommand.Build: OpenStore(); return;
            case ManorCommand.Profile: OpenProfile(); return;
        }
    }

    private void TapMap(Vector2 p)
    {
        if (!ManorHud.Inside(VisibleMapBounds(), p)) return;
        if (!placing && !editing) crowd.GreetResidents(p + camera, actor, PlayFarmSound);
        if (!placing && !editing && crowd.ShowResidentActors && crowd.PickCandyTransform(p + camera) is {} form && InspectCandyResident(form)) return;
        if (!placing && !editing && estate == Estate.Home && crowd.GreetPuti(p + camera))
        {
            PlayFarmSound(crowd.PutiGreetingSound);
            if (crowd.PutiHasQuest) OpenTasks();
            else page = Page.PutiHelp;
            return;
        }
        if (!placing && !editing && estate == Estate.Home && crowd.GreetLele(p + camera)) { OpenLeleGift(); return; }
        if (!placing && !editing && crowd.TouchYali(p + camera, PlayFarmSound, BeginYaliFoodPlacement, OpenYaliAssignment)) return;
        if (!placing && !editing && estate == Estate.Home && crowd.TouchOscar(p + camera, PlayFarmSound, VisitOscar)) return;
        if (!placing && !editing && (estate == Estate.Home || MasonPromptWorld.HasValue) &&
            crowd.TouchMason(p + camera, PlayFarmSound, VisitMason)) return;
        if (!placing && !editing && crowd.PrincessHit(p + camera)) { GreetPrincess(); return; }
        if (!placing && !editing && crowd.TouchPet(p + camera, Game, CurrentTime, PlayFarmSound, SaveProgress)) return;
        if (!editing && PickArcadeFlag(p) is {} arcade) { StartArcade(Game.ArcadeRoomGame(arcade), arcade, false); return; }
        if (!editing && PickProductionFlag(p) is {} producing)
        {
            // RewardBox.onGifFlagTouched forwards to the same animation and sound as the body.
            if (FarmGame.IsRewardBox(Game.GetStructureId(producing))) TryTouchFinishedObject(producing);
            else CollectFacilityOutput(producing);
            return;
        }
        Tile target = scene.Pick(p + camera);
        if (placing) { FocusPlacementTile(target); return; }
        if (!editing && ManorHud.Inside(IslandPlane, p + camera)) { OfferIslandDeparture(); return; }
        target = PickMapSite(p, target);
        if (!scene.Map.Contains(target)) return;
        if (editing) { SelectForEdit(target); return; }
        if (TryOpenConstruction(target)) return;
        if (TryUseWaterTower(target)) return;
        if (FieldInteraction(target)) return;
        if (TryUseOpenAirCinema(target)) return;
        if (TryOpenGameHouse(target)) return;
        if (TryTouchFinishedObject(target)) return;
        if (estate == Estate.Summer && TryTouchSnapshotLadybug(p + camera)) return;
        if (Game.GetStructureId(target) == FarmGame.WhiteWhaleId && Game.GetLand(target) == LandStage.Ready)
        {
            PlayFarmSound(247);
            if (Game.IsProductionReady(target, CurrentTime)) CollectFacilityOutput(target);
            return;
        }
        selected = null;
    }

    private Tile PickMapSite(Vector2 point, Tile ground) => PickWaterTower(point) ??
        (!editing ? PickWhaleBaby(point) ?? PickCinemaScreen(point) ?? PickDecorationBody(point) : null) ??
        PickSite(ground, point + camera);

    private Tile? PickDecorationBody(Vector2 point)
    {
        var beds = VisibleSites();
        for (int i = beds.Length - 1; i >= 0; i--)
        {
            var bed = beds[i];
            int id = Game.GetStructureId(bed.Tile);
            if (id == 0 || content.Catalog.Structure(id, Game.GetUpgradeLevel(bed.Tile)) is not {} art) continue;
            var item = ManorCatalog.Default.FindItem(id);
            bool flipped = Game.IsFlipped(bed.Tile);
            var bounds = StructureBounds(art, bed.Foot - camera, BuildingAnchor(item), flipped);
            if (id == Scenery.ManorScenery.SongbirdId && item != null)
                bounds = scenery.SongbirdBounds(item, bounds, flipped, animationTime);
            if (ManorHud.Inside(bounds, point))
                return (scenery.HasPlacedInteraction(id) || FarmGame.IsFirework(id) || FarmGame.IsResidentDecoration(id) || Scenery.ManorScenery.IsLadybug(id) || IsTumbler(id) || id == Scenery.ManorScenery.SongbirdId) &&
                    Game.GetLand(bed.Tile) == LandStage.Ready ? bed.Tile : null;
        }
        return null;
    }

    private Tile PickSite(Tile tile, Vector2 world)
    {
        Tile owner = Game.ResolveSite(tile);
        int ownerId = Game.GetStructureId(owner);
        if (!editing && (ManorCatalog.Default.FindItem(ownerId)?.Type == 4 ||
            FarmGame.IsCrossing(ownerId) && Game.GetLand(owner) == LandStage.Ready)) return tile;
        if (ownerId != 0) return owner;
        // A nursery occupies several diamonds. Clicking its artwork should select the bed.
        float best = 1.05f;
        foreach (var bed in scene.Beds)
        {
            Vector2 d = world - (bed.Foot - new Vector2(0, scene.TileHeight));
            float distance = MathF.Abs(d.X) / scene.TileWidth + MathF.Abs(d.Y) / scene.TileHeight;
            if (distance < best) { tile = bed.Tile; best = distance; }
        }
        return tile;
    }

    private bool TryOpenGameHouse(Tile site)
    {
        if (Game.GetLand(site) != LandStage.Ready) return false;
        if (TryUseLumberMill(site) || TryUseMine(site)) return true;
        if (Game.ArcadeRoomGame(site) != 0) { OpenArcadeRoom(site); return true; }
        if (TryOpenBuildingInfo(site)) return true;
        if (Game.IsProductionReady(site, CurrentTime)) return false;
        int id = Game.GetStructureId(site);
        if (id == FarmGame.CandyHouseId) return OpenCandyKitchen();
        if (id == FarmGame.FlowerStudioId) { studio.Open(content, PlayFarmSound, Resources, Render, Game, FinishStudio); page = Page.Studio; return true; }
        if (id == 0) return false;
        switch (ManorCatalog.Default.FindItem(id)?.Field("game_id"))
        {
            case 6: OpenPainting(); return true;
            case 7: OpenDivine(); return true;
            case 8: OpenWashRoom(); return true;
            default: return false;
        }
    }

    internal (double Started, double Ends)? PlacedInteractionPlayback(Tile site) => scenery.PlaybackAt(Game.ResolveSite(site));
    internal (double Start, double Ends)? LadybugFlightAt(Tile site) => scenery.LadybugFlightAt(Game.ResolveSite(site), animationTime);

    private bool TryTouchSnapshotLadybug(Vector2 world)
    {
        foreach (var sprite in scene.Objects)
        {
            if (!Scenery.ManorScenery.IsLadybug(sprite.ObjectId) || !ManorHud.Inside(sprite.Bounds, world)) continue;
            if (scenery.FlySnapshotLadybug(sprite, animationTime)) PlayFarmSound(LadybugFlightSound);
            return true;
        }
        return false;
    }

    private bool TryTouchFinishedObject(Tile site)
    {
        if (Game.GetLand(site) != LandStage.Ready ||
            ManorCatalog.Default.FindItem(Game.GetStructureId(site)) is not {} item) return false;
        if (FarmGame.IsFirework(item.Id) && Game.LaunchFirework(site))
        {
            fireworks.Add(new(scene.Center(site), item.Id, animationTime));
            PlayObjectTouchSound("SOUND_158");
            selected = null;
            SaveProgress();
            return true;
        }
        bool animated = scenery.TryPlayPlacedInteraction(Game, site, animationTime) != Scenery.ManorScenery.InteractionResult.None;
        bool ordinary = item.BuildSeconds == 0 && item.Type is (7 or 8 or 14) &&
            FarmGame.UsesDirectGroundPlacement(item.Id) && item.Id != FarmGame.WhiteWhaleId;
        bool completedBuilding = item.Type is (9 or 14) && item.BuildSeconds > 0 &&
            item.Field("update_out_exp") == 0 && item.Field("update_out_gold") == 0;
        bool localOutput = item.Id != FarmGame.WhiteWhaleId && FarmGame.IsSpacialProducer(item);
        bool outputReady = item.Id != FarmGame.WhiteWhaleId && Game.IsProductionReady(site, CurrentTime);
        bool tumbler = IsTumbler(item.Id);
        if (!animated && !ordinary && !completedBuilding && !localOutput && !outputReady && !tumbler && item.Id != 6005 && item.Type != 10) return false;

        if (Scenery.ManorScenery.IsLadybug(item.Id) && scenery.FlyPlacedLadybug(site, item.Id, Game.IsFlipped(site), animationTime))
            PlayFarmSound(LadybugFlightSound);
        // SpacialObject suppresses its body sound on these IDs before forwarding to its output handler.
        if (item.Id is not (14263 or 14266 or 14502 or 14503 or 14505 or 14940 or >= 14953 and <= 14955 or
            14971 or 14972 or 14977 or >= 17101 and <= 17104 or 17110 or 32068))
            PlayObjectTouchSound(item);
        if (tumbler) RockTumbler(site, item.Id);
        if (outputReady) CollectFacilityOutput(site);
        selected = null;
        return true;
    }

    internal bool IsMapFocusVisible(Vector2 point) => ManorHud.Inside(VisibleMapBounds(), point) &&
        !(VillageHudInteractive && hud.HitVillage(MapToScreen(point)));

    private Vector2 MapFocusPoint()
    {
        if (selected is {} tile)
        {
            var point = ToScreen(tile);
            if (IsMapFocusVisible(point)) return point;
        }
        return ToScreen(ViewCenterTile());
    }

    private void DrawMapKeyboardFocus(DrawingContext g)
    {
        if (!keyboardMapFocus || !InManor || placing || stockOpen || manorNotice != null || upgradeDialog != null ||
            editDialog != EditDialog.None || StoringEditObjects) return;
        var tile = scene.Pick(MapFocusPoint() + camera);
        Outline(g, tile, ManorHud.Cream);
    }

    private void UseMapFocus()
    {
        keyboardMapFocus = true;
        var point = MapFocusPoint();
        if (!editing && PickCouponDrop(point) == null && PickCropFlag(point) is {} site)
        {
            FieldInteraction(site, alarm: true);
            return;
        }
        if (!editing && TouchCouponDrop(point)) return;
        TapMap(point);
    }

    private void ReturnToManorCenter()
    {
        if (!placing) selected = null;
        ResetManorCamera();
        keyboardMapFocus = true;
    }

    private void KeyPressed(KeyCode k)
    {
        if (DiagnosticKey(k)) return;
        if (shownPrompt != null)
        {
            if (k == KeyCode.Back) AnswerPrompt(false);
            return;
        }
        if (shownControls == ControlPage.RecallQuest && k is KeyCode.Left or KeyCode.Right or KeyCode.Up or KeyCode.Down)
            return;
        if (page == Page.Vip) { KeyVip(k); return; }
        if (page == Page.HouseRemodel) { KeyHouseRemodel(k); return; }
        if (ChoosingSeed || ReadingCrop) { FieldKey(k); return; }
        if (page == Page.Candy) { CandyKey(k); return; }
        if (page == Page.Manor && candyToDrop != 0) { CandyPlacementKey(k); return; }
        if (page == Page.Title) { ApplyTitleAction(title.Key(k)); return; }
        if (page == Page.Island) { IslandKey(k); return; }
        if (page == Page.Caribbean)
        {
            if (k is KeyCode.Escape or KeyCode.Back) BackCaribbean();
            return;
        }
        if (page == Page.Menu) { MenuKey(k); return; }
        if (page == Page.Profile)
        {
            if (nicknameEditor != null)
            {
                if (!nicknameEditor.Composing && (k == KeyCode.Escape || k == KeyCode.Return && nicknameEditor.Submitted))
                    FinishNicknameEdit(k == KeyCode.Return);
                return;
            }
            if (k is KeyCode.Tab or (KeyCode)'N') BeginNicknameEdit();
            else if (k is KeyCode.Escape or KeyCode.Back or (KeyCode)'P') FinishPortraitInput(true, AvatarId);
            return;
        }
        if (page == Page.Travel) { TravelKey(k); return; }
        if (page == Page.Residents) { if (residents!.Key(k, Game, CurrentTime)) page = Page.Manor; return; }
        if (HandlePageKey(k)) return;
        if ((editing || stockOpen) && HandleEditToolsKey(k)) return;
        if (editing && NeedsAbandonConfirmation)
        {
            if (k is KeyCode.Escape or KeyCode.Back or (KeyCode)'E') AskEdit(EditDialog.Delete);
            return;
        }
        if (editing && Game.PendingYaliGift != null)
        {
            if (k is KeyCode.Escape or KeyCode.Back or (KeyCode)'E') ToggleEdit();
            return;
        }
        hud.Wake();
        if (k == KeyCode.F1) { OpenMenu(); return; }
        if (k == (KeyCode)'R') { OpenResidents(); return; }
        if (k == (KeyCode)'T') { OpenTravel(); return; }
        if (k == (KeyCode)'P') { OpenProfile(); return; }
        if (k == (KeyCode)'V') { OpenVisits(); return; }
        if (k == (KeyCode)'E') { ToggleEdit(); return; }
        if (editing && k is KeyCode.Escape or KeyCode.Back) { ToggleEdit(); return; }
        if (editing && k == (KeyCode)'U') { UpgradeSelected(); return; }
        switch (k)
        {
            case (KeyCode)'G': menuGame = 0; page = Page.Games; break;
            case KeyCode.Space: case KeyCode.Return: UseMapFocus(); break;
            case KeyCode.Tab: OpenTasks(); break;
            case (KeyCode)'J': ToggleJournal(); break;
            case (KeyCode)'F': OpenArcadeShortcut(5); break;
            case (KeyCode)'B': OpenStore(); break;
            case (KeyCode)'M': ToggleAllAudio(); break;
            case (KeyCode)'H': ReturnToManorCenter(); break;
            case KeyCode.Escape: SaveProgress(); page = Page.Title; music?.Value.Pause(); break;
        }
    }

    private void UpdateControls(double dt)
    {
        if (manorNotice != null || upgradeDialog != null || editDialog != EditDialog.None || StoringEditObjects || stockOpen ||
            finger != null || mouseDown) return;
        bool Held(KeyCode k) => !keys.IsKeyUp(k);
        var pad = Input.Controller.ActiveGamepad;
        var btn = pad.Buttons;
        bool Has(InputGamePadButtons b) => (btn & b) != 0;
        int x = (Held(KeyCode.Right) || Held((KeyCode)'D') || Has(InputGamePadButtons.DPadRight) || pad.LeftStick.X > .4f ? 1 : 0)
              - (Held(KeyCode.Left) || Held((KeyCode)'A') || Has(InputGamePadButtons.DPadLeft) || pad.LeftStick.X < -.4f ? 1 : 0);
        int y = (Held(KeyCode.Down) || Held((KeyCode)'S') || Has(InputGamePadButtons.DPadDown) || pad.LeftStick.Y < -.4f ? 1 : 0)
              - (Held(KeyCode.Up) || Held((KeyCode)'W') || Has(InputGamePadButtons.DPadUp) || pad.LeftStick.Y > .4f ? 1 : 0);
        if (x == 0 && y == 0) return;
        hud.Wake();
        keyboardMapFocus = true;
        camera = ClampCamera(camera + Vector2.Normalize(new Vector2(x, y)) * (float)(480 * dt));
        if (placing) FocusPlacementAtViewCenter();
        else selected = null;
    }

    private void PadButtons() => DispatchPadButtons(Input.Controller.ActiveGamepad.Buttons);

    internal void DispatchPadButtons(InputGamePadButtons buttons)
    {
        var pressed = buttons & ~lastPad;
        lastPad = buttons;
        if (pressed == 0) return;
        // WindEngine already routed this poll to the active command scope, including any modal.
        var context = UI.GetInputContext();
        if (context.ActiveScope?.GamepadCommandRequested != null || context.Modal != null) return;
        bool nativeNavigation = (shownControls is ControlPage.Profile or ControlPage.LeleGift or ControlPage.LevelUp or ControlPage.FreeShells ||
            shownControls == ControlPage.Visits && !visits.UsesLegacyPointer ||
            page == Page.Camera && cameraResult != null) && dialogControls?.InputRouter.FocusedNode != null;
        if ((pressed & InputGamePadButtons.Start) != 0 && page is Page.Manor or Page.Menu) KeyPressed(KeyCode.F1);
        else if ((pressed & InputGamePadButtons.A) != 0)
        {
            if (!nativeNavigation) KeyPressed(KeyCode.Return);
        }
        else if ((pressed & InputGamePadButtons.B) != 0) KeyPressed(KeyCode.Escape);
        else if ((pressed & InputGamePadButtons.X) != 0) KeyPressed(KeyCode.Tab);
        else if ((pressed & InputGamePadButtons.Y) != 0) KeyPressed((KeyCode)'J');
        else if ((pressed & InputGamePadButtons.RightShoulder) != 0) KeyPressed((KeyCode)'F');
        else if (!nativeNavigation && page switch
        {
            Page.Manor => upgradeDialog != null || editDialog != EditDialog.None,
            Page.Fishing => fishing is { IsChoosing: true } or { IsPaused: true },
            Page.CutFruit => cutFruit is { IsChoosing: true } or { IsPaused: true },
            Page.Bugs or Page.Mining or Page.Plow => board is { IsChoosing: true } or { IsPaused: true },
            _ => true
        })
        {
            if ((pressed & InputGamePadButtons.DPadLeft) != 0) KeyPressed(KeyCode.Left);
            if ((pressed & InputGamePadButtons.DPadRight) != 0) KeyPressed(KeyCode.Right);
            if ((pressed & InputGamePadButtons.DPadUp) != 0) KeyPressed(KeyCode.Up);
            if ((pressed & InputGamePadButtons.DPadDown) != 0) KeyPressed(KeyCode.Down);
        }
    }
}
