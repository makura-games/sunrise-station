using Content.Client._Sunrise.Throwing;
using Content.Shared.Throwing;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;

namespace Content.Client.Throwing;

public sealed partial class ThrownItemVisualizerSystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityQuery<ThrownFlightVisualComponent> _flightVisualQuery = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;

    private void UpdateFlightVisuals()
    {
        var query = EntityQueryEnumerator<ThrownItemComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var thrown, out var sprite))
        {
            if (!thrown.Animate || thrown.ThrownTime is not { } start || thrown.LandTime is not { } end || end <= start)
            {
                ResetFlightVisual(uid);
                continue;
            }

            var flightTime = ThrownItemSystem.GetFlightTime(thrown, _timing.CurTime);
            var progress = (float) Math.Clamp((flightTime - start) / (end - start), 0d, 1d);
            if (!_flightVisualQuery.TryComp(uid, out var visual))
            {
                visual = AddComp<ThrownFlightVisualComponent>(uid);
                visual.OriginalScale = thrown.OriginalScale ?? sprite.Scale;
            }

            // Запоздалое состояние сервера может приостановить дугу, но не повернуть её назад.
            visual.Progress = Math.Max(progress, visual.Progress);
            var arc = visual.Progress < 0.25f
                ? visual.Progress / 0.25f
                : Math.Clamp((0.75f - visual.Progress) / 0.5f, 0f, 1f);
            var scale = visual.OriginalScale * (1f + 0.4f * arc * arc * (3f - 2f * arc));
            if (scale != sprite.Scale)
                _sprite.SetScale((uid, sprite), scale);
        }
    }

    private void OnShutdown(Entity<ThrownItemComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent.Owner))
            ResetFlightVisual(ent.Owner);
    }

    private void ResetFlightVisual(EntityUid uid)
    {
        if (!_flightVisualQuery.TryComp(uid, out var visual))
            return;

        if (_spriteQuery.TryComp(uid, out var sprite))
            _sprite.SetScale((uid, sprite), visual.OriginalScale);

        RemComp(uid, visual);
    }
}
