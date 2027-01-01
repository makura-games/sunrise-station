using Content.Client._Sunrise.Throwing;
using Content.Shared.Throwing;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;

namespace Content.Client.Throwing;

public sealed partial class ThrownItemVisualizerSystem
{
    [Dependency] private IGameTiming _timing = default!;

    private bool TryStartDilatedFlight(EntityUid uid, ThrownItemComponent thrown, SpriteComponent sprite)
    {
        if (thrown.FlightTimeScaleChangedAt == null)
        {
            ResetFlightVisual(uid);
            return false;
        }

        if (HasComp<ThrownFlightVisualComponent>(uid))
            return true;

        // При входе в поле штатная анимация уже могла увеличить спрайт.
        if (_anim.HasRunningAnimation(uid, AnimationKey))
            _anim.Stop(uid, AnimationKey);

        var visual = AddComp<ThrownFlightVisualComponent>(uid);
        visual.OriginalScale = thrown.OriginalScale ?? sprite.Scale;
        return true;
    }

    public override void FrameUpdate(float frameTime)
    {
        var query = EntityQueryEnumerator<ThrownFlightVisualComponent, ThrownItemComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var visual, out var thrown, out var sprite))
        {
            if (!thrown.Animate || thrown.ThrownTime is not { } start || thrown.LandTime is not { } end || end <= start)
            {
                ResetFlightVisual(uid);
                continue;
            }

            var flightTime = ThrownItemSystem.GetFlightTime(thrown, _timing.CurTime);
            var progress = (float) Math.Clamp((flightTime - start) / (end - start), 0d, 1d);

            // Запоздалое состояние сервера может приостановить дугу, но не повернуть её назад.
            visual.Progress = Math.Max(progress, visual.Progress);
            // Повторяем ключевые кадры GetAnimation, чтобы при входе в поле не менять форму дуги.
            var arc = visual.Progress < 0.25f
                ? visual.Progress / 0.25f
                : (1f - visual.Progress) / 0.75f;
            var scale = visual.OriginalScale * (1f + 0.4f * arc);
            if (scale != sprite.Scale)
                _sprite.SetScale((uid, sprite), scale);
        }
    }

    private void ResetFlightVisual(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid) || !TryComp<ThrownFlightVisualComponent>(uid, out var visual))
            return;

        if (TryComp<SpriteComponent>(uid, out var sprite))
            _sprite.SetScale((uid, sprite), visual.OriginalScale);

        RemComp(uid, visual);
    }
}
