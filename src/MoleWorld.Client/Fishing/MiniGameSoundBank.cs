using WindEngine.Audio.Playback;
using WindEngine;
using WindEngine.Resources;

namespace MoleWorld.Client;

internal sealed class MiniGameSoundBank : IDisposable
{
    private readonly MusicTrack? theme;
    private readonly ResourceManager resources;
    private readonly Dictionary<int, SoundInstance> effects = [];
    private readonly Dictionary<string, SoundInstance> effectsByResource = new(StringComparer.Ordinal);
    private readonly ResourceLeaseGroup leases = new();
    private bool enabled, disposed, themeStopped;
    private int ambience;

    internal MiniGameSoundBank(ResourceManager resources, string? musicId, IEnumerable<(int Key, string Id)> ids)
    {
        this.resources = resources;
        if (musicId != null) theme = leases.Load(resources.Get<MusicTrack>(new("mole", musicId)));
        try
        {
            foreach (var (key, id) in ids) effects.Add(key, LoadEffect(id));
        }
        catch { Dispose(); throw; }
    }

    internal void Play()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        enabled = true;
        theme?.SetVolumeLimit(.45);
        if (!themeStopped) theme?.FadeIn(.02);
        if (ambience != 0) effects[ambience].Play(true);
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
        if (ambience != 0 && !effects[ambience].IsPlaying()) effects[ambience].Play(true);
    }

    internal void SetAmbience(int key)
    {
        if (ambience != 0) effects[ambience].Stop();
        ambience = key;
        if (enabled && key != 0) effects[key].Play(true);
    }

    internal void StopTheme()
    {
        themeStopped = true;
        theme?.Stop();
    }

    internal void Effect(int key)
    {
        if (enabled) effects[key].Play(false);
    }

    internal void Effect(string resourceId)
    {
        if (enabled) LoadEffect(resourceId).Play(false);
    }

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
