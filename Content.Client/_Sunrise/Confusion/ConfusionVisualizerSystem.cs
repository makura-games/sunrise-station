using System.Numerics;
using Content.Shared._Sunrise.Confusion;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Confusion;

/// <summary>
/// Отображает анимированный оверлей смятения над головой сущности с <see cref="ConfusedComponent"/>.
/// </summary>
public sealed partial class ConfusionVisualizerSystem : EntitySystem
{
    private static readonly ResPath ConfusionRsiPath = new("_Sunrise/Effects/confusion.rsi");
    private const string ConfusionState = "confusion";

    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ConfusedComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ConfusedComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<ConfusedComponent, MobStateChangedEvent>(OnMobStateChanged);
    }

    private void OnStartup(Entity<ConfusedComponent> ent, ref ComponentStartup args)
    {
        UpdateOverlay(ent.Owner, visible: !_mobState.IsIncapacitated(ent.Owner));
    }

    private void OnShutdown(Entity<ConfusedComponent> ent, ref ComponentShutdown args)
    {
        UpdateOverlay(ent.Owner, visible: false);
    }

    private void OnMobStateChanged(Entity<ConfusedComponent> ent, ref MobStateChangedEvent args)
    {
        UpdateOverlay(ent.Owner, visible: !_mobState.IsIncapacitated(ent.Owner));
    }

    private void UpdateOverlay(EntityUid uid, bool visible)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        var spriteEntity = (uid, sprite);
        if (!_sprite.LayerMapTryGet(spriteEntity, ConfusionVisualLayers.Confusion, out var index, false))
        {
            if (!visible)
                return;

            index = _sprite.LayerMapReserve(spriteEntity, ConfusionVisualLayers.Confusion);
            _sprite.LayerSetRsi(spriteEntity, index, ConfusionRsiPath, ConfusionState);
            _sprite.LayerSetOffset(spriteEntity, index, new Vector2(0f, 0.35f));
            _sprite.LayerSetScale(spriteEntity, index, new Vector2(0.6f, 0.6f));
        }

        _sprite.LayerSetVisible(spriteEntity, index, visible);
    }

    private enum ConfusionVisualLayers : byte
    {
        Confusion,
    }
}
