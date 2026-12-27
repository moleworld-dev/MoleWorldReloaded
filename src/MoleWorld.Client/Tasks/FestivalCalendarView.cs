using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Story;
using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client.Tasks;

internal sealed class FestivalCalendarView(StoryJournal archive, ManorContent art)
{
    private StoryJournal? reader;
    private StoryJournalView? dialogue;
    internal SpringPoemView? ActiveSpring { get; private set; }
    private AliceView? alice;
    private int selected;
    private static int SpringPoemIndex => FestivalCalendar.Stories.Length;
    private const int PageSize = 7;
    private static readonly (string Title, string Description)[] Extras =
    [
        ("春日华章", ""),
        ("爱丽丝仙境", "掷骰子穿过迷宫，收集勇气之心碎片。"),
        ("青团行动", "在拉姆家园中用艾草兑换青团。"),
        ("拉姆之春", "给拉姆浇水、捉虫和施肥，积累成长值，领取每日和累计奖励。"),
        ("筝先恐后", "点击幸运星加入一支队伍，给风筝加油。次日领取风之舞，在拉姆家园兑换庭院之门。")
    ];
    private static int LastIndex(bool mainVillage) => SpringPoemIndex + (mainVillage ? Extras.Length - 1 : 0);
    private static string Title(int index) => index < SpringPoemIndex
        ? FestivalCalendar.Stories[index].Name : Extras[index - SpringPoemIndex].Title;
    private int Start => selected / PageSize * PageSize;
    internal bool HasPrevious => Start > 0;
    internal void Previous() => selected = Math.Max(0, Start - 1);
    internal void Open(bool mainVillage) => selected = Math.Min(selected % PageSize, LastIndex(mainVillage));

    private FestivalReplay? replay;
    internal bool Reading => dialogue != null || ActiveSpring != null || alice != null || replay != null;
    internal object ControlState(FarmGame game) => (selected, ActiveSpring?.ControlState(game), alice?.ControlState(game), replay?.ControlState(game));
    internal ResidentMessageBox? Prompt => ActiveSpring?.Prompt ?? replay?.Prompt;
    internal QuestBookAction AnswerPrompt(bool accepted, FarmGame game, DateTimeOffset now)
    {
        if (ActiveSpring != null) return ActiveSpring.AnswerPrompt(accepted, game);
        replay?.Answer(accepted, game, now);
        return QuestBookAction.None;
    }

    internal StoryJournal? ActiveReader => dialogue != null ? reader : null;

    internal void DrawStory(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, DateTimeOffset now)
    {
        if (replay != null)
        {
            replay.Draw(g, hud, content, game, now);
            // The same dialog that owns the pointer must cover every replay page, including results.
            replay.Prompt?.Draw(g, hud, content);
        }
        else if (alice != null) alice.Draw(g, hud, content, game, now);
        else if (ActiveSpring != null) ActiveSpring.Draw(g, hud, content, game);
        else dialogue!.Draw(g, hud, content);
    }

