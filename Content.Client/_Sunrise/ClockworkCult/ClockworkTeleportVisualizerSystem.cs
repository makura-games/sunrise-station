using System.Numerics;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Effects;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Smoothly tints and fades a cultist sprite while channeling a clockwork slab teleportation,
/// coordinating with <see cref="ColorFlashEffectComponent"/> so damage flashes do not overwrite the base color.
/// </summary>
public sealed partial class ClockworkTeleportVisualizerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AnimationPlayerSystem _animation = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;
    [Dependency] private EntityQuery<ColorFlashEffectComponent> _colorFlashQuery = default!;

    private const string ColorFlashAnimationKey = "color-flash-effect";

    private readonly Dictionary<EntityUid, Color> _originalColors = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkTeleportChannelingComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ClockworkTeleportChannelingComponent, ComponentShutdown>(OnShutdown);

        SubscribeLocalEvent<ClockworkReconstructEffectComponent, ComponentStartup>(OnReconstructStartup);
    }

    private void OnReconstructStartup(Entity<ClockworkReconstructEffectComponent> ent, ref ComponentStartup args)
    {
        if (_spriteQuery.TryGetComponent(ent.Owner, out var sprite))
            _sprite.SetScale((ent.Owner, sprite), new Vector2(ent.Comp.MinScale, ent.Comp.MinScale));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _originalColors.Clear();
    }

    private void OnStartup(Entity<ClockworkTeleportChannelingComponent> ent, ref ComponentStartup args)
    {
        if (!_spriteQuery.TryGetComponent(ent.Owner, out var sprite))
            return;

        if (!_originalColors.ContainsKey(ent.Owner))
            _originalColors[ent.Owner] = GetBaseColor(ent.Owner, sprite);
    }

    private void OnShutdown(Entity<ClockworkTeleportChannelingComponent> ent, ref ComponentShutdown args)
    {
        if (!_originalColors.Remove(ent.Owner, out var originalColor))
            return;

        if (_colorFlashQuery.TryGetComponent(ent.Owner, out var colorFlash))
        {
            colorFlash.Color = originalColor;
            _animation.Stop(ent.Owner, ColorFlashAnimationKey);
        }

        if (_spriteQuery.TryGetComponent(ent.Owner, out var sprite))
            _sprite.SetColor((ent.Owner, sprite), originalColor);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var curTime = _timing.CurTime;
        var query = EntityQueryEnumerator<ClockworkTeleportChannelingComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var comp, out var sprite))
        {
            if (!_originalColors.TryGetValue(uid, out var originalColor))
            {
                originalColor = GetBaseColor(uid, sprite);
                _originalColors[uid] = originalColor;
            }

            if (_colorFlashQuery.TryGetComponent(uid, out var colorFlash))
            {
                // Не перебиваем активную вспышку урона и не даём ей сохранить фиолетовый оттенок.
                colorFlash.Color = originalColor;
                continue;
            }

            var duration = Math.Max(0.01, comp.Duration.TotalSeconds);
            var progress = (float)Math.Clamp((curTime - comp.StartTime).TotalSeconds / duration, 0.0, 1.0);
            _sprite.SetColor((uid, sprite), Color.InterpolateBetween(originalColor, comp.TargetColor, progress));
        }

        // Анимация волны реконструкции: 2с расширение до полного радиуса и 2с обратное сжатие (по DM).
        var reconstructQuery = EntityQueryEnumerator<ClockworkReconstructEffectComponent, SpriteComponent>();
        while (reconstructQuery.MoveNext(out var uid, out var effect, out var sprite))
        {
            if (effect.SpawnTime == TimeSpan.Zero)
                continue;

            var elapsed = (curTime - effect.SpawnTime).TotalSeconds;
            var expandSec = Math.Max(0.01, effect.ExpandDuration.TotalSeconds);
            var contractSec = Math.Max(0.01, effect.ContractDuration.TotalSeconds);

            float scale;
            if (elapsed <= expandSec)
            {
                var t = Math.Clamp((float)(elapsed / expandSec), 0f, 1f);
                scale = MathHelper.Lerp(effect.MinScale, effect.MaxScale, t);
            }
            else
            {
                var t = Math.Clamp((float)((elapsed - expandSec) / contractSec), 0f, 1f);
                scale = MathHelper.Lerp(effect.MaxScale, effect.MinScale, t);
            }

            _sprite.SetScale((uid, sprite), new Vector2(scale, scale));
        }
    }

    private Color GetBaseColor(EntityUid uid, SpriteComponent sprite)
    {
        return _colorFlashQuery.TryGetComponent(uid, out var colorFlash)
            ? colorFlash.Color
            : sprite.Color;
    }
}
