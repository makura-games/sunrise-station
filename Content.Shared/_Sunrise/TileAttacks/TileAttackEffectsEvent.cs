using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.TileAttacks;

/// <summary>
/// Просит клиентов самих показать эффекты большой атаки, чтобы не рассылать сущность на каждый тайл.
/// </summary>
[Serializable, NetSerializable]
public sealed class TileAttackEffectsEvent(NetEntity grid, EntProtoId effect, List<Vector2i> tiles) : EntityEventArgs
{
    /// <summary>
    /// Сетка, на которой идёт атака.
    /// </summary>
    public readonly NetEntity Grid = grid;

    /// <summary>
    /// Прототип эффекта, исчезает сам.
    /// </summary>
    public readonly EntProtoId Effect = effect;

    /// <summary>
    /// Тайлы сетки, на каждом появится по эффекту.
    /// </summary>
    public readonly List<Vector2i> Tiles = tiles;
}
