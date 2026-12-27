using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Input;

namespace MoleWorld.Client.Tasks;

internal sealed partial class SpringPoemView(bool replay, bool english)
{
    private static readonly Rect Rules = new(56, 134, 96, 127), CloseRules = new(803, 74, 77, 102);
    private static readonly Rect Previous = new(365, 536, 37, 42), Next = new(431, 536, 37, 42);
    private static readonly Rect Claim = new(492, 638, 134, 48), Play = new(737, 627, 99, 99);
    private static readonly Rect Divine = new(703, 255, 130, 44);
    private readonly Rect exchange = english ? new(777, 350, 72, 42) : new(703, 346, 130, 44);
    private static readonly string[] Chapters = ["Alice", "Spring", "Sky"];
    private static readonly string[] Titles = ["献给爱丽丝", "春日", "天空之城"];
    private int chapter;
    private bool rulesOpen, prize;
    private int pendingNote = -1;
    internal int Chapter => chapter;
    internal bool Playing { get; set; }
    internal ResidentMessageBox? Prompt { get; private set; }
    internal object ControlState(FarmGame game) =>
        (chapter, rulesOpen, prize, Playing, Prompt, game.SpringStage, game.SpringNotes);
    private int Last(FarmGame game) => replay ? Math.Min(Chapters.Length - 1, game.SpringStage) : Chapters.Length - 1;
    internal bool CanPlay(FarmGame game) => replay && !Playing && game.SpringCanPlay(chapter);
    private bool CanClaim(FarmGame game) => replay && chapter == game.SpringStage && game.SpringCanPlay(chapter);

    internal int ApplyNotes(FarmGame game)
    {
        if (!replay) return 0;
        int used = game.OpenSpringPoem();
        if (used == 0) return 0;
        Turn(game.SpringStage, game);
        if (CanClaim(game)) prize = true;
        else Prompt = ResidentMessageBox.Notice(game.FormatMessage($"《{Titles[chapter]}》乐章中已经有新的音符了哦！"));
        return used;
    }

    private void RequestNote(FarmGame game, int i)
    {
        if (chapter != game.SpringStage || game.SpringFilled(chapter, i) || Prompt != null) return;
        pendingNote = i;
        int price = SpringPoem.Chapters[chapter].Price(i);
        Prompt = ResidentMessageBox.Confirm(game.FormatMessage($"可以直接花费{price}贝壳购买该音符，确认购买吗？"));
    }

    internal QuestBookAction AnswerPrompt(bool accepted, FarmGame game)
    {
        int position = pendingNote;
        pendingNote = -1;
        Prompt = null;
        if (!accepted || position < 0 || chapter != game.SpringStage || game.SpringFilled(chapter, position))
            return QuestBookAction.None;
        // SpringPoemPageLayer.update: (0x1f0b20) shows a type-six notice on the score.
        int price = SpringPoem.Chapters[chapter].Price(position);
        if (!game.BuySpringNote(chapter, position) && game.BonusCurrency < price)
            Prompt = ResidentMessageBox.Notice(game.FormatMessage($"花{price}贝壳就能马上获得一个音符,你的贝壳不足哦！"));
        return QuestBookAction.None;
    }

    private void Turn(int to, FarmGame game)
    {
        int next = Math.Clamp(to, 0, Last(game));
        if (chapter != next) Playing = false;
        chapter = next;
    }

    private QuestBookAction Place(FarmGame game, Action close)
    {
        if (!CanClaim(game) || !game.BeginSpringPlacement(chapter)) return QuestBookAction.None;
        close();
        return QuestBookAction.PlaceGift;
    }

    private QuestBookAction Visit(QuestBookAction destination)
    {
        rulesOpen = false;
        Playing = false;
        return destination;
    }

    internal IEnumerable<QuestControl> Controls(FarmGame game, Action close)
    {
        if (Prompt != null) yield break;
        if (prize)
        {
            yield return new(new(0, 0, 1024, 768), "领取奖励", () => Place(game, close));
            yield break;
        }
        if (rulesOpen)
        {
            yield return QuestControl.Command(CloseRules, "关闭规则", () => rulesOpen = false);
            if (replay)
            {
                yield return new(Divine, "占卜屋", () => Visit(QuestBookAction.OpenFestivalDivine));
                yield return new(exchange, "拉姆家园", () => Visit(QuestBookAction.OpenSpringExchange));
            }
            yield break;
        }
        yield return QuestControl.Command(QuestBulletin.Back, "返回活动日历", close);
        yield return QuestControl.Command(Rules, "活动规则", () => rulesOpen = true);
        if (chapter > 0) yield return QuestControl.Command(Previous, "上一章", () => Turn(chapter - 1, game));
        if (chapter < Last(game)) yield return QuestControl.Command(Next, "下一章", () => Turn(chapter + 1, game));
        if (CanPlay(game)) yield return new(Play, "播放", () => QuestBookAction.PlaySpring);
        if (CanClaim(game)) yield return new(Claim, "领取奖励", () => Place(game, close));
        if (!replay || chapter != game.SpringStage) yield break;
        for (int i = 0; i < Notes[chapter].Length; i++)
        {
            if (game.SpringFilled(chapter, i)) continue;
            int index = i;
            yield return QuestControl.Command(Notes[chapter][i].Add, "购买音符", () => RequestNote(game, index));
        }
    }

    internal QuestBookAction Key(KeyCode key, FarmGame game, Action close)
    {
        if (Prompt != null) return QuestBookAction.None;
        if (key is KeyCode.Escape or KeyCode.Back)
        {
            if (prize) prize = false;
            else if (rulesOpen) rulesOpen = false;
            else close();
        }
        else if (prize && key is KeyCode.Return or KeyCode.Space) return Place(game, close);
        else if (!rulesOpen && !prize)
        {
            if (key == KeyCode.Left) Turn(chapter - 1, game);
            if (key == KeyCode.Right) Turn(chapter + 1, game);
            if (key == KeyCode.Space && CanPlay(game)) return QuestBookAction.PlaySpring;
            if (key is KeyCode.Space or KeyCode.Return) rulesOpen = true;
        }
        return QuestBookAction.None;
    }
}
