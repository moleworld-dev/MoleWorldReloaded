using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Story;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Regions;

internal sealed class IslandStoryProgress
{
    public int LastQuestChapter { get; set; }
    public bool ReadLevelChapter { get; set; }
    public int Chapter { get; set; }
    public int Line { get; set; }
}

internal sealed partial class IslandSave
{
    public IslandStoryProgress? Story { get; set; }
}

internal sealed class GoldenIslandStory
{
    private readonly GoldenIslandGame game;
    private readonly StoryJournal reader;
    private readonly StoryJournalView view;
    private readonly (int Quest, int Chapter)[] awards;
    private readonly StoryChapter levelChapter;
    private readonly IslandStoryProgress progress;

    internal GoldenIslandStory(GoldenIslandGame game, StoryJournal journal, bool firstVisit)
    {
        this.game = game;
        reader = journal.ForkReader();
        view = new(reader, campaign: true);
        awards = journal.Quests.Where(q => q.Series == "holiday" && q.Rules.ContainsKey("story"))
            .OrderBy(q => q.Id).Select(q => (q.Id, int.Parse(q.Rules["story"]))).ToArray();
        levelChapter = journal.Chapters.Single(c => c.Series == "holiday" && c.Level > 0);

        progress = game.State.Story ??= firstVisit ? new() : Migrate();
        if (progress.Chapter != 0 && reader.SelectChapter("holiday", progress.Chapter))
        {
            progress.Line = Math.Clamp(progress.Line, 0, reader.StepCount - 1);
            for (int i = 0; i < progress.Line; i++) reader.Next();
        }
        else
        {
            progress.Chapter = 0;
            Refresh();
        }
    }

    private int CompletedQuest => !game.State.HasCollected ? 0 :
        !game.State.CactusQuestDone ? 1 : game.State.NextQuest - 1;

    // Existing island saves have already landed and received their earlier quest awards.
    private IslandStoryProgress Migrate()
    {
        int last = awards.Where(a => a.Quest <= CompletedQuest).Select(a => a.Chapter).DefaultIfEmpty(1).Max();
        return new() { LastQuestChapter = last, ReadLevelChapter = last > levelChapter.Id };
    }

    internal bool IsReading => progress.Chapter != 0;

    internal void Refresh()
    {
        if (IsReading) return;
        int next;
        if (progress.LastQuestChapter == 0) next = 1;
        // The native table supplies level 30 but no island quest supplies the additional
        // take_level checked by isQuestClear:. Offline, reading chapter 24 opens this gate.
        else if (!progress.ReadLevelChapter && progress.LastQuestChapter >= levelChapter.Id - 1 &&
            game.Level >= levelChapter.Level) next = levelChapter.Id;
        else next = NextQuestChapter();
        if (next == 0 || !reader.SelectChapter("holiday", next)) return;
        progress.Chapter = next;
        progress.Line = 0;
    }

    private int NextQuestChapter()
    {
        int completed = CompletedQuest;
        foreach (var (quest, chapter) in awards)
        {
            if (quest > completed) break;
            if (chapter > progress.LastQuestChapter) return chapter;
        }
        return 0;
    }

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent content) => view.Draw(g, hud, content);
    internal void Tap(Vector2 p) => Advance(view.Advance());
    internal void Key(KeyCode key) => Advance(view.Key(key));

    private void Advance(bool finished)
    {
        if (!finished) { progress.Line = reader.StepIndex; return; }
        if (progress.Chapter == levelChapter.Id) progress.ReadLevelChapter = true;
        else progress.LastQuestChapter = progress.Chapter;
        progress.Chapter = 0;
        progress.Line = 0;
        Refresh();
    }
}
