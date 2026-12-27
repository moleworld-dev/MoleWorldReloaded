using WindEngine.Audio.Playback;
using WindEngine;
using WindEngine.Resources;

namespace MoleWorld.Client;

internal sealed class MiniGameSoundBank : IDisposable
{
    private readonly MusicTrack? theme;
    private readonly ResourceManager resources;
    private readonly Dictionary<int, string> effectNames;
    private readonly Dictionary<string, SoundInstance> effectsByResource = new(StringComparer.Ordinal);
    private readonly ResourceLeaseGroup leases = new();
    private bool enabled, disposed, themeStopped;
    private int ambience;

    internal MiniGameSoundBank(ResourceManager resources, string? musicId, IEnumerable<(int Key, string Id)> ids)
    {
        this.resources = resources;
        // A button may be the only sound used in a bank. Numeric and named effects share one instance per clip.
        effectNames = ids.ToDictionary(pair => pair.Key, pair => pair.Id);
        if (musicId != null) theme = leases.Load(resources.Get<MusicTrack>(new("mole", musicId)));
    }

    internal void Play()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        enabled = true;
        theme?.SetVolumeLimit(.45);
        if (!themeStopped) theme?.FadeIn(.02);
        if (ambience != 0) LoadEffect(effectNames[ambience]).Play(true);
    }

    internal void Pause()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        enabled = false;
        if (theme?.IsPlaying == true) theme.Pause();
        foreach (var effect in effectsByResource.Values) effect.Stop();
    }

    internal void Resume()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        enabled = true;
        if (!themeStopped && theme?.IsPaused == true) theme.Resume();
        else if (!themeStopped && theme?.IsPlaying == false) Play();
        if (ambience != 0 && !IsPlaying(ambience)) LoadEffect(effectNames[ambience]).Play(true);
    }

    internal void SetAmbience(int key)
    {
        if (ambience != 0 && effectsByResource.TryGetValue(effectNames[ambience], out var previous)) previous.Stop();
        ambience = key;
        if (enabled && key != 0) LoadEffect(effectNames[key]).Play(true);
    }

    internal void StopTheme()
    {
        themeStopped = true;
        theme?.Stop();
    }

    internal void Effect(int key)
    {
        if (enabled) LoadEffect(effectNames[key]).Play(false);
    }

    internal void Effect(string resourceId)
    {
        if (enabled) LoadEffect(resourceId).Play(false);
    }

    internal bool IsPlaying(int key) => effectNames.TryGetValue(key, out var id) && IsPlaying(id);
    internal bool IsPlaying(string id) => effectsByResource.TryGetValue(id, out var sound) && sound.IsPlaying();

    private SoundInstance LoadEffect(string resourceId)
    {
        if (effectsByResource.TryGetValue(resourceId, out var sound)) return sound;
        var clip = resources.Get<SoundClip>(new("mole", resourceId)).Load();
        try { sound = clip.Value.CreateReusableInstance(); }
        catch { clip.Dispose(); throw; }
        leases.Own(clip);
        effectsByResource.Add(resourceId, sound);
        return sound;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        var cleanup = new DisposalBatch();
        if (theme != null) cleanup.Run(() => theme.Stop());
        foreach (var effect in effectsByResource.Values) cleanup.Run(() => effect.Release());
        cleanup.Dispose(leases);
        cleanup.ThrowIfFailed();
    }
}
