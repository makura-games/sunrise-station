using System.Linq;
using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Effects;
using Content.Shared._Sunrise.Combat.MartialArts.Modifiers;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Kind = Content.Shared._Sunrise.Combat.MartialArts.Conditions.MartialConditionKind;

namespace Content.Shared._Sunrise.Combat.MartialArts.Systems;

public sealed partial class SharedMartialPrototypeSystem
{
    // Контекст проверяется после проверки циклов, глубины и бюджета всего графа.
    /// <summary>Индексы опубликованной версии каталога.</summary>
    public MartialPassiveIndex Passives { get; private set; } = default!;

    private static void ValidatePassiveContext(MartialCatalog catalog, MartialPassivePrototype passive)
    {
        var state = passive.Mode == MartialPassiveMode.State;
        var before = passive.Phase == MartialPhase.Before;
        CheckConditions(passive.ID, passive.Conditions);
        foreach (var modifier in passive.Modifiers)
        {
            var path = $"{passive.ID}.Modifiers[{modifier}]";
            Check(catalog.Modifiers.ContainsKey(modifier), path, "unknown modifier");
            CheckStateValue(path, catalog.Modifiers[modifier].Value);
        }
        CheckEffects(passive.ID, passive.Effects);

        void CheckStateValue(string path, MartialValue value)
        {
            Check(value.Subject == MartialSubject.User && value.Scope != MartialScope.Pair
                && value.Source is null or MartialSource.UserSpeed or MartialSource.CritThreshold
                    or MartialSource.DeathThreshold or MartialSource.Counter or MartialSource.RemainingStatus,
                path, $"Value.Source = {value.Source} or Subject = {value.Subject} unavailable in State");
            if (value.Operand != null)
                CheckStateValue($"{path}.Operand", value.Operand);
        }

        void CheckConditions(string parent, MartialCondition[] conditions)
        {
            for (var i = 0; i < conditions.Length; i++)
            {
                var condition = conditions[i];
                var path = $"{parent}.Conditions[{i}]";
                if (condition.Kind is Kind.All or Kind.Any or Kind.Not)
                {
                    CheckConditions(path, condition.Conditions);
                    continue;
                }

                if (condition.Kind == Kind.Dead)
                    Check(passive.AllowDead && condition.EffectiveSubject == MartialSubject.Target,
                        path, "Dead requires AllowDead and Target");
                if (condition.Kind == Kind.DealtDamage)
                    Check(!state && !before && passive.Trigger.All(t => t is MartialTrigger.UnarmedHit
                        or MartialTrigger.WeaponHit or MartialTrigger.IncomingAttack), path, "DealtDamage requires a resolved hit");
                if (state)
                    Check(condition.Subject == MartialSubject.User && condition.Sample != MartialSample.Snapshot
                        && condition.Scope != MartialScope.Pair && condition.Kind is not (Kind.Holding
                            or Kind.DifferentEntities or Kind.Direction or Kind.Distance or Kind.GrabStage),
                        path, $"{condition.Kind} requires current User data in State");
            }
        }

        void CheckEffects(string parent, MartialEffect[] effects)
        {
            for (var i = 0; i < effects.Length; i++)
            {
                var effect = effects[i];
                var path = $"{parent}.Effects[{i}]";
                CheckConditions(path, effect.Conditions);
                switch (effect)
                {
                    case MartialRunSet run:
                        var set = catalog.Sets[run.Set];
                        CheckConditions($"{path}.Set[{run.Set}]", set.Conditions);
                        CheckEffects($"{path}.Set[{run.Set}]", set.Effects);
                        break;
                    case MartialBranch branch:
                        CheckEffects($"{path}.Then", branch.Then);
                        CheckEffects($"{path}.Else", branch.Else);
                        break;
                    case MartialDamage when before:
                        foreach (var trigger in passive.Trigger)
                        {
                            var recipient = trigger == MartialTrigger.IncomingAttack ? MartialSubject.User : MartialSubject.Target;
                            Check(effect.Subject == recipient, path, $"Before damage requires Subject = {recipient}");
                        }
                        break;
                    case MartialThrow or MartialReleaseGrab or MartialSetGrabStage when before:
                        throw new InvalidOperationException($"{path}: grab operations unavailable Before damage");
                    case MartialAddCounter { Scope: MartialScope.Pair } or MartialResetCounter { Scope: MartialScope.Pair }:
                        Check(passive.Trigger.All(t => t is not (MartialTrigger.Miss or MartialTrigger.Stationary
                            or MartialTrigger.Movement)), path, "Pair requires a target");
                        break;
                    case not (MartialSetFlag or MartialBranch or MartialRunSet):
                        if (passive.Trigger.Any(t => t is MartialTrigger.Movement or MartialTrigger.Stationary))
                            Check(effect.Subject == MartialSubject.User, path, "movement requires Subject = User");
                        if (passive.Trigger.Contains(MartialTrigger.Miss))
                            Check(effect.Subject != MartialSubject.Target, path, "Miss has no Target");
                        break;
                }
            }
        }
    }
}
