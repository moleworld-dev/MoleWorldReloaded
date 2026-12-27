using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Input;

namespace MoleWorld.Client.Tasks;

internal sealed partial class AliceView(bool firstVisit)
{
    private enum Screen { Maze, Rules, Dice, Exchange, Recycle, Rest, Captured, Finished, Treasure }
    private Screen page = firstVisit ? Screen.Rules : Screen.Maze;
    private int focus;
    private string? notice;
    private long restDeadline;
    private static readonly Rect Close = new(920, 37, 69, 69);
    private static readonly Rect UseDie = new(410, 511, 222, 66);
    private static readonly Rect FindDice = new(146, 511, 222, 66);
    private static readonly Rect Acknowledge = new(276, 548, 246, 68);
    private static readonly string[] Actions = ["前进", "兑换宝藏", "骰子回收", "活动规则"];
    private const string ActionLabel = "爱丽丝仙境";
    private const string NoDice = "你没有足够的骰子哦！";

    private static Rect Choice(int index) => new(754, 291 + index * 86, 235, 72);
    private static Rect Die(int i) => new(103 + 98 * i, 303, 90, 126);
    private static Rect Offer(int i) => new(97 + i % 4 * 154, 206 + i / 4 * 153, 143, 145);
    private static Rect Recycle(int i) => new(140 + i % 3 * 176, 210 + i / 3 * 149, 167, 141);
    private int SelectedDie(FarmGame game)
    {
        if (focus >= 0) return focus + 1;
        for (int i = 1; i <= 6; i++) if (game.AliceDice(i) > 0) return i;
        return 1;
    }

    private QuestBookAction FindDie()
    {
        // On return select an available face, including a newly awarded die.
        focus = -1;
        notice = null;
        return QuestBookAction.OpenFestivalDivine;
    }

    private Screen Current(FarmGame game) => game.AliceCaught ? Screen.Captured :
        game.AliceWon ? Screen.Finished : game.AliceTreasure != null ? Screen.Treasure :
        page == Screen.Rest && game.AliceRestDeadline == 0 ? Screen.Maze : page;

    internal object ControlState(FarmGame game) =>
        (Current(game), focus, game.AlicePosition, game.AliceRestDeadline, notice, game.AliceFragments);

    private void Show(Screen screen, FarmGame game)
    {
        page = screen;
        notice = null;
        focus = 0;
        if (screen == Screen.Rest) restDeadline = game.AliceRestDeadline;
        if (screen == Screen.Dice) focus = -1;
    }

    private void Back(FarmGame game, Action exit)
    {
        switch (Current(game))
        {
            case Screen.Maze: case Screen.Treasure: exit(); return;
            case Screen.Captured: case Screen.Finished: game.ConfirmAliceNotice(); break;
        }
        Show(Screen.Maze, game);
    }

    private QuestBookAction Activate(FarmGame game, DateTimeOffset now, Action exit)
    {
        switch (Current(game))
        {
            case Screen.Maze:
                Show(focus switch
                {
                    0 => game.AliceRestLeft(now) == 0 ? Screen.Dice : Screen.Rest,
                    1 => Screen.Exchange, 2 => Screen.Recycle, _ => Screen.Rules
                }, game);
                break;
            case Screen.Rest:
                if (game.SpeedAliceRest(restDeadline, now))
                {
                    restDeadline = game.AliceRestDeadline;
                    if (restDeadline == 0) Show(Screen.Maze, game);
                    else notice = "成功使用2颗红粉之蕾，为爱丽丝恢复了一些体力！";
                }
                else notice = "你没有足够的红粉之蕾哦！在花圃上种植白百合可获取红粉之蕾！";
                break;
            case Screen.Treasure:
                game.ClaimAliceTreasure();
                Show(Screen.Maze, game);
                break;
            case Screen.Dice:
                if (!game.MoveAlice(SelectedDie(game), now)) notice = NoDice;
                else Show(Screen.Maze, game);
                break;
            case Screen.Exchange:
                bool alreadyOwned = AliceBoard.Rewards[focus].Id == AliceBoard.Heart && game.AliceHasHeart;
                if (!game.ExchangeAliceFragments(focus))
                    notice = alreadyOwned ? "你已获得\"勇气之心\"!去换取更多的奖品吧!" : "你没有足够的\"勇气之心\"碎片哦！";
                else if (game.AlicePendingItem != 0)
                {
                    exit();
                    return QuestBookAction.PlaceGift;
                }
                else notice = "勇气之心已点亮！";
                break;
            case Screen.Recycle:
                notice = game.RecycleAliceDice(focus + 1) ? "奖励已领取" : NoDice;
                break;
            default: Back(game, exit); break;
        }
        return QuestBookAction.None;
    }

    internal IEnumerable<QuestControl> Controls(FarmGame game, Func<DateTimeOffset> clock, Action exit)
    {
        yield return QuestControl.Command(Close, "返回", () => Back(game, exit));
        var current = Current(game);
        switch (current)
        {
            case Screen.Maze: case Screen.Exchange: case Screen.Recycle:
                int count = current == Screen.Maze ? Actions.Length :
                    current == Screen.Exchange ? AliceBoard.Rewards.Count : AliceBoard.Recycle.Count;
                for (int i = 0; i < count; i++)
                {
                    int index = i;
                    var rect = current == Screen.Maze ? Choice(i) : current == Screen.Exchange ? Offer(i) : Recycle(i);
                    yield return new(rect, current == Screen.Maze ? Actions[i] : "兑换", () =>
                    {
                        focus = index;
                        return Activate(game, clock(), exit);
                    });
                }
                break;
            case Screen.Dice:
                for (int i = 0; i < 6; i++)
                {
                    int index = i;
                    yield return QuestControl.Command(Die(i), "选择骰子", () => { focus = index; notice = null; });
                }
                yield return new(FindDice, "前往占卜屋", FindDie);
                yield return new(UseDie, "使用骰子", () => Activate(game, clock(), exit));
                break;
            default:
                yield return new(Acknowledge, "确定", () => Activate(game, clock(), exit));
                break;
        }
    }

    internal QuestBookAction Key(KeyCode key, FarmGame game, DateTimeOffset now, Action exit)
    {
        if (key is KeyCode.Back or KeyCode.Escape) Back(game, exit);
        else if (key is KeyCode.Return or KeyCode.Space) return Activate(game, now, exit);
        else
        {
            var current = Current(game);
            if (key == (KeyCode)'D' && current == Screen.Dice) return FindDie();
            if (current == Screen.Dice) focus = SelectedDie(game) - 1;
            var (count, columns) = current switch
            {
                Screen.Maze => (4, 1), Screen.Dice => (6, 6), Screen.Exchange => (8, 4),
                Screen.Recycle => (6, 3), _ => (0, 1)
            };
            if (count == 0) return QuestBookAction.None;
            int delta = key switch
            {
                KeyCode.Right or KeyCode.Tab => 1, KeyCode.Left => -1,
                KeyCode.Up => -columns, KeyCode.Down => columns, _ => 0
            };
            focus = (focus + count + delta) % count;
            notice = null;
        }
        return QuestBookAction.None;
    }
}
