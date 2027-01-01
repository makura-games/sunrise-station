using Content.Shared._Sunrise.TimeDilation;
using Robust.Client.GameObjects;

namespace Content.Client._Sunrise.TimeDilation;

public sealed partial class TimeDilatedSpriteSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private EntityQuery<SyncSpriteComponent> _synchronized = default!;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesBefore.Add(typeof(SpriteSystem));
    }

    public override void FrameUpdate(float frameTime)
    {
        var query = EntityQueryEnumerator<TimeDilationComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var clock, out var sprite))
        {
            if (clock.ClientExpired || sprite.IsInert || !sprite.AddToTree || _synchronized.HasComp(uid))
                continue;

            var speed = MathF.Min(clock.Movement, clock.TimerSpeed);
            if (speed >= 1f)
                continue;

            // SpriteSystem прибавит полный шаг кадра. Заранее вычитаем замедленную часть
            // и гарантируем одно обновление даже у границы экрана.
            var delay = frameTime * (1f - speed);
            _sprites.ForceUpdate(uid);
            for (var i = 0; _sprites.TryGetLayer((uid, sprite), i, out var layer, false); i++)
            {
                if (!layer.Visible || !layer.AutoAnimated || layer.ActualState?.IsAnimated != true)
                    continue;

                layer.AnimationTime -= delay;
                layer.AnimationTimeLeft += delay;
            }
        }
    }
}
