using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using Vector2 = System.Numerics.Vector2;
using MoleWorld.Client.Fishing;
using MoleWorld.Client.CutFruit;
using MoleWorld.Client.Story;
using MoleWorld.Client.Tasks;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private StoryJournal? journal;
    private StoryJournalView? journalView;
    private FishingGame? fishing;
    internal FishingGame? ActiveFishing => fishing;
    private FishingAudio? fishingAudio;
    private CutFruitGame? cutFruit;
    internal CutFruitGame? ActiveFruitRound => cutFruit;
    internal virtual int? FruitRoundSeed => null;
    internal virtual int? FishingRoundSeed => null;
    private CutFruitAudio? cutFruitAudio;
    private bool fruitStarted;
    private QuestBookView? questBook;
    private (int Id, bool Completed)? presentedQuest;
    internal bool InMainQuestDialog => page == Page.Tasks && questBook?.ShowingMainQuest == true;
    internal StoreArt.ShellOffer? SelectedShellOffer => page == Page.Shop ? store.SelectedShell : null;
    internal bool InShellStore => SelectedShellOffer?.Id == 1;
    internal bool InShellPurchaseNotice => SelectedShellOffer != null && store.ShowingPurchaseNotice;
    private WorkRecallView? workRecall;
    private WorkRecallView WorkRecall => workRecall ??= new(content, OnWorkRecallSettled, PlayFarmSound, OpenShellStore);
    private ManorStore store = null!;
    private readonly Bouquet.GreenhouseView studio = new();
    private void FinishStudio(Bouquet.StudioAction action)
    {
        if (action != Bouquet.StudioAction.Stay) page = Page.Manor;
        if (action == Bouquet.StudioAction.Place) BeginEdit(true, PlacementSource.Studio);
        SaveProgress();
    }
    private Social.ManorVisitsView visits = null!;
    private void OpenVisits()
    {
        visits.SetViewport(ScreenViewport, ScreenControlsViewport);
        visits.Open(content, Game);
        page = Page.Visits;
    }
    private void CloseVisits()
    {
        if (estate == Estate.Home && Game.ReturnFromTutorialFriendRanking()) SaveProgress();
        if (visits.VisitedEstate) ReturnToManorMap();
        else page = Page.Manor;
    }
    private StoryJournal Journal
    {
        get
        {
            if (journal != null) return journal;
            journal = StoryJournal.Load(content.Data("StoryJournal"));
            if (Storage?.UserData.Read("manor/story-bookmark.json") is {} bytes) journal.TryRestoreBookmark(bytes);
            return journal;
        }
    }

    private void CloseJournal()
    {
        Storage?.UserData.Write("manor/story-bookmark.json", Journal.SaveBookmark());
        page = Page.Manor;
        EndStoryMusic();
    }

    private void OpenStore()
    {
        // The desktop shortcut can be used while a repeat placement is still pending.
        if (editing) ToggleEdit();
        store.Open(Game);
        page = Page.Shop;
    }
    private void OpenBeanExchange() { store.Open(Game, 4); page = Page.Shop; }

    private void OpenShellStore()
    {
        store.OpenShellStore(Game);
        page = Page.Shop;
    }
    private void OpenStoreItem(int id) { store.OpenItem(Game, id); page = Page.Shop; }

    private void ApplyStoreActivation()
    {
        int shells = Game.BonusCurrency;
        if (store.RunActivation(Game)) CloseStore();
        else if (Game.BonusCurrency != shells) SaveProgress();
        else if (store.PhotoRequested) { store.PhotoRequested = false; OpenStoreCamera(); }
        SynchronizeDialogControls();
    }

    private void CloseStore()
    {
        if (Game.Revision != savedRevision) SaveProgress();
        page = Page.Manor;
        if (store.ExchangedBundle is {} bundle)
        {
            var center = camera + new Vector2(Width / 2, Height / 2);
            farmAmounts.Add((center - new Vector2(0, 2 * scene.TileHeight), -bundle.CostVipGold, "FieldShell", animationTime));
            farmAmounts.Add((center - new Vector2(0, scene.TileHeight - 1.5f * IpadUi.FontWidth), bundle.RewardGold, "FieldGold", animationTime));
        }
        else if (store.InstantPurchase is {} purchase)
        {
            var center = camera + new Vector2(Width / 2, Height / 2);
            if (purchase.Coins > 0) farmAmounts.Add((center - new Vector2(0, 2 * scene.TileHeight), -purchase.Coins, "FieldGold", animationTime));
            if (purchase.Shells > 0) farmAmounts.Add((center - new Vector2(0, 2 * scene.TileHeight), -purchase.Shells, "FieldShell", animationTime));
            if (purchase.Experience > 0) farmAmounts.Add((center, purchase.Experience, "FieldXp", animationTime));
            if (purchase.Residents > 0) farmAmounts.Add((center, purchase.Residents, "HudMole", animationTime));
        }
        else if (store.ChoseStored is {} stored) BeginStockPlacement(stored, PlacementSource.Inventory);
        else if (store.ChoseBuilding) BeginEdit(true, store.InInventory ? PlacementSource.Inventory : PlacementSource.Shop);
        else if (store.Destination == ManorStore.Exit.Edit)
        {
            Game.EnterEditMode();
            BeginEdit(false);
            editingFromStore = true;
            store.Resume();
        }
        else if (store.Destination == ManorStore.Exit.Vip)
        {
            store.Resume();
            PlayFarmSound(37);
            ShowVipDetails(Page.Shop);
        }
        else if (store.Destination == ManorStore.Exit.Menu) { SaveProgress(); page = Page.Title; music?.Value.Pause(); }
        else if (store.Destination == ManorStore.Exit.FreeShells) OpenFreeShells();
    }

    private void ToggleJournal()
    {
        journalView ??= new StoryJournalView(Journal);
        page = Page.Story;
        PlayStoryTrack(Journal.PlaybackMusic);
    }

    private void OpenFishing()
    {
        using var metadata = new MemoryStream(content.Data("Fishing_fishing_data"), false);
        fishing = FishingGame.Load(metadata, content.Arcade.Get("Fishing_fishing"), FishingRoundSeed);
        fishing.Practice = arcadePractice;
        fishing.SpecialFishHistory = Game.SpecialFishHistory;
        fishing.ArcadeUi = new(content);
        if (Audio != null && (!MusicMuted || !SoundMuted))
        {
            music?.Value.Pause();
            fishingAudio = FishingAudio.Load(Resources, fishing);
            fishingAudio.Play();
        }
        Game.BeginFishing();
        SaveProgress();
        page = Page.Fishing;
    }

    private void UpdateOtherPages(double dt)
    {
        if (InWaterTower) { UpdateWaterTower(); return; }
        if (page == Page.Studio) { studio.Update(dt); return; }
        if (page == Page.Candy) { UpdateCandyKitchen(); return; }
        if (page == Page.Painting) { UpdatePainting(dt); return; }
        if (page == Page.WashRoom) { UpdateWashRoom(dt); return; }
        if (page == Page.Divine)
        {
            UpdateDivine();
            UpdateDivinePresentation(dt);
            return;
        }
        if (page is not (Page.Fishing or Page.CutFruit or Page.Bugs or Page.Mining or Page.Plow)) return;
        if (page == Page.Fishing && farmAudioSuspended) return;
        int dx = (keys.IsKeyUp(KeyCode.Right) ? 0 : 1) - (keys.IsKeyUp(KeyCode.Left) ? 0 : 1);
        int dy = (keys.IsKeyUp(KeyCode.Down) ? 0 : 1) - (keys.IsKeyUp(KeyCode.Up) ? 0 : 1);
        var stick = Input.Controller.ActiveGamepad.LeftStick;
        if (dx != 0 || dy != 0 || MathF.Abs(stick.X) + MathF.Abs(stick.Y) > .15f)
        {
            float x = (dx + stick.X) * (float)dt * 390, y = (dy - stick.Y) * (float)dt * 390;
            if (board != null) board.Aim(x, y);
            else if (page == Page.CutFruit) cutFruit!.Aim(x, y); else fishing!.Aim(x, y);
        }
        if (board != null) { UpdateBoard(dt); return; }
        if (page == Page.CutFruit)
        {
            cutFruit!.Update(dt);
            if (!fruitStarted && cutFruit.HasPlayed)
            {
                fruitStarted = Game.CutFruitPending || Game.BeginCutFruit();
                SaveProgress();
            }
            if (cutFruit.IsClosed)
            {
                if (fruitStarted) Game.CompleteArcadeRound(1, arcadeSite, arcadePractice, cutFruit.HitCount,
                    cutFruit.RewardXp, cutFruit.RewardCoins, cutFruit.ClearedStage, cutFruit.CompletedRound, CurrentTime,
                    confirmedReward: cutFruit.ConfirmedReward);
                cutFruit = null;
                cutFruitAudio?.Dispose();
                cutFruitAudio = null;
                if (!MusicMuted) music?.Value.Resume();
                page = Page.Manor;
                SaveProgress();
            }
            return;
        }
        fishing!.Update(dt);
        if (fishing.IsClosed)
        {
            Game.CompleteArcadeRound(5, arcadeSite, arcadePractice, fishing.CatchCount, fishing.RewardXp, 0, 0,
                fishing.FinishedRound, CurrentTime, fishing.CaughtSpecialFish);
            fishing = null;
            fishingAudio?.Dispose();
            fishingAudio = null;
            if (!MusicMuted) music?.Value.Resume();
            page = Page.Manor;
            SaveProgress();
        }
    }

    private bool DrawOtherPage(DrawingContext g)
    {
        if (page == Page.FreeShells) { DrawFreeShells(g); return true; }
        if (page == Page.Vip) { DrawVip(g); return true; }
        if (InStoreCamera) { DrawStoreCamera(g); return true; }
        if (page == Page.LeleGift) { DrawHomeLeleGift(g); return true; }
        if (InConstructionInfo) { DrawConstructionInfo(g); return true; }
        if (InWaterTower) { DrawWaterTowerPage(g); return true; }
        if (InCouponCenter) { DrawCouponCenter(g); return true; }
        if (page == Page.HouseRemodel) { DrawHouseRemodel(g); return true; }
        if (InMusicHall) { DrawMusicHall(g); return true; }
        if (page == Page.BuildingInfo) { DrawBuildingInfo(g); return true; }
        if (page == Page.Oscar) { DrawOscarDialogue(g); return true; }
        if (page == Page.PutiHelp)
        {
            DrawScene(g);
            QuestDialog.DrawPutiHelp(g, hud, content, FieldString("NO_QUEST_TIP"));
            return true;
        }
        if (InCandyResidentInfo) { DrawCandyResidentInfo(g); return true; }
        if (page == Page.ArcadeRoom) { DrawArcadeRoom(g); return true; }
        if (page == Page.Achievements) { DrawScene(g); achievements.Draw(g, hud, content, Game); return true; }
        if (page == Page.Painting) { painting!.Draw(g,hud,content,paintingError); return true; }
        if (page == Page.Candy) { DrawCandyKitchen(g); return true; }
        if (page == Page.WashRoom) { washRoom!.Draw(g, hud, content, ScreenViewport, ScreenControlsViewport); return true; }
        if (page == Page.Studio) { studio.Draw(g, hud, content, Game); return true; }
        if (page == Page.Divine) { DrawDivine(g); return true; }
        if (page == Page.Campaign) { DrawScene(g); campaignView!.Draw(g, hud, content); return true; }
        if (page == Page.Island) { island!.Draw(g, hud, IslandViewport); return true; }
        if (page == Page.Caribbean) { DrawCaribbean(g); return true; }
        if (page == Page.Menu) { DrawMenu(g); return true; }
        if (page == Page.Travel) { DrawTravel(g); return true; }
        if (page == Page.Residents) { DrawScene(g, showFarmAmounts: true); residents!.Draw(g, hud, content, Game, CurrentTime); return true; }
        if (page == Page.Visits)
        {
            visits.Draw(g, hud, content, Game, portraits, CurrentTime);
            return true;
        }
        if (page == Page.Games)
        {
            DrawScene(g);
            ManorHud.ShadeViewport(g, new(40, 39, 24, 145));
            ManorHud.Panel(g, new(209, 158, 606, 541), ManorHud.Brown, ManorHud.Cream);
            hud.Text(g, "庄园小游戏", 248, 193, 31, ManorHud.Ink);
            hud.Button(g, new(674, 193, 106, 46), "返回");
            hud.Button(g,new(514,193,145,46),menuGame < 4 ? "下一页" : "上一页");
            for (int i = menuGame / 4 * 4; i < Math.Min(MenuGames.Length, menuGame / 4 * 4 + 4); i++)
            {
                Rect card = GameCard(i);
                g.DrawImage(content.Picture(MenuGames[i].Icon), card.X + 46, card.Y + 5, 140, 112);
                hud.Button(g, new(card.X + 13, card.Y + 140, 205, 55), MenuGames[i].Label, i == menuGame);
            }
            return true;
        }
        if (board != null)
        {
            board.Draw(g, Width, Height, (s, x, y, size, color) => hud.Text(g, s, x, y, size, color));
            return true;
        }
        if (page == Page.CutFruit)
        {
            cutFruit!.Draw(g, Width, Height, (s, x, y, size, color) => hud.Text(g, s, x, y, size, color));
            return true;
        }
        if (page == Page.Story)
        {
            DrawScene(g);
            journalView!.Draw(g, hud, content, SafeUiViewport(MapViewport));
            return true;
        }
        if (page == Page.Shop)
        {
            store.LayoutStore(Game);
            store.Draw(g, hud, content, Game, animationTime, CurrentTime, TutorialStoreObject);
            g.PushState();
            g.Translate(ScreenControlsViewport.X, ScreenControlsViewport.Y - ScreenViewport.Y);
            hud.DrawUserBoard(g, Game, portraits.DisplayNickname, 0);
            portraits.Draw(g, portraits.SelectedId, hud.Portrait, animationTime);
            g.PopState();
            store.DrawConfirmation(g, hud, content);
            return true;
        }
        if (page != Page.Fishing) return false;
        fishing!.Draw(g, Width, Height, (s, x, y, size, color) => hud.Text(g, s, x, y, size, color));
        return true;
    }

    private void OpenTasks()
    {
        questBook ??= new(Journal, WorkRecall, content);
        questBook.Open();
        page = Page.Tasks;
    }

    private void TryPresentMainQuest()
    {
        if (estate != Estate.Home || (!Game.CanAcceptQuest && !Game.CanClaimQuest)) return;
        var notice = (Game.ActiveQuestId, Game.CanClaimQuest);
        if (InMainQuestDialog) { presentedQuest = notice; return; }
        if (page != Page.Manor || editing || stockOpen || manorNotice != null || upgradeDialog != null ||
            mouseDown || finger != null || presentedQuest == notice) return;
        presentedQuest = notice;
        OpenTasks();
    }

    private void ConfirmMainQuest()
    {
        PlayFarmSound(37);
        page = Page.Manor;
        if (Game.AwaitingQuestAcceptance && !Game.AcceptQuest(CurrentTime)) return;
        SaveProgress();
        if (estate != Estate.Home || Game.CanClaimQuest ||
            Game.ActiveQuest is not { Id: > 12, Action: "req_building" or "req_own" } quest ||
            Game.Level < quest.TakeLevel) return;
        // Quest.questItemToStore walks the requirement list in its original order.
        foreach (int id in quest.Objects)
        {
            if (ManorCatalog.Default.FindItem(id) is not { ShopType: > 0, ShopSubType: > 0 }) continue;
            if (store.OpenQuestItem(Game, id)) page = Page.Shop;
            break;
        }
    }

    private ActivityCenterView? activityCenter;
    internal bool InActivityCenter => page == Page.ActivityCenter;
    internal string? ActivityLeaf => InActivityCenter ? activityCenter?.Current.ToString() : null;
    internal StoryJournal? ActiveFestival => InActivityCenter ? activityCenter?.FestivalReader : page == Page.Tasks ? questBook?.FestivalReader : null;
    internal SpringPoemView? ActiveSpring => InActivityCenter ? activityCenter?.ActiveSpring : page == Page.Tasks ? questBook?.ActiveSpring : null;

    private void OpenActivityCenter()
    {
        if (estate != Estate.Home) { OpenTasks(); questBook!.OpenEvents(false); return; }
        activityCenter?.Dispose();
        activityCenter = new(Journal,content,UI,Fonts,PlayFarmSound);
        page = Page.ActivityCenter;
        PlayFarmSound(37);
    }

    private void ActivityAction(QuestBookAction action, long before)
    {
        if (action == QuestBookAction.Close) PlayFarmSound(38);
        QuestAction(action);
        if (!InActivityCenter && page != Page.Caribbean && returnAfterFestivalDivine != Page.ActivityCenter &&
            returnAfterActivityExchange != Page.ActivityCenter)
        {
            activityCenter?.Dispose();
            activityCenter = null;
        }
        if (Game.Revision != before && Game.Revision != savedRevision) SaveProgress();
    }

    private void QuestAction(QuestBookAction action)
    {
        if (ActiveFestival is {} reader) PlayStoryTrack(reader.Current.Music);
        else if (playingStoryTrack != null && playingScore == null) EndStoryMusic();
        switch (action)
        {
            case QuestBookAction.Close:
                page = Page.Manor;
                break;
            case QuestBookAction.SaveGift:
                PlayFarmSound(37);
                if ((InActivityCenter ? activityCenter!.LastLevelGift : questBook!.LastLevelGift) is { } gift) ShowLevelGiftCoupons(gift);
                SaveProgress();
                break;
            case QuestBookAction.OpenCaribbean: OpenCaribbean(); break;
            case QuestBookAction.PlaySpring:
                if (ActiveSpring is {} score && score.CanPlay(Game))
                    PlayStoryTrack("SpringPoemTrack" + score.Chapter, score);
                break;
            case QuestBookAction.OpenSpringExchange:
            case QuestBookAction.OpenGreenRiceExchange:
            case QuestBookAction.OpenKiteExchange:
                returnAfterActivityExchange = page;
                OpenCouponCenter(action switch
                {
                    QuestBookAction.OpenGreenRiceExchange => GreenRice.Dumpling,
                    QuestBookAction.OpenKiteExchange => KiteFestival.LeftGate,
                    _ => SpringPoem.FirstNote
                });
                break;
            case QuestBookAction.OpenFestivalDivine:
                returnAfterFestivalDivine = page;
                SaveProgress();
                OpenDivine();
                break;
            case QuestBookAction.OpenShellStore: OpenShellStore(); break;
            case QuestBookAction.ResidentShortage: OpenResidentShortage(); break;
            case QuestBookAction.OpenDailyStore:
                if (Game.CurrentDailyQuest is { Action: "build", Objects.Length: > 0 } jobToBuy)
                    OpenStoreItem(jobToBuy.Objects[0]);
                break;
            case QuestBookAction.OpenResidents: OpenResidents(); break;
            case QuestBookAction.PlaceGift: page = Page.Manor; BeginEdit(true); SaveProgress(); break;
            case QuestBookAction.PlaceStampGift:
                int stampGiftId = InActivityCenter ? activityCenter!.StampGiftId : questBook!.StampGiftId;
                page = Page.Manor;
                SaveProgress();
                BeginStockPlacement(Game.GetStoredStacks().First(s => s.Id == stampGiftId && s.Grade == 0));
                editHint = "点击空地摆放礼物，取消后可在商店查看仓库。";
                break;
            case QuestBookAction.Claim:
                if (Game.ClaimQuest())
                {
                    PlayFarmSound(37);
                    page = Page.Manor;
                    SaveProgress();
                }
                break;
            case QuestBookAction.Accept:
                ConfirmMainQuest();
                break;
            case QuestBookAction.OpenStory:
                if (Journal.SelectChapter("farm", questBook!.StoryId)) ToggleJournal();
                break;
            case QuestBookAction.SelectSpinach: Game.SelectPlant(FarmGame.SpinachId); break;
            case QuestBookAction.SelectPotato: Game.SelectPlant(FarmGame.PotatoId); break;
            case QuestBookAction.DispatchResidents:
                PlayFarmSound(37);
                if (Game.AwaitingQuestAcceptance ? Game.AcceptQuest(CurrentTime) : Game.DispatchResidents(CurrentTime))
                {
                    page = Page.Manor;
                    SaveProgress();
                }
                else if (Game.ActiveQuest is { Action: "req_work", Objects.Count: 1 } job &&
                    Game.AvailableResidentCount < job.Objects[0]) OpenResidentShortage();
                break;
        }
    }

    private void OpenAchievements(int id = 0)
    {
        achievements.Open(id);
        page = Page.Achievements;
        PlayFarmSound(37);
    }

    private void CloseAchievements()
    {
        page = Page.Manor;
        PlayFarmSound(38);
    }

    private bool HandlePageTap(Vector2 p)
    {
        if (InWiltWarning) { FinishWiltWarning(wiltWarning!.Tap(p, Game.BonusCurrency)); return true; }
        if (page == Page.Achievements) { if (achievements.Tap(p, Game)) CloseAchievements(); return true; }
        if (page == Page.WashRoom) return true;
        if (page == Page.Divine) return true;
        switch (page)
        {
            case Page.Visits:
                if (visits.Tap(p, Game, CurrentTime)) CloseVisits();
                return true;
            case Page.Campaign:
                return true;
            case Page.Fishing:
                fishing!.Press(p.X, p.Y, Width, Height);
                return true;
            case Page.Tasks:
                return true;
            case Page.ActivityCenter:
                long before = Game.Revision;
                activityCenter!.TapLegacy(p, Game, CurrentTime);
                ActivityAction(QuestBookAction.None, before);
                return true;
            default: return false;
        }
    }

    private bool HandlePageKey(KeyCode k)
    {
        if (InStoreCamera) { KeyStoreCamera(k); return true; }
        if (InWiltWarning) { FinishWiltWarning(wiltWarning!.Key(k, Game.BonusCurrency)); return true; }
        if (InConstructionInfo) { KeyConstructionInfo(k); return true; }
        if (InWaterTower) { KeyWaterTower(k); return true; }
        if (InCouponCenter) { KeyCouponCenter(k); return true; }
        if (InMusicHall) { MusicHallKey(k); return true; }
        if (page == Page.BuildingInfo) { KeyBuildingInfo(k); return true; }
        if (page == Page.PutiHelp)
        {
            if (k is KeyCode.Escape or KeyCode.Back) ClosePutiHelp();
            return true;
        }
        if (page == Page.Oscar)
        {
            if (k is KeyCode.Escape or KeyCode.Back) page = Page.Manor;
            return true;
        }
        if (InCandyResidentInfo)
        {
            if (k is KeyCode.Escape or KeyCode.Back or KeyCode.Space or KeyCode.Return) CloseCandyResidentInfo();
            return true;
        }
        if (page == Page.ArcadeRoom) { KeyArcadeRoom(k); return true; }
        if (page == Page.Achievements) { if (achievements.Key(k, Game)) CloseAchievements(); return true; }
        if (page == Page.FreeShells)
        {
            if (k is KeyCode.Escape or KeyCode.Back) CloseFreeShells();
            return true;
        }
        if (page is Page.LevelUp or Page.LeleGift) return true;
        if (page == Page.Painting) { painting!.Key(k); FinishPaintingInput(); return true; }
        if (page == Page.WashRoom) { WashRoomKey(k); return true; }
        if (page == Page.Studio) { FinishStudio(studio.Key(k, Game)); return true; }
        if (page == Page.Divine) { KeyDivine(k); return true; }
        switch (page)
        {
            case Page.Visits:
                if (visits.Key(k, Game, CurrentTime)) CloseVisits();
                return true;
            case Page.Games:
                if (k == KeyCode.Escape) page = Page.Manor;
                if (k is KeyCode.Return or KeyCode.Space) EnterMenuGame(menuGame);
                if (k == (KeyCode)'F') EnterMenuGame(0);
                if (k == (KeyCode)'C') EnterMenuGame(1);
                if (k is KeyCode.Next or KeyCode.Prior or KeyCode.Tab) NextGamePage();
                if (k is KeyCode.Right or KeyCode.Left) menuGame = Math.Min(MenuGames.Length - 1, menuGame ^ 1);
                if (k is KeyCode.Up or KeyCode.Down) menuGame = Math.Min(MenuGames.Length - 1, menuGame ^ 2);
                return true;
            case Page.Bugs:
            case Page.Mining:
            case Page.Plow:
                if (k == KeyCode.Escape) board!.Back();
                if (k is KeyCode.Return or KeyCode.Space) board!.Confirm();
                if (k == KeyCode.Left) board!.ChooseRelative(-1);
                if (k == KeyCode.Right) board!.ChooseRelative(1);
                return true;
            case Page.CutFruit:
                if (k == KeyCode.Escape) cutFruit!.Back();
                if (k is KeyCode.Return or KeyCode.Space) cutFruit!.Confirm();
                if (k == KeyCode.Left) cutFruit!.ChooseRelative(-1);
                if (k == KeyCode.Right) cutFruit!.ChooseRelative(1);
                return true;
            case Page.Story:
                if (journalView!.Key(k)) CloseJournal(); else PlayStoryTrack(Journal.PlaybackMusic);
                return true;
            case Page.Campaign:
                CampaignInput(campaignView!.Key(k));
                return true;
            case Page.Shop:
                if (store.Key(k, Game, CurrentTime)) CloseStore();
                else store.SyncPrompt(Game);
                return true;
            case Page.Fishing:
                if (fishing!.Navigate(k)) return true;
                if (k is KeyCode.Escape or KeyCode.Back) fishing.Back();
                if (k is KeyCode.Return or KeyCode.Space) fishing!.Confirm();
                return true;
            case Page.Tasks:
                ApplyQuestControl(() => questBook!.Key(k, Game, CurrentTime, estate == Estate.Home));
                return true;
            case Page.ActivityCenter:
                long before = Game.Revision;
                ActivityAction(activityCenter!.Key(k,Game,CurrentTime),before);
                return true;
            default: return false;
        }
    }

    private void OpenFruitGame()
    {
        using var metadata = new MemoryStream(content.Data("CutFruit_data"), false);
        cutFruit = CutFruitGame.Load(metadata, content.Arcade.Get("CutFruit_sheet"), FruitRoundSeed, Game.Level);
        cutFruit.Practice = arcadePractice;
        cutFruit.ArcadeUi = new TimedArcadeUi(content);
        if (Audio != null && (!MusicMuted || !SoundMuted))
        {
            music?.Value.Pause();
            cutFruitAudio = CutFruitAudio.Load(Resources, cutFruit);
            cutFruitAudio.Play();
        }
        fruitStarted = false;
        page = Page.CutFruit;
    }
}
