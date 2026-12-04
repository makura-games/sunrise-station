using System.Numerics;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Map;

namespace Content.Shared._Sunrise.TimeDilation;

public sealed partial class SharedTimeDilationSystem
{
    [Dependency] private EntityQuery<AudioComponent> _audioQuery = default!;
    [Dependency] private EntityQuery<TimeDilatedAudioComponent> _dilatedAudioQuery = default!;

    private readonly List<(MapCoordinates Center, float RadiusSquared, float Speed)> _audioFields = new();

    private void UpdateAudioField(EntityUid uid, TimeDilationFieldComponent field)
    {
        if (field.AudioSpeedMultiplier is not (>= 0f and < 1f))
        {
            RemComp<TimeDilationAudioFieldComponent>(uid);
            return;
        }

        var audioField = EnsureComp<TimeDilationAudioFieldComponent>(uid);
        if (audioField.Radius == field.Radius && audioField.Speed == field.AudioSpeedMultiplier)
            return;

        audioField.Radius = field.Radius;
        audioField.Speed = field.AudioSpeedMultiplier;
        Dirty(uid, audioField);
    }

    private void UpdateAudioDilation(float frameTime)
    {
        // Предсказанный звук и его время жизни обновляются только при первом проходе тика.
        if (_net.IsClient && !_timing.IsFirstTimePredicted)
            return;

        _audioFields.Clear();
        var fields = EntityQueryEnumerator<TimeDilationAudioFieldComponent, TransformComponent>();
        while (fields.MoveNext(out var uid, out var field, out var transform))
        {
            if (transform.MapID != MapId.Nullspace && !EntityManager.IsQueuedForDeletion(uid))
                _audioFields.Add((_fieldTransform.GetMapCoordinates(uid, transform), field.Radius * field.Radius, field.Speed));
        }

        if (_audioFields.Count == 0)
        {
            var affected = EntityQueryEnumerator<TimeDilatedAudioComponent, AudioComponent>();
            while (affected.MoveNext(out var uid, out var clock, out var audio))
            {
                if (_net.IsServer || IsClientSide(uid))
                    UpdateAudioClock(uid, audio, clock, 1f, frameTime);
            }
            return;
        }

        var streams = EntityQueryEnumerator<AudioComponent, TransformComponent>();
        while (streams.MoveNext(out var uid, out var audio, out var transform))
        {
            if (_net.IsClient && !IsClientSide(uid))
                continue;

            var speed = 1f;
            if (audio.State == AudioState.Playing && !audio.Global &&
                (audio.Flags & AudioFlags.GridAudio) == 0 && transform.MapID != MapId.Nullspace)
                speed = GetAudioSpeed(_fieldTransform.GetMapCoordinates(uid, transform));

            _dilatedAudioQuery.TryComp(uid, out var clock);
            if (speed != 1f || clock != null)
                UpdateAudioClock(uid, audio, clock, speed, frameTime);
        }
    }

    private float GetAudioSpeed(MapCoordinates position)
    {
        var speed = 1f;
        foreach (var (center, radiusSquared, fieldSpeed) in _audioFields)
        {
            if (center.MapId == position.MapId && Vector2.DistanceSquared(center.Position, position.Position) <= radiusSquared)
                speed = Math.Min(speed, fieldSpeed);
        }
        return speed;
    }

    private void UpdateAudioClock(EntityUid uid, AudioComponent audio, TimeDilatedAudioComponent? clock, float speed, float frameTime)
    {
        if (audio.State == AudioState.Stopped)
        {
            RemComp<TimeDilatedAudioComponent>(uid);
            return;
        }

        clock ??= AddComp<TimeDilatedAudioComponent>(uid);
        var now = _timing.CurTime;
        var seeked = clock.LastState == audio.State &&
            (clock.LastAudioStart != audio.AudioStart || clock.LastPauseTime != audio.PauseTime);

        if (seeked || clock.Speed != speed)
        {
            clock.Delay = seeked ? TimeSpan.Zero : clock.GetDelay(now);
            clock.ChangedAt = now;
            clock.Speed = speed;
            Dirty(uid, clock);
        }

        clock.LastAudioStart = audio.AudioStart;
        clock.LastPauseTime = audio.PauseTime;
        clock.LastState = audio.State;

        if (speed < 1f && _despawnQuery.TryComp(uid, out var despawn))
            despawn.Lifetime += (1f - speed) * frameTime;
    }
}
