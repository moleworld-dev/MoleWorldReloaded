using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using System.Globalization;
using System.Text.Json;
using MoleWorld.Client.Residents;
using MoleWorld.Client.Story;
using MoleWorld.Client.Tasks;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private readonly StoryJournal branJournal;
    private Rect? constructionStar;
    private int displayedReturn, automaticOffer, branQuest;
    private ResidentMessageBox? workPrompt;
    private enum WorkPrompt { Speed, NeedWorkers, NeedShells }
    private WorkPrompt promptAction;
    private long confirmedWorkDeadline;
    internal bool InBranQuest => branQuest != 0;
    private static readonly Rect WorkQuick = QuestDialog.At(IpadUi.QuestUseVipButton, 132, 104);

    internal Rect? IslandNpcPrompt(int npc)
    {
        if (!HasNpcPrompt(npc)) return null;
        var resident = motion.Residents.Single(r => r.Id == npc);
        return IslandNpcPrompt(resident, motion.ResidentPose(resident, animation), content.Picture("HudQuest"));
    }

    private Rect IslandNpcPrompt(ResortResident resident, NpcPose pose, Image image)
    {
        Vector2 anchor = pose.PromptAnchor(resident.Position - camera);
        double elapsed = animation - (resident.PromptStarted ?? animation);
        return NpcPrompt.Bounds(NpcPrompt.Center(anchor, image, elapsed), image);
    }

    internal Vector2 IslandResidentTouchPoint(int npc)
    {
        var resident = motion.Residents.Single(r => r.Id == npc);
        return motion.ResidentPose(resident, animation).TouchCenter(resident.Position - camera);
    }

    private bool HasNpcPrompt(int id) => id switch
    {
        101 => branJournal.FindQuest("holiday", game.BranQuestId) != null,
        96 => game.CurrentDaily != null,
        104 => game.HasIslandWarehouse && game.WarehouseStock.Any(row => row.Value > 0 && game.IslandReclaimPrice(row.Key) > 0),
        _ => false
    };

    private void DrawIslandNpcPrompt(DrawingContext g, ResortResident resident, NpcPose pose)
    {
        if (!HasNpcPrompt(resident.Id)) return;
        var image = content.Picture("HudQuest");
        var area = IslandNpcPrompt(resident, pose, image);
        g.DrawImage(image, area.X, area.Y, area.Width, area.Height);
    }

    private bool TryOpenNpcInteraction(int npc)
    {
        if (npc == 96) { OpenIslandDaily(); return true; }
        if (!HasNpcPrompt(npc)) return false;
        if (npc == 104) ShowIslandWarehouse(IslandWarehousePage.Sale);
        else OpenBranQuest();
        return true;
    }

    private void OpenBranQuest()
    {
        if (branJournal.FindQuest("holiday", game.BranQuestId) == null) return;
        game.Cancel();
        ledgerOpen = false;
        branQuest = game.BranQuestId;
        automaticOffer = branQuest;
        workPrompt = null;
    }

    private void UpdateBranQuest()
    {
        int id = game.BranQuestId;
        int pending = game.ReadyBranQuest;
        if (pending != 0 && pending != displayedReturn)
        {
            // A receipt can interrupt an active sale/recruitment panel or pause a repeat purchase.
            // Keep the selected preview so the player can resume after the reward and story.
            if (!ShowingMap && !InBranQuest && !InApartment && !InRestaurant && openShop == null &&
                !(editMode && editSource == IslandEditSource.Store && editNotice == null)) return;
            displayedReturn = pending;
            InApartment = false; apartmentDialog = null;
            InRestaurant = false; houseDialog = null;
            DismissShop();
            OpenBranQuest();
        }
        else if (ShowingMap && pending == 0 && !game.BranAccepted && automaticOffer != id &&
            branJournal.FindQuest("holiday", id)?.Rules.GetValueOrDefault("is_active") == "1")
            OpenBranQuest();
    }


    private string WorkString(string key) => content.Strings("IslandDispatchStrings")[key];

    // 3289b0, 3403f8, 36b950 and 366b14 all test the same five-shell
    // threshold. gotoBuyMole looks up 19001 in the current scene (261440).
    // propertyHV.dat has no such row, so this prompt cannot open an apartment.
    private ResidentMessageBox IslandStaffShortage() => game.State.Potatoes < 5
        ? ResidentMessageBox.ForStaffShortage()
        : ResidentMessageBox.Notice(WorkString("MOLE_SHORTAGE_HINT"));

    private void DrawBranQuest(DrawingContext g, ManorHud hud)
    {
        if (promptAction == WorkPrompt.NeedWorkers && workPrompt != null)
        {
            // NewSceneQuestLayer.accept closes the quest before testing workers.
            ManorHud.ShadeViewport(g, new Color(0, 0, 0, 115));
            workPrompt.Draw(g, hud, content);
            return;
        }
        if (branJournal.FindQuest("holiday", branQuest) is not {} text) return;
        bool returned = game.ReadyBranQuest == branQuest;
        bool working = game.State.DispatchQuest == branQuest && game.State.DispatchReady > 0;
        long remain = Math.Max(0, game.State.DispatchReady - Now());
        string timer = !working ? "" : ManorApp.FormatRemainingTime((int)Math.Clamp(remain, 0, int.MaxValue), WorkString("TIME_LEFT"));
        if (!returned && game.BranAccepted && game.BranRemaining > 0)
            timer = content.Format($"剩余数量: x{game.BranRemaining}");
        QuestDialog.Draw(g, hud, content, text.Speaker, returned ? WorkString("MISSION_COMPLETE") : text.Title,
            returned ? text.Completion : text.Offer, returned ? "" : text.Hint, timer);
        if (working)
        {
            QuestDialog.Image(g, content, "FieldQuick", IpadUi.QuestUseVipButton);
            int price = game.BranWorkShells(Now());
            var digits = content.Picture("IslandDispatchDigits");
            int x = IpadUi.QuestUseCount.X - (price >= 10 ? 12 : 0);
            foreach (char ch in price.ToString(CultureInfo.InvariantCulture))
            {
                int i = ch - '0', cols = digits.Width / 24;
                g.DrawImage(digits, new Rect(x, 768-IpadUi.QuestUseCount.Y-24, 24,24),
                    new Rect(i % cols*24, i / cols*24,24,24));
                x += 24;
            }
        }
        else if (returned || !game.BranAccepted) DrawBranRewards(g, text);
        if (!working && !returned && game.CurrentQuest?.Kind == "work")
        {
            QuestDialog.Image(g, content, "QuestDispatch", IpadUi.QuestSendButton);
            QuestDialog.Image(g, content, "QuestLater", IpadUi.QuestLaterButton);
        }
        else QuestDialog.Image(g, content, "QuestConfirm", IpadUi.QuestOkButton);
        workPrompt?.Draw(g, hud, content);
    }

    private void DrawBranRewards(DrawingContext g, StoryQuest text)
    {
        int Read(string key) => int.TryParse(text.Rules.GetValueOrDefault(key), out int n) ? n : 0;
        int xp = Read("rew_exp"), shells = Read("rew_potato"), value = Read("rew_buildvalue");
        bool hasShells = shells is > 0 and <= 1000;
        int count = (xp > 0 ? 1 : 0) + (hasShells ? 1 : 0) + (value > 0 ? 1 : 0);
        int x = count == 3 ? 355 : count == 2 ? 415 : 475;
        void Reward(string id, int amount)
        {
            QuestDialog.Image(g, content, id, new(x, 110));
            QuestDialog.Number(g, content, new(x + 20, 100), amount);
            x += 120;
        }
        if (xp > 0) Reward("QuestXp", xp);
        if (hasShells) Reward("QuestShell", shells);
        if (value <= 0) return;
        if (constructionStar == null)
        {
            using var table = JsonDocument.Parse(content.Data("IslandMedalFrames"));
            var f = table.RootElement.GetProperty("star");
            constructionStar = new(f[0].GetInt32(),f[1].GetInt32(),f[2].GetInt32(),f[3].GetInt32());
        }
        var star = constructionStar.Value;
        g.DrawImage(content.Picture("IslandMedalAtlas"), new Rect(x-star.Width/2,658-star.Height/2,star.Width,star.Height), star);
        QuestDialog.Number(g, content, new(x+20,100), value);
    }

    private void WorkConfirm()
    {
        int id = branQuest;
        if (game.ReadyBranQuest == id) game.ClaimBranQuest(id);
        else if (game.CurrentQuest is { Kind: "work" } job && job.Id == id && game.State.DispatchReady == 0 &&
            !game.StartBranWork(id, Now()))
        {
            promptAction = WorkPrompt.NeedWorkers;
            workPrompt = IslandStaffShortage();
            return;
        }
        else if (!game.BranAccepted) game.AcceptBranQuest(id, Now());
        playUi(37);
        branQuest = 0;
        if (id > 7 && id == game.BranQuestId && game.BranAccepted && game.ReadyBranQuest == 0 &&
            game.CurrentQuest is { Kind: "own" or "building", Targets.Length: > 0 } quest)
            OpenIslandStoreItem(quest.Targets[0]);
    }

    private void OfferWorkSpeed()
    {
        int price = game.BranWorkShells(Now());
        if (price <= 0) return;
        confirmedWorkDeadline = game.State.DispatchReady;
        bool enough = game.State.Potatoes >= price;
        promptAction = enough ? WorkPrompt.Speed : WorkPrompt.NeedShells;
        workPrompt = ResidentMessageBox.Confirm(WorkString(enough ? "USE_VIPGOLD_CONTENT" : "NO_VIPGOLD_CONTENT")
            .Replace("%d", price.ToString(CultureInfo.InvariantCulture)));
        playUi(37);
    }

    private void AnswerWorkPrompt(bool? answer)
    {
        if (answer == null) return;
        workPrompt = null;
        if (promptAction == WorkPrompt.NeedWorkers) { branQuest = 0; return; }
        if (answer == false) return;
        if (promptAction == WorkPrompt.Speed)
        {
            game.HurryBranWork(branQuest, confirmedWorkDeadline, Now());
            UpdateBranQuest();
        }
        else
        {
            branQuest = 0;
            OpenIslandShellStore();
        }
    }

    private bool OfferingDispatch => game.CurrentQuest?.Kind == "work" && game.State.DispatchQuest != branQuest &&
        game.ReadyBranQuest != branQuest;

    private void AddDispatchControls(Action<Rect, string, Action> add)
    {
        if (AddPromptControls(workPrompt, AnswerWorkPrompt, add)) return;
        if (game.State.DispatchQuest == branQuest) add(WorkQuick, "召回", OfferWorkSpeed);
        if (OfferingDispatch)
        {
            add(QuestDialog.Send, "派遣", WorkConfirm);
            add(QuestDialog.Later, "稍后", () => branQuest = 0);
        }
        else add(QuestDialog.Ok, "确定", WorkConfirm);
    }

    internal bool BranKey(KeyCode key)
    {
        if (!InBranQuest) return false;
        if (workPrompt != null) AnswerWorkPrompt(workPrompt.Key(key));
        else if (key is KeyCode.Back or KeyCode.Escape) branQuest = 0;
        else if (key is KeyCode.Return or KeyCode.Space) WorkConfirm();
        return true;
    }
}
