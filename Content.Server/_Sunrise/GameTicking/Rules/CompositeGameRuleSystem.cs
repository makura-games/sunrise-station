using Content.Server.GameTicking.Rules;
using Content.Shared.GameTicking.Components;

namespace Content.Server._Sunrise.GameTicking.Rules;

/// <summary>
/// Управляет запуском и завершением дочерних правил для <see cref="CompositeGameRuleComponent"/>.
/// </summary>
public sealed class CompositeGameRuleSystem : GameRuleSystem<CompositeGameRuleComponent>
{
    protected override void Started(EntityUid uid, CompositeGameRuleComponent component, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, component, gameRule, args);

        foreach (var rule in component.Rules)
        {
            if (GameTicker.IsGameRuleActive(rule))
                continue;

            GameTicker.StartGameRule(rule, out var childUid);
            component.SpawnedRules.Add(childUid);
        }
    }

    protected override void Ended(EntityUid uid, CompositeGameRuleComponent component, GameRuleComponent gameRule, GameRuleEndedEvent args)
    {
        base.Ended(uid, component, gameRule, args);

        foreach (var childUid in component.SpawnedRules)
        {
            GameTicker.EndGameRule(childUid);
        }

        component.SpawnedRules.Clear();
    }
}
