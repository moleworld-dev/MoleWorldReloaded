using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.UI.Controls;
using WindEngine.UI.Input;
using WindEngine.UI.Layout;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private MiniGameSoundBank? divineAudio;
    private bool divineRevealed, divineClaimed, divineExitOpen;
    private readonly List<DivinePrize> lastDivinePrizes = [];
    private readonly Stack<int> divinePlacementQueue = [];
    private bool HasDivineDecorations => divineClaimed && lastDivinePrizes.Any(prize => prize.Id > 1000);
    private Rect DivineBack
    {
        get { Rect view = ScreenControlsViewport; return new(view.X + view.Width - 157, 24, 126, 53); }
    }
    private static readonly Rect DivineStart = new(365, 630, 293, 89);
    private static readonly Rect DivineKeep = new(225, 651, 265, 61);
    private static readonly Rect DivineNext = new(535, 651, 265, 61);
    private static readonly Color DivineCream = new(255, 245, 216);

    private sealed class DivineButton(Func<UiPointerEvent, bool> ownsPointer, bool crystal) : UiButtonNode
    {
        internal Action<DrawingContext, Rect>? Paint { get; init; }
        protected override bool OnPointerEvent(UiInputRouter router, UiPointerEvent e)
        {
            if (e.Button == UiPointerButton.Secondary || !ownsPointer(e)) return false;
            if (crystal && e.Phase is UiPointerPhase.Down or UiPointerPhase.Up)
            {
                var center = GetAbsoluteBounds().Center;
                float dx = e.Position.X - center.X, dy = e.Position.Y - center.Y;
                if (dx * dx + dy * dy >= 128 * 128)
                    return e.Phase == UiPointerPhase.Up &&
                        base.OnPointerEvent(router, e with { Phase = UiPointerPhase.Cancel });
            }
            return base.OnPointerEvent(router, e);
        }

        protected override void DrawSelf(DrawingContext graphics)
        {
            var area = GetAbsoluteBounds().ToRect();
            Paint?.Invoke(graphics, area);
            if (IsFocusVisible)
            {
                graphics.SetColor(DivineCream);
                graphics.DrawRect(area.X - 2, area.Y - 2, area.Width + 4, area.Height + 4);
            }
        }
    }

    private int DivineControlsVariant => HashCode.Combine(Game.DivineRound, divineRevealed, divineClaimed, divineExitOpen,
        HashCode.Combine(DivineIsAnimating, DivineGuideOpen),
        HashCode.Combine(Game.DivineRewardId, Game.DivineConsolation.HasValue), HasDivineDecorations,
        Game.DivineRound == 0 ? Game.CanBeginDivine(CurrentTime) : Game.CanRetryDivine);
    private bool DivineInputBlocked => DivineIsAnimating || DivineGuideOpen;

    private void OpenDivine()
    {
        divineClaimed = divineExitOpen = false;
        DivineIsAnimating = false;
        lastDivinePrizes.Clear();
        divinePlacementQueue.Clear();
        // An already-paid draw is recovered from the manor save without consuming a second entry.
        divineRevealed = Game.DivineRound != 0;
        if (Audio != null && (!MusicMuted || !SoundMuted))
        {
            music?.Value.Pause();
            divineAudio = new MiniGameSoundBank(Resources, "DivineMusic", [(37, "DivineSound37"), (120, "DivineSound120")]);
            divineAudio.Play();
        }
        page = Page.Divine;
        OpenDivinePresentation();
    }

    private void BackDivine()
    {
        if (DivineInputBlocked) return;
        if (Game.DivineRound == 0) { CloseDivine(); return; }
        divineExitOpen = !divineExitOpen;
    }

    private void ConfirmDivine()
    {
        if (DivineInputBlocked) return;
        if (divineExitOpen) CloseDivine();
        else DivineAction();
    }

    private void MoreDivine()
    {
        if (DivineInputBlocked) return;
        if (divineExitOpen)
        {
            if (Game.AbandonDivine()) SaveProgress();
            CloseDivine();
        }
        else if (divineClaimed) PlaceDivinePrize();
        else DivineAction(true);
    }

    private void PlaceDivinePrize()
    {
        if (!HasDivineDecorations) return;
        // VillageMenuLayer.onAddAllDivineGifts starts at the last reward drawn.
        foreach (var prize in lastDivinePrizes)
            if (prize.Id > 1000)
                for (int copy = 0; copy < prize.Count; copy++) divinePlacementQueue.Push(prize.Id);
        divineFromCaribbean = false;
        CloseDivine();
        BeginNextDivinePlacement();
    }

    private bool BeginNextDivinePlacement()
    {
        while (divinePlacementQueue.TryPop(out int id))
        {
            var stock = Game.GetStoredStacks().FirstOrDefault(row => row.Id == id && row.Grade == 0);
            if (stock.Id == 0) continue;
            BeginStockPlacement(stock);
            editHint = content.Format($"摆放{ManorCatalog.Default.FindItem(id)!.Name}，点绿勾确认。返回可将余下礼物留在仓库。");
            return true;
        }
        return false;
    }
    private void CloseDivine()
    {
        divineAudio?.Dispose();
        divineAudio = null;
        page = divineFromCaribbean ? Page.Caribbean : Page.Manor;
        divineFromCaribbean=false;
        if (!MusicMuted) music?.Value.Resume();
    }

    private void BuildDivineControls()
    {
        if (DivineInputBlocked) return;
        int round = Game.DivineRound;
        bool keeping = !divineClaimed && round > 0 && divineRevealed;
        bool blocked = keeping && Game.DivineBlocked;
        bool recovering = blocked && Game.DivineConsolation == null;
        bool placement = HasDivineDecorations;
        string label = divineExitOpen ? "稍后继续" : divineClaimed ? "完成" : recovering ? "随机保留一件" :
            blocked ? "领取保底礼物" : keeping ? "保留全部礼物" :
            round > 0 ? content.Format($"触碰水晶球 · {round}/{FarmGame.DivineMaxRounds}") : "开始占卜";
        bool enabled = divineClaimed || round > 0 || Game.CanBeginDivine(CurrentTime);
        bool crystal = !divineExitOpen && !divineClaimed && round > 0 && !divineRevealed;
        Rect primaryArea = crystal ? new(DivineFocusX - 128, DivineFocusY - 128, 256, 256) :
            keeping || placement || divineExitOpen ? DivineKeep : DivineStart;
        string? primaryArt = divineExitOpen ? null : divineClaimed || blocked && !recovering ? "DivineConfirm" :
            recovering ? "DivineKeepRandom" : keeping ? "DivineKeepAll" : null;
        bool entry = !divineClaimed && round == 0 && !divineExitOpen;
        string entryArt = Game.IsDailyDivineFree(CurrentTime) ? "DivineFree" : "DivineStart";
        var primary = Add(primaryArea, label, ConfirmDivine, enabled, crystal, entry ? entryArt : null, primaryArt);
        Add(DivineBack, divineExitOpen ? "取消" : "返回", BackDivine, background: "DivineClose");
        if (divineExitOpen || placement || recovering || keeping && !blocked && round < FarmGame.DivineMaxRounds)
        {
            string extra = divineExitOpen ? "放弃奖励" : placement ? "摆放装饰" :
                recovering ? content.Format($"花 {Game.DivineRetryCost} 个贝壳重试") : "继续占卜";
            var more = Add(DivineNext, extra, MoreDivine, divineExitOpen || !recovering || Game.CanRetryDivine,
                captionArt: keeping && !recovering && !divineExitOpen ? "DivineContinue" : null);
            if (more.Enabled)
            {
                primary.Navigation.Right = more;
                more.Navigation.Left = primary;
            }
        }
        dialogButtons.Navigation.DefaultFocus = enabled ? primary : null;

        UiButtonNode Add(Rect bounds, string name, Action action, bool available = true, bool crystal = false,
            string? background = null, string? captionArt = null)
        {
            var button = new DivineButton(OwnsDialogPointer, crystal)
            {
                Layout = UiLayoutSpec.Absolute(bounds.X - dialogViewport.X, bounds.Y - dialogViewport.Y, bounds.Width, bounds.Height),
                AccessibleName = content.Text(name),
                Paint = crystal ? null : (g, area) => DrawDivineButton(g, area, name, available, background, captionArt),
                Enabled = available,
                Focusable = true,
                Activated = _ => queuedDialogAction = action
            };
            dialogButtons.AddChild(button);
            return button;
        }
    }

    private void DrawDivineButton(DrawingContext g, Rect area, string label, bool enabled, string? background, string? captionArt)
    {
        var skin = content.Picture(background ?? "DivineActionBoard");
        float scale = Math.Min(1f, Math.Min((float)area.Width / skin.Width, (float)area.Height / skin.Height));
        int w = (int)Math.Round(skin.Width * scale), h = (int)Math.Round(skin.Height * scale);
        int x = area.X + (area.Width - w) / 2, y = area.Y + (area.Height - h) / 2;
        g.PushState();
        g.SetColorizeImages(!enabled);
        if (!enabled) g.SetColor(new Color(170, 170, 170, 230));
        g.DrawImage(skin, x, y, w, h);
        if (background == "DivineStart")
            g.DrawImage(content.Picture(Game.RewardTickets > 0 ? "DivineTicket" : "DivineShell"), x + 178, y + 23, 40, 40);
        else if (captionArt != null)
        {
            var art = content.Picture(captionArt);
            g.DrawImage(art, area.X + (area.Width - art.Width) / 2, area.Y + (area.Height - art.Height) / 2);
        }
        else if (background == null)
            hud.Text(g, label, area.X + (area.Width - hud.TextWidth(label, 21)) / 2, area.Y + (area.Height - 24) / 2,
                21, enabled ? new Color(96, 39, 15) : new Color(95, 81, 65));
        g.PopState();
    }

    private static string DivinePrizeName(int id) => id switch
    {
        701 => "摩尔豆",
        702 => "经验",
        704 => "超级贝壳",
        705 => "占卜券",
        709 or 710 or 711 => ManorCoupons.All.First(coupon => coupon.Id == FarmGame.DivineCoupon(id)).Name,
        _ => ManorCatalog.Default.FindItem(id)!.Name
    };

    private void DrawDivinePrize(DrawingContext g, DivinePrize prize, int x, int y, int size)
    {
        if (prize.Id == 700)
        {
            var kula = content.Picture("DivineKula");
            int w = kula.Width * size / kula.Height;
            g.DrawImage(kula, x - w / 2, y - size / 2, w, size);
        }
        else if (FarmGame.DivineCoupon(prize.Id) is > 0 and var coupon)
            content.DrawCoupon(g, coupon, new(x - size / 2, y - size / 2, size, size));
        else if (DivineBalancePicture(prize.Id) is { } icon)
            g.DrawImage(content.Picture(icon), x - size / 2, y - size / 2, size, size);
        else if ((content.Catalog.Icon(prize.Id) ?? content.Catalog.World(prize.Id)) is { } art)
            art.Fit(g, content, new(x - size / 2, y - size / 2, size, size));
        else hud.Text(g, "礼", x - 11, y - 12, 22, DivineCream);
    }

    private static string? DivineBalancePicture(int id) => id switch
    {
        701 => "DivineCoin", 702 => "DivineXp", 704 => "DivineShell",
        705 => "DivineTicket",
        _ => null
    };

    private void DivineAction(bool next = false)
    {
        if (divineClaimed) { CloseDivine(); return; }
        if (Game.DivineRound == 0)
        {
            if (!Game.BeginDivine(CurrentTime)) return;
            divineAudio?.Effect(37);
            AwaitDivineTouch();
        }
        else if (!divineRevealed)
        {
            divineMotionStart = animationTime;
            DivineIsAnimating = true;
            divineAudio?.Effect(120);
            return;
        }
        else if (Game.DivineBlocked && Game.DivineConsolation == null)
        {
            if (next)
            {
                if (!Game.RetryDivine()) return;
                AwaitDivineTouch();
            }
            else
            {
                if (!Game.ChooseDivineConsolation()) return;
            }
            divineAudio?.Effect(37);
        }
        else if (next)
        {
            if (!Game.ContinueDivine()) return;
            divineAudio?.Effect(37);
            AwaitDivineTouch();
        }
        else
        {
            if (Game.DivineConsolation is { } consolation) lastDivinePrizes.Add(consolation);
            else lastDivinePrizes.AddRange(Game.DivineRewards);
            if (!Game.ClaimDivine()) { lastDivinePrizes.Clear(); return; }
            divineAudio?.Effect(37);
            divineClaimed = true;
        }
        SaveProgress();
    }

    private void KeyDivine(KeyCode key)
    {
        if (key is KeyCode.Escape or KeyCode.Back) BackDivine();
    }

    private void DrawDivine(DrawingContext g)
    {
        void Caption(string label)
        {
            int w = hud.TextWidth(label, 26) + 42;
            g.SetColor(new Color(57, 31, 83, 216));
            g.FillRect((1024 - w) / 2, 580, w, 47);
            hud.Text(g, label, (1024 - w) / 2 + 21, 586, 26, DivineCream);
        }
        var prizes = divineClaimed ? (IReadOnlyList<DivinePrize>)lastDivinePrizes : Game.DivineRewards;
        DrawDivineStage(g, prizes);
        if (divineClaimed)
        {
            Caption(HasDivineDecorations ? content.Format($"已领取 {prizes.Count} 份礼物，装饰已入仓") : content.Format($"已领取 {prizes.Count} 份礼物"));
        }
        else if (Game.DivineRound == 0)
        {
            bool free = Game.IsDailyDivineFree(CurrentTime);
            string entry = free ? "今日首次免费" : Game.RewardTickets > 0 ? "本次使用 1 张占卜券"
                : Game.BonusCurrency > 0 ? "本次使用 1 个超级贝壳" : "需要 1 张占卜券或 1 个超级贝壳";
            Caption(entry);
        }
        else if (!divineRevealed)
        {
            ManorHud.ShadeViewport(g, new(20, 20, 20, 200));
            DrawDivineCrystalBoard(g);
        }
        else
        {
            if (!Game.DivineBlocked)
            {
                var prize = new DivinePrize(Game.DivineRewardId, Game.DivineRewardCount);
                Caption($"{DivinePrizeName(prize.Id)} ×{prize.Count}");
            }
            else
            {
                ManorHud.ShadeViewport(g, new(20, 20, 20, 200));
                var board = content.Picture("DivineCrystalBoard");
                g.DrawImage(board, (Width - board.Width) / 2, (Height - board.Height) / 2);
                if (Game.DivineConsolation is {} kept)
                {
                    hud.Wrap(g, "恭喜你，水晶球的玄力给你到来了好运，你获得了：", new(285, 210, 465, 100), 25, DivineCream);
                    DrawDivinePrize(g, kept, 512, 402, 125);
                    Caption($"{DivinePrizeName(kept.Id)} ×{kept.Count}");
                }
                else
                {
                    DrawDivinePrize(g, new(700, 0), 270, Height / 2, 185);
                    hud.Wrap(g, "乌云遮蔽了我的双眼，哪怕是凭借水晶球的玄力也未能穿过这层层迷雾看清你的前程。请稍后再来试试！",
                        new(354, 292, 405, 185), 24, DivineCream);
                    Caption(Game.CanRetryDivine ? "可重试本轮，或随机保留一件先前礼物" : "贝壳不足，可随机保留一件先前礼物");
                }
            }
        }
        if (divineExitOpen)
        {
            ManorHud.ShadeViewport(g, new(24, 12, 42, 196));
            Caption("离开后可以继续本轮，也可以放弃已抽到的奖励。");
        }
        DrawDivineGuide(g);
    }
}
