using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Modifiers;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.Combat.MartialArts.Systems;

public sealed partial class MartialEvaluationSystem
{
    [Dependency] private SharedCombatContestSystem _contest = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>Вычисляет числовое поле при активации. Недоступные данные и нечисловые результаты отменяют расчёт.</summary>
    public bool TryCalculate(MartialValue value, in MartialActionContext input, out float result, int stacks = 0,
        float power = 1)
    {
        result = default;
        if ((value.Constant ?? Source(value, input, stacks, power)) is not { } number || !float.IsFinite(number))
            return false;

        if (value.Operation is { } operation)
        {
            if (value.Operand == null || !TryCalculate(value.Operand, input, out var operand, stacks, power))
                return false;
            number = operation switch
            {
                MartialArithmetic.Add => number + operand,
                MartialArithmetic.Subtract => number - operand,
                MartialArithmetic.Multiply => number * operand,
                MartialArithmetic.Divide when operand != 0 => number / operand,
                _ => float.NaN,
            };
        }

        if (!float.IsFinite(number))
            return false;
        if (value.Exponent != MathF.Truncate(value.Exponent))
            number = MathF.Max(0, number);
        var scaled = MathF.Pow(number, value.Exponent) * value.Scale + value.Offset;
        if (!float.IsFinite(scaled))
            return false;
        result = Math.Clamp(scaled, value.Min ?? float.MinValue, value.Max ?? float.MaxValue);
        return true;
    }

    private float? Source(MartialValue value, in MartialActionContext input, int stacks, float power)
    {
        switch (value.Source)
        {
            case MartialSource.Power: return power;
            case MartialSource.UserSpeed: return input.UserState.Speed;
            case MartialSource.TargetSpeed: return input.TargetState?.Speed;
            case MartialSource.Stacks: return stacks;
            case MartialSource.RandomRange when value.Range is { } range:
                return _random.NextFloat(range.Min, range.Max);
            case MartialSource.BaseDamage:
                return TryComp<MeleeWeaponComponent>(input.Source, out var weapon)
                    ? weapon.Damage.GetTotal().Float() : null;
            case MartialSource.MassRatio:
            case MartialSource.Advantage:
                if (input.Target is not { } target || TerminatingOrDeleted(target))
                    return null;
                return value.Source == MartialSource.MassRatio
                    ? _contest.MassRatio(input.User, target)
                    : _contest.Advantage(input.User, target);
        }

        if (Subject(value.Subject, input) is not { } uid || TerminatingOrDeleted(uid))
            return null;
        return value.Source switch
        {
            MartialSource.Counter when value.Counter != null => Counter(uid, value.Counter, value.Scope, input),
            MartialSource.RemainingStatus when value.Status is { } status => Remaining(uid, status),
            MartialSource.CritThreshold or MartialSource.DeathThreshold =>
                _thresholds.TryGetThresholdForState(uid,
                    value.Source == MartialSource.CritThreshold ? MobState.Critical : MobState.Dead,
                    out var threshold) ? threshold.Value.Float() : null,
            _ => null,
        };
    }
}
