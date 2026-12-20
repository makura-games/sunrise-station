using Content.Shared._Sunrise.TimeDilation;
using Robust.Client.Audio;
using Robust.Client.GameStates;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Sources;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.TimeDilation;

/// <summary>Меняет скорость позиционного звука и сохраняет позицию при входе и выходе из поля.</summary>
public sealed partial class TimeDilatedAudioSystem : EntitySystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IClientGameStateManager _stateManager = default!;
    [Dependency] private IComponentFactory _components = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityQuery<AudioComponent> _audioQuery = default!;
    [Dependency] private EntityQuery<TimeDilatedAudioPlaybackComponent> _playbackQuery = default!;

    private ushort? _audioNetId;
    private bool _hasNetworkedAudio;

    public override void Initialize()
    {
        UpdatesAfter.Add(typeof(AudioSystem));
        _audioNetId = _components.GetRegistration<AudioComponent>().NetID;
        _stateManager.GameStateApplied += OnGameStateApplied;
        SubscribeLocalEvent<TimeDilatedAudioComponent, ComponentShutdown>(OnClockShutdown);
    }

    public override void Shutdown()
    {
        _stateManager.GameStateApplied -= OnGameStateApplied;
        base.Shutdown();
    }

    private void OnGameStateApplied(GameStateAppliedArgs args)
    {
        var states = args.AppliedState.EntityStates;
        if (!_hasNetworkedAudio || !states.HasContents)
            return;

        // Штатная обработка состояния звука выставляет позицию по обычному времени.
        foreach (var state in states.Value)
        {
            if (!state.ComponentChanges.HasContents)
                continue;

            foreach (var change in state.ComponentChanges.Value)
            {
                if (change.NetID != _audioNetId)
                    continue;

                if (TryGetEntity(state.NetEntity, out var uid) && _playbackQuery.TryComp(uid, out var playback) &&
                    change.LastModifiedTick > playback.LastAudioStateTick)
                {
                    playback.LastAudioStateTick = change.LastModifiedTick;
                    playback.SynchronizePosition = true;
                }

                break;
            }
        }
    }

    private void OnClockShutdown(Entity<TimeDilatedAudioComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent.Owner) || !_playbackQuery.TryComp(ent.Owner, out var playback))
            return;

        if (_audioQuery.TryComp(ent.Owner, out var audio) && audio.Loaded)
        {
            IAudioSource source = audio;
            source.Pitch = audio.Params.Pitch;
            if (playback.PausedByField && audio.State == AudioState.Playing && !source.Playing)
                source.StartPlaying();
        }

        RemComp(ent.Owner, playback);
    }

    public override void FrameUpdate(float frameTime)
    {
        _hasNetworkedAudio = false;
        var query = EntityQueryEnumerator<TimeDilatedAudioComponent, AudioComponent>();
        while (query.MoveNext(out var uid, out var clock, out var audio))
        {
            if (!audio.Loaded || !audio.Started)
                continue;

            var networked = !IsClientSide(uid);
            _hasNetworkedAudio |= networked;
            var playback = EnsureComp<TimeDilatedAudioPlaybackComponent>(uid);
            if (audio.State != AudioState.Playing)
            {
                playback.PausedByField = false;
                continue;
            }

            var synchronize = playback.SynchronizePosition && networked;
            playback.SynchronizePosition = false;
            IAudioSource source = audio;

            var pitch = audio.Params.Pitch * (clock.Speed > 0f ? clock.Speed : 1f);
            if (source.Pitch != pitch)
                source.Pitch = pitch;

            if (synchronize && !SynchronizePosition(audio, clock, source))
            {
                playback.PausedByField = false;
                continue;
            }

            if (clock.Speed == 0f)
            {
                if (source.Playing)
                {
                    source.Pause();
                    playback.PausedByField = true;
                }
                else if (synchronize)
                {
                    playback.PausedByField = true;
                }

                continue;
            }

            if ((playback.PausedByField || synchronize) && !source.Playing)
                source.StartPlaying();

            playback.PausedByField = false;
        }
    }

    private bool SynchronizePosition(AudioComponent audio, TimeDilatedAudioComponent clock, IAudioSource source)
    {
        if (string.IsNullOrEmpty(audio.FileName))
            return true;

        var length = (float) _audio.GetAudioLength(new ResolvedPathSpecifier(audio.FileName)).TotalSeconds;
        if (length <= 0f)
            return false;

        // Слушатель, недавно попавший в область слышимости, получает уже замедленную позицию.
        var now = _timing.CurTime;
        var elapsed = now - audio.AudioStart - clock.GetDelay(now);
        var position = Math.Max(0f, (float) elapsed.TotalSeconds * audio.Params.Pitch);
        if (audio.Params.Loop)
            position %= length;
        else if (position >= length)
        {
            source.StopPlaying();
            return false;
        }

        if (Math.Abs(source.PlaybackPosition - position) > 0.1f)
            source.PlaybackPosition = position;

        return true;
    }
}
