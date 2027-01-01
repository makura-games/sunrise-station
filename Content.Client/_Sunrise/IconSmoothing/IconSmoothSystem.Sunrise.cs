using Robust.Client.GameObjects;
using Content.Shared._Sunrise.Doors;

// ReSharper disable once CheckNamespace
namespace Content.Client.IconSmoothing;

public sealed partial class IconSmoothSystem
{
    [Dependency] private EntityQuery<SmoothSecretDoorComponent> _smoothSecretDoorQuery = default!;

    private void NotifyCornerUpdate(Entity<IconSmoothComponent, SpriteComponent> ent)
    {
        if (!_smoothSecretDoorQuery.HasComp(ent.Owner))
            return;

        var ev = new IconSmoothUpdatedEvent();
        RaiseLocalEvent(ent.Owner, ref ev);
    }

    /// <summary>Переключает угловые слои и возвращает уже вычисленные соседние оси грида.</summary>
    public (bool Vertical, bool Horizontal) SetCornerLayersVisible(Entity<IconSmoothComponent, SpriteComponent> ent, bool visible)
    {
        foreach (var corner in Enum.GetValues<CornerLayers>())
        {
            if (_sprite.LayerMapTryGet((ent.Owner, ent.Comp2), corner, out var index, false))
                _sprite.LayerSetVisible((ent.Owner, ent.Comp2), index, visible);
        }

        return ent.Comp1.NeighborAxes;
    }
}

/// <summary>Угловые состояния и соседние оси потайной двери пересчитаны.</summary>
[ByRefEvent]
public readonly record struct IconSmoothUpdatedEvent;
