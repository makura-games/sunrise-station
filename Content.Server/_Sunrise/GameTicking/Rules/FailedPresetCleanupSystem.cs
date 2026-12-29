using Content.Server._Sunrise.GameTicking.Rules.Components;
using Content.Server.GameTicking.Rules;
using Content.Server.GameTicking.Rules.Components;
using Content.Shared.GameTicking.Components;
using Robust.Shared.Map;

namespace Content.Server._Sunrise.GameTicking.Rules;

/// <summary>
/// Убирает правила режима, который не смог начаться, вместе с загруженными ими картами.
/// </summary>
public sealed partial class FailedPresetCleanupSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private EntityQuery<RuleLoadedMapComponent> _loadedMapQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<LoadMapRuleComponent, RuleLoadedGridsEvent>(OnRuleLoadedGrids);
    }

    private void OnRuleLoadedGrids(Entity<LoadMapRuleComponent> ent, ref RuleLoadedGridsEvent args)
    {
        EnsureComp<RuleLoadedMapComponent>(ent).Map = args.Map;
    }

    /// <summary>
    /// Удаляет все завершённые правила и их карты.
    /// Иначе карта остаётся в космосе, а правило дописывает свой исход в итоги раунда.
    /// </summary>
    public void DeleteEndedRules()
    {
        var rules = new List<EntityUid>();
        var query = EntityQueryEnumerator<EndedGameRuleComponent, GameRuleComponent>();
        while (query.MoveNext(out var uid, out _, out _))
        {
            rules.Add(uid);
        }

        foreach (var rule in rules)
        {
            if (_loadedMapQuery.TryComp(rule, out var loaded) && _map.MapExists(loaded.Map))
                _map.DeleteMap(loaded.Map);

            Del(rule);
        }
    }
}
