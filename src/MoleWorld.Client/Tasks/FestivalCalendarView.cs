using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Story;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client.Tasks;

internal sealed class FestivalCalendarView(StoryJournal archive)
{
    private StoryJournal? reader;
    private StoryJournalView? dialogue;
    private SpringPoemArchiveView? springPoem;
    private int selected;
    private static int SpringPoemIndex => FestivalCalendar.Stories.Length;
    private const string SpringPoemName = "春日华章";
    internal bool Reading => dialogue != null || springPoem != null;
    internal (int Chapter, bool RulesOpen)? SpringArchiveState => springPoem?.State;
    internal StoryJournal? ActiveReader => dialogue != null ? reader : null;

    internal void DrawStory(DrawingContext g, ManorHud hud, ManorContent content)
    {
        if (springPoem != null) springPoem.Draw(g, content);
        else dialogue!.Draw(g, hud, content);
    }

    internal void StoryKey(KeyCode key)
    {
        if (springPoem != null) { if (springPoem.Key(key)) springPoem = null; }
        else if (dialogue!.Key(key)) dialogue = null;
    }

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, DateTimeOffset now)
    {
        DateOnly date = FestivalCalendar.LocalDate(now);
        QuestBulletin.Background(g, content, true, false);
        hud.Text(g, "活动日历", 563, 181, IpadUi.QuestTopFontSize, ManorHud.Ink);
        hud.Text(g, content.Format($"{date.Year} 年 {date.Month} 月 {date.Day} 日"), 565, 235, IpadUi.QuestContentFontSize, ManorHud.Brown);
        string[] dates = ["3 月 8 日", "3 月 12 日",
            FestivalCalendar.DragonBoatDate(date.Year) is {} festival ? content.Format($"农历五月初五 · {festival.Month} 月 {festival.Day} 日") : "农历五月初五",
            "庄园 10 级开放"];
        for (int i = 0; i < FestivalCalendar.Stories.Length; i++)
            QuestBulletin.Button(g, hud, content, i, FestivalCalendar.Stories[i].Name, selected == i);
        QuestBulletin.Button(g, hud, content, SpringPoemIndex, SpringPoemName, selected == SpringPoemIndex);
        if (selected == SpringPoemIndex)
        {
            hud.Text(g, SpringPoemName, 565, 320, IpadUi.QuestTopFontSize, ManorHud.Ink);
            hud.Text(g, "历史活动 · 已结束", 565, 373, IpadUi.QuestBottomFontSize, ManorHud.Brown);
            return;
        }
        hud.Text(g, FestivalCalendar.Stories[selected].Name, 565, 320, IpadUi.QuestTopFontSize, ManorHud.Ink);
        hud.Text(g, dates[selected], 565, 373, IpadUi.QuestBottomFontSize, ManorHud.Brown);
        string availability = FestivalCalendar.CanRead(selected, date, game.EventOpen(ManorEvent.Club)) ?
            selected == 3 ? "可重复阅读" : "今天可以阅读" : selected == 3 ? "会员委托尚未开放" : "节日当天开放";
        hud.Text(g, availability, 565, 438, IpadUi.QuestContentFontSize, ManorHud.Brown);
        hud.Text(g, "东八区", 565, 529, IpadUi.QuestBottomFontSize, ManorHud.Brown);
    }

    internal void Read(int index, FarmGame game, DateTimeOffset now)
    {
        selected = index;
        if (index == SpringPoemIndex) { springPoem = new(); return; }
        if (!FestivalCalendar.CanRead(index, FestivalCalendar.LocalDate(now), game.EventOpen(ManorEvent.Club))) return;
        var entry = FestivalCalendar.Stories[index];
        reader ??= archive.ForkReader();
        if (reader.SelectChapter(entry.Series, entry.Chapter)) dialogue = new(reader, campaign: true, eventTitle: entry.Name);
    }
    internal IEnumerable<QuestControl> Controls(FarmGame game, Func<DateTimeOffset> clock, Rect viewport)
    {
        if (springPoem != null)
        {
            foreach (var button in springPoem.Controls(() => springPoem = null)) yield return button;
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
        for (int i = 0; i <= SpringPoemIndex; i++)
        {
            int index = i;
            string name = index == SpringPoemIndex ? SpringPoemName : FestivalCalendar.Stories[index].Name;
            yield return QuestControl.Command(QuestBulletin.Row(index), name, () => Read(index, game, clock()));
        }
    }
    internal void Key(KeyCode key, FarmGame game, DateTimeOffset now)
    {
        if (key == KeyCode.Up) selected = Math.Max(0, selected - 1);
        if (key == KeyCode.Down) selected = Math.Min(SpringPoemIndex, selected + 1);
        if (key is KeyCode.Return or KeyCode.Space) Read(selected, game, now);
    }
}
