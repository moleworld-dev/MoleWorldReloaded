using System.Text.Json;
using System.Text.Json.Serialization;

namespace MoleWorld.Client.Story;

public sealed record StoryCharacter(string Name, string Portrait);
public sealed record StoryStep(int SourceStep, string Speaker, string Expression, string Text,
    string[] Cast, int Theme, string? Music);
public sealed record StoryChapter(string Series, int Id, int? Level, StoryStep[] Steps);

public sealed record StoryQuest(string Series, int Id, string Title, string Speaker, string Offer,
    string Hint, string ProgressHint, string Completion, Dictionary<string, string> Rules);

public sealed record JournalLine(string Speaker, string Portrait, string Text, int Theme,
    string? Music, string Backdrop, IReadOnlyList<StoryCharacter> Cast);

internal sealed record JournalData(int Format, Dictionary<string, StoryCharacter> Characters,
    StoryChapter[] Chapters, StoryQuest[] Quests);
internal sealed record StoryBookmark(int Format, string Series, int Chapter, int Step);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(JournalData))]
[JsonSerializable(typeof(StoryBookmark))]
internal partial class JournalJsonContext : JsonSerializerContext;

/// <summary>Read-only archive of the original dialogue and quest definitions.</summary>
public sealed class StoryJournal
{
    readonly JournalData data;
    readonly Dictionary<(string Series, int Id), int> chapterIndex;
    readonly Dictionary<(string Series, int Id), StoryQuest> questIndex;
    int chapter;
    int step;

    private StoryJournal(JournalData data)
    {
        this.data = data;
        chapterIndex = new(data.Chapters.Length);
        questIndex = new(data.Quests.Length);

        for (int i = 0; i < data.Chapters.Length; i++)
        {
            StoryChapter section = data.Chapters[i];
            if (section.Steps.Length == 0 || !chapterIndex.TryAdd((section.Series, section.Id), i))
                throw new InvalidDataException("剧情章节重复或为空。");

            foreach (StoryStep row in section.Steps)
            {
                if (!data.Characters.ContainsKey(row.Speaker) ||
                    Array.Exists(row.Cast, actor => !data.Characters.ContainsKey(actor)))
                    throw new InvalidDataException($"剧情人物缺失：{section.Series}/{section.Id}。");
            }
        }
        foreach (StoryQuest quest in data.Quests)
            if (!questIndex.TryAdd((quest.Series, quest.Id), quest))
                throw new InvalidDataException("任务编号重复。");
        if (!SelectChapter("farm", 1))
            throw new InvalidDataException("缺少开场剧情。");
    }

    public static StoryJournal Load(ReadOnlySpan<byte> json)
    {
        JournalData? data = JsonSerializer.Deserialize(json, JournalJsonContext.Default.JournalData);
        if (data is not { Format: 1, Chapters.Length: > 0, Characters.Count: > 0, Quests.Length: > 0 })
            throw new InvalidDataException("无法读取庄园手记。");
        return new StoryJournal(data);
    }

    public IReadOnlyList<StoryChapter> Chapters => data.Chapters;
    public IReadOnlyList<StoryQuest> Quests => data.Quests;
    public StoryChapter Chapter => data.Chapters[chapter];
    public int ChapterIndex => chapter;
    public int StepIndex => step;
    public int StepCount => Chapter.Steps.Length;
    public JournalLine Current { get; private set; } = null!;

    // Story.playStepBGM uses the backdrop. NewSceneStory.playStepBGM always selects sound 43.
    internal string? PlaybackMusic => Chapter.Series switch
    {
        "farm" => Current.Theme == 1 ? "STORY_002" : "STORY_001",
        "holiday" => "STORY_001",
        _ => Current.Music
    };

    public static string SeriesName(string series) => series switch
    {
        "farm" => "庄园",
        "holiday" => "度假村",
        "daily" => "庄园日常",
        "holidayDaily" => "度假村日常",
        "cafe" => "度假村咖啡馆",
        "time" => "庄园限时",
        "holidayTime" => "度假村限时",
        "vip" => "VIP",
        _ => series,
    };

    public StoryQuest? FindQuest(string series, int id) =>
        questIndex.GetValueOrDefault((series, id));

    public StoryCharacter? FindCharacter(string key) =>
        data.Characters.GetValueOrDefault(key);

    public bool SelectChapter(string series, int id)
    {
        if (!chapterIndex.TryGetValue((series, id), out int index))
            return false;
        return OpenChapter(index);
    }

    public bool NextChapter() => OpenChapter(chapter + 1);
    public bool PreviousChapter() => OpenChapter(chapter - 1);
    public bool Next() => SelectStep(step + 1);
    public bool Previous() => SelectStep(step - 1);

    public byte[] SaveBookmark() => JsonSerializer.SerializeToUtf8Bytes(
        new StoryBookmark(1, Chapter.Series, Chapter.Id, step + 1), JournalJsonContext.Default.StoryBookmark);

    internal StoryJournal ForkReader() => new(data);

    public bool TryRestoreBookmark(ReadOnlySpan<byte> json)
    {
        if (json.IsEmpty) return false;
        StoryBookmark? bookmark;
        try { bookmark = JsonSerializer.Deserialize(json, JournalJsonContext.Default.StoryBookmark); }
        catch (JsonException) { return false; }
        if (bookmark is not { Format: 1, Series.Length: > 0, Step: > 0 } ||
            !chapterIndex.TryGetValue((bookmark.Series, bookmark.Chapter), out int index) ||
            bookmark.Step > data.Chapters[index].Steps.Length) return false;
        chapter = index;
        return SelectStep(bookmark.Step - 1);
    }

    private bool OpenChapter(int index)
    {
        if ((uint)index >= (uint)data.Chapters.Length)
            return false;
        chapter = index;
        return SelectStep(0);
    }

    private bool SelectStep(int index)
    {
        StoryStep[] lines = Chapter.Steps;
        if ((uint)index >= (uint)lines.Length)
            return false;
        step = index;
        StoryStep line = lines[index];
        StoryCharacter actor = data.Characters[line.Speaker];
        string? music = null;
        for (int i = index; i >= 0 && music is null; i--)
            music = lines[i].Music;
        Current = new JournalLine(actor.Name, actor.Portrait, line.Text, line.Theme, music,
            $"StoryTheme_{line.Theme}", Array.ConvertAll(line.Cast, key => data.Characters[key]));
        return true;
    }
}