    internal QuestBookAction StoryKey(KeyCode key, FarmGame game, DateTimeOffset now)
    {
        if (replay != null) return replay.Key(key, game, now, () => replay = null);
        if (alice != null) return alice.Key(key, game, now, () => alice = null);
        if (ActiveSpring != null) return ActiveSpring.Key(key, game, () => ActiveSpring = null);
        if (dialogue!.Key(key)) dialogue = null;
        return QuestBookAction.None;
    }

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, DateTimeOffset now, bool mainVillage)
    {
        DateOnly date = FestivalCalendar.LocalDate(now);
        QuestBulletin.Background(g, content, true, Start + PageSize <= LastIndex(mainVillage));
        hud.Text(g, "活动日历", 563, 181, IpadUi.QuestTopFontSize, ManorHud.Ink);
        hud.Text(g, content.Format($"{date.Year} 年 {date.Month} 月 {date.Day} 日"), 565, 235, IpadUi.QuestContentFontSize, ManorHud.Brown);
        string[] dates = ["3 月 8 日", "3 月 12 日",
            FestivalCalendar.DragonBoatDate(date.Year) is {} festival ? content.Format($"农历五月初五 · {festival.Month} 月 {festival.Day} 日") : "农历五月初五",
            "庄园 10 级开放"];
        for (int i = Start; i < Start + PageSize && i <= LastIndex(mainVillage); i++)
            QuestBulletin.Button(g, hud, content, i - Start, Title(i), selected == i);
        if (mainVillage && LastIndex(true) >= PageSize)
            hud.Text(g, $"{Start / PageSize + 1} / {LastIndex(true) / PageSize + 1}", 811, 185,
                IpadUi.QuestBottomFontSize, ManorHud.Brown);
        if (selected >= SpringPoemIndex)
        {
            var (title, description) = Extras[selected - SpringPoemIndex];
            hud.Text(g, title, 565, 320, IpadUi.QuestTopFontSize, ManorHud.Ink);
            hud.Text(g, mainVillage ? "历史活动 · 单机重温" : "历史活动 · 已结束", 565, 373, IpadUi.QuestBottomFontSize, ManorHud.Brown);
            if (description.Length > 0) hud.Wrap(g, description, new(565, 431, 305, 135), 19, ManorHud.Brown);
            return;
        }

        hud.Text(g, FestivalCalendar.Stories[selected].Name, 565, 320, IpadUi.QuestTopFontSize, ManorHud.Ink);
        hud.Text(g, dates[selected], 565, 373, IpadUi.QuestBottomFontSize, ManorHud.Brown);
        string availability = FestivalCalendar.CanRead(selected, date, game.EventOpen(ManorEvent.Club)) ?
            selected == 3 ? "可重复阅读" : "今天可以阅读" : selected == 3 ? "会员委托尚未开放" : "节日当天开放";
        hud.Text(g, availability, 565, 438, IpadUi.QuestContentFontSize, ManorHud.Brown);
        hud.Text(g, "东八区", 565, 529, IpadUi.QuestBottomFontSize, ManorHud.Brown);
    }

    internal void Read(int index, FarmGame game, DateTimeOffset now, bool mainVillage)
    {
        if (index < 0 || index > LastIndex(mainVillage)) return;
        selected = index;
        switch (index - SpringPoemIndex)
        {
            case 0:
                ActiveSpring = new(mainVillage, art.Culture == ManorLanguage.English);
                if (mainVillage) ActiveSpring.ApplyNotes(game);
                return;
            case 1:
                alice = new(!game.AliceStarted);
                game.OpenAlice(now);
                return;
            case 2:
                game.OpenGreenRice();
                replay = new GreenRiceView();
                return;
            case 3:
                game.OpenLahmSpring(now);
                replay = new LahmSpringView(art);
                return;
            case 4:
                game.OpenKiteFestival(now);
                replay = new KiteView(art, game);
                return;
        }

        if (!FestivalCalendar.CanRead(index, FestivalCalendar.LocalDate(now), game.EventOpen(ManorEvent.Club))) return;
        var entry = FestivalCalendar.Stories[index];
        reader ??= archive.ForkReader();
        if (reader.SelectChapter(entry.Series, entry.Chapter)) dialogue = new(reader, campaign: true, eventTitle: entry.Name);
    }
    internal IEnumerable<QuestControl> Controls(FarmGame game, Func<DateTimeOffset> clock, Rect viewport, bool mainVillage)
    {
        if (replay != null)
        {
            foreach (var button in replay.Controls(game, clock, () => replay = null)) yield return button;
            yield break;
        }
        if (alice != null)
        {
            foreach (var button in alice.Controls(game, clock, () => alice = null)) yield return button;
            yield break;
        }
        if (ActiveSpring != null)
        {
            foreach (var button in ActiveSpring.Controls(game, () => ActiveSpring = null)) yield return button;
            yield break;
        }
        if (dialogue != null)
        {
            yield return QuestControl.Command(viewport, "继续节庆故事", () =>
            {
                if (dialogue.Advance()) dialogue = null;
            });
            yield break;
        }
        if (Start + PageSize <= LastIndex(mainVillage))
            yield return QuestControl.Command(QuestBulletin.Next, "下一页", () => selected = Start + PageSize);
        for (int i = Start; i < Start + PageSize && i <= LastIndex(mainVillage); i++)
        {
            int index = i;
            yield return QuestControl.Command(QuestBulletin.Row(index - Start), Title(index), () => Read(index, game, clock(), mainVillage));
        }
    }
    internal void Key(KeyCode key, FarmGame game, DateTimeOffset now, bool mainVillage)
    {
        if (key == KeyCode.Right && Start + PageSize <= LastIndex(mainVillage)) selected = Start + PageSize;

        if (key == KeyCode.Up) selected = Math.Max(0, selected - 1);
        if (key == KeyCode.Down) selected = Math.Min(LastIndex(mainVillage), selected + 1);
        if (key is KeyCode.Return or KeyCode.Space) Read(selected, game, now, mainVillage);
    }
}
