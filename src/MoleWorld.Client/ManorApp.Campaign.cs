using WindEngine.Audio.Playback;
using System.Buffers.Binary;
using MoleWorld.Client.Story;
using MoleWorld.Client.Tasks;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Resources;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private const string CampaignKey = "manor/home-story.bin";
    private StoryJournal? campaign;
    private StoryJournalView? campaignView;
    private Dictionary<int, StoryChapter>? mainChapters;
    private int nextChapter = 1, resumeLine = -1;
    private long checkedStoryRevision = -1;
    private bool campaignDirty;
    private ResourceLease<MusicTrack>? storyMusic;
    private string? playingStoryTrack;
    internal string? PlayingStoryAsset => storyMusic?.Value.IsPlaying == true ? playingStoryTrack : null;
    internal bool InCampaign => page == Page.Campaign;

    private sealed record CampaignPosition(int Next, int Line);

    private static CampaignPosition? DecodeCampaign(ReadOnlyMemory<byte> bytes)
    {
        var data = bytes.Span;
        if (data.Length != 12 || !data[..4].SequenceEqual("MWS2"u8)) return null;
        int next = BinaryPrimitives.ReadInt32LittleEndian(data[4..]), line = BinaryPrimitives.ReadInt32LittleEndian(data[8..]);
        return next is >= 1 and <= 1000 && line is >= -1 and <= 1000 ? new(next, line) : null;
    }

    private void LoadCampaign()
    {
        if (Storage?.UserData.OpenSave(CampaignKey, DecodeCampaign).Read(out _) is { } position)
            (nextChapter, resumeLine) = (position.Next, position.Line);
    }

    private void SaveCampaign()
    {
        if (!campaignDirty || Storage == null) return;
        byte[] data = new byte[12];
        "MWS2"u8.CopyTo(data);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), nextChapter);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8), resumeLine);
        try { Storage.UserData.OpenSave(CampaignKey, DecodeCampaign).Write(data); campaignDirty = false; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { storageMessage = "剧情进度写入失败，稍后重试"; }
    }

    private void ActivateStory()
    {
        if (estate != Estate.Home || page != Page.Manor || editing || stockOpen || manorNotice != null ||
            upgradeDialog != null || mouseDown || finger != null || checkedStoryRevision == Game.Revision) return;
        checkedStoryRevision = Game.Revision;
        mainChapters ??= Journal.Chapters.Where(c => c.Series == "farm").ToDictionary(c => c.Id);
        if (!mainChapters.TryGetValue(nextChapter, out var chapter)) return;
        if (resumeLine < 0)
        {
            int level = Game.Level;
            bool canActivate = nextChapter == 1 || (chapter.Level is > 0 && level >= chapter.Level &&
                Game.ActiveQuest is { } quest && quest.TakeLevel >= level);
            // Quest.postFinish opens its referenced section directly across any unused section IDs.
            int linkedChapter = ManorCatalog.Default.FindQuest(Game.ActiveQuestId - 1)?.Story ?? 0;
            if (linkedChapter >= nextChapter && mainChapters.TryGetValue(linkedChapter, out var linked) &&
                level >= (linked.Level ?? 0))
            {
                chapter = linked;
                canActivate = true;
            }
            if (!canActivate) return;

            nextChapter = chapter.Id;
            resumeLine = 0;
            campaignDirty = true;
            SaveCampaign();
        }
        campaign ??= Journal.ForkReader();
        campaign.SelectChapter("farm", nextChapter);
        for (int i = 0; i < Math.Min(resumeLine, campaign.StepCount - 1); i++) campaign.Next();
        campaignView ??= new(campaign, campaign: true);
        page = Page.Campaign;
        PlayStoryTrack(campaign.PlaybackMusic);
    }

    private void CampaignInput(bool finished)
    {
        if (finished)
        {
            nextChapter++;
            resumeLine = -1;
            page = Page.Manor;
            checkedStoryRevision = -1;
            EndStoryMusic();
        }
        else
        {
            resumeLine = campaign!.StepIndex;
            PlayStoryTrack(campaign.PlaybackMusic);
        }
        campaignDirty = true;
        SaveCampaign();
    }

    private SpringPoemView? playingScore;

    private void PlayStoryTrack(string? source, SpringPoemView? score = null)
    {
        if (Audio == null || MusicMuted) return;
        string track = source ?? "";
        if (playingStoryTrack == track) return;
        music?.Value.Pause();
        storyMusic?.Value.Stop();
        storyMusic?.Dispose();
        storyMusic = null;
        playingStoryTrack = track;
        if (playingScore != null) playingScore.Playing = false;
        playingScore = score;
        if (track is "STORY_001" or "STORY_002" || score != null)
        {
            storyMusic = Resources.Get<MusicTrack>(new("mole", track)).Load();
            storyMusic.Value.SetVolume(.45);
            storyMusic.Value.Play(score == null);
            if (score != null) score.Playing = true;
        }
    }

    private void EndStoryMusic()
    {
        if (playingScore != null) playingScore.Playing = false;
        playingScore = null;
        storyMusic?.Value.Stop();
        storyMusic?.Dispose();
        storyMusic = null;
        playingStoryTrack = null;
        if (!MusicMuted) music?.Value.Resume();
    }
}
