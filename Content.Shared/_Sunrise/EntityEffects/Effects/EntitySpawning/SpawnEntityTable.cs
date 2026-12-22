using System.Linq;
using Content.Shared.EntityEffects;
using Content.Shared.EntityTable;
using Content.Shared.EntityTable.EntitySelectors;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.EntityEffects.Effects.EntitySpawning;

/// <summary>
/// Спавнит случайные сущности из указанной таблицы <see cref="EntityTableSelector"/> в координатах сущности-источника.
/// </summary>
public sealed partial class SpawnEntityTableEntityEffectSystem : EntityEffectSystem<TransformComponent, SpawnEntityTable>
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private EntityTableSystem _entityTable = default!;

    protected override void Effect(Entity<TransformComponent> entity, ref EntityEffectEvent<SpawnEntityTable> args)
    {
        if (!_net.IsServer)
            return;

        var count = args.Effect.Number * (int)Math.Floor(args.Scale);
        if (count == 0)
            return;

        foreach (var _ in Enumerable.Range(0, Math.Max(0, count)))
        {
            foreach (var proto in _entityTable.GetSpawns(args.Effect.Table))
            {
                SpawnNextToOrDrop(proto, entity, entity.Comp);
            }
        }
    }
}

/// <summary>
/// Эффект сущности, выбирающий прототипы для спавна через <see cref="EntityTableSelector"/>.
/// </summary>
public sealed partial class SpawnEntityTable : EntityEffectBase<SpawnEntityTable>
{
    /// <summary>
    /// Количество повторений выбора из таблицы (умножается на масштаб эффекта).
    /// </summary>
    [DataField]
    public int Number = 1;

    /// <summary>
    /// Таблица выбора прототипов сущностей для спавна.
    /// </summary>
    [DataField(required: true)]
    public EntityTableSelector Table = default!;

    public override string EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
        => Loc.GetString("entity-effect-guidebook-spawn-entity",
            ("chance", Probability),
            ("entname", Loc.GetString("ent-ShardCrystalRandom")),
            ("amount", Number));
}
