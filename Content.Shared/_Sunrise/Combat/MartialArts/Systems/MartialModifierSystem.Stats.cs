using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Modifiers;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Execution;
using Content.Shared.FixedPoint;
using Content.Shared.Movement.Systems;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Wieldable;

namespace Content.Shared._Sunrise.Combat.MartialArts.Systems;

public sealed partial class MartialModifierSystem
{
    // Запросы характеристик читают готовый результат и не расходуют наложения.
    private void InitializeStats()
    {
        SubscribeLocalEvent<MeleeWeaponComponent, GetMeleeAttackRateEvent>(OnAttackRate,
            after: [typeof(SharedMeleeWeaponSystem)]);
        SubscribeLocalEvent<MeleeWeaponComponent, GetMeleeDamageEvent>(OnDamage,
            after: [typeof(SharedMeleeWeaponSystem), typeof(SharedWieldableSystem), typeof(SharedExecutionSystem)]);
        SubscribeLocalEvent<MartialModifiersComponent, RefreshMovementSpeedModifiersEvent>(OnSpeed);
        SubscribeLocalEvent<MartialModifiersComponent, DamageModifyEvent>(OnIncoming);
    }

    private void OnAttackRate(Entity<MeleeWeaponComponent> ent, ref GetMeleeAttackRateEvent args)
    {
        if (!TryComp<MartialModifiersComponent>(args.User, out var modifiers))
            return;

        var stats = modifiers.Stats;
        if (stats.ExtraAttackRate == 0 && stats.AttackRate == 1)
            return;

        args.Rate = Math.Max(0.01f, (args.Rate + stats.ExtraAttackRate) * stats.AttackRate);
    }

    private void OnDamage(Entity<MeleeWeaponComponent> ent, ref GetMeleeDamageEvent args)
        => args.Damage = OutgoingDamage(args.User, args.Damage);

    private void OnSpeed(Entity<MartialModifiersComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
        => args.ModifySpeed(ent.Comp.Stats.MovementSpeed);

    private void OnIncoming(Entity<MartialModifiersComponent> ent, ref DamageModifyEvent args)
        => args.Damage = ScaleDamage(args.Damage, 0, ent.Comp.Stats.IncomingDamage);

    /// <summary>Общий расчёт одного пакета для оружия и отдельной операции прямого урона.</summary>
    public DamageSpecifier OutgoingDamage(EntityUid user, DamageSpecifier damage)
        => TryComp<MartialModifiersComponent>(user, out var modifiers)
            ? ScaleDamage(damage, modifiers.Stats.ExtraDamage, modifiers.Stats.Damage)
            : damage;

    private static DamageSpecifier ScaleDamage(DamageSpecifier damage, float extra, float multiplier)
    {
        if (extra == 0 && multiplier == 1)
            return damage;

        long total = 0;
        foreach (var amount in damage.DamageDict.Values)
            total += Math.Max(0, amount.Value);
        if (total == 0)
            return damage;

        // Округляем накопленные доли до сотых, чтобы сумма точно совпала с итогом пакета.
        var result = new DamageSpecifier(damage);
        var scaled = Math.Clamp(Math.Round((total + extra * 100d) * multiplier), 0, int.MaxValue);
        long cumulative = 0;
        var distributed = 0;
        foreach (var (type, amount) in damage.DamageDict)
        {
            if (amount.Value <= 0)
                continue;

            cumulative += amount.Value;
            var share = (int) Math.Round(scaled * cumulative / total);
            result.DamageDict[type] = FixedPoint2.FromHundredths(share - distributed);
            distributed = share;
        }
        return result;
    }

    private MartialStats CalculateStats(List<ActiveMartialModifier> entries)
    {
        if (entries.Count == 0)
            return MartialStats.Neutral;

        // Фиксированный порядок слагаемых исключает зависимость округления от порядка выдачи.
        entries.Sort(static (a, b) =>
        {
            var order = a.Amount.CompareTo(b.Amount);
            return order != 0 ? order : a.Stacks.CompareTo(b.Stacks);
        });

        var catalog = _styles.Catalog;
        Span<Channel> channels = stackalloc Channel[(int) MartialStat.IncomingDamage + 1];
        channels.Clear();
        foreach (var (stat, limit) in catalog.Rules["SunriseBaseRules"].Limits)
            channels[(int) stat].Limit(limit);

        foreach (var entry in entries)
        {
            var mod = catalog.Modifiers[entry.ModifierId];
            ref var channel = ref channels[(int) mod.Stat];
            if (catalog.Rules[catalog.Arts[entry.Style].Rules].Limits.TryGetValue(mod.Stat, out var limits))
                channel.Limit(limits);
            channel.Add(mod.Operation, entry.Amount, entry.Stacks);
        }

        return new(channels[(int) MartialStat.AttackRate].Result(1),
            channels[(int) MartialStat.Damage].Result(1),
            channels[(int) MartialStat.MovementSpeed].Result(1),
            channels[(int) MartialStat.ExtraDamage].Result(0),
            channels[(int) MartialStat.ExtraAttackRate].Result(0),
            channels[(int) MartialStat.IncomingDamage].Result(1));
    }

    private struct Channel
    {
        private float? _min;
        private float? _max;
        private double _sum;
        private double _correction;
        private double _logProduct;
        private bool _negative;
        private bool _zero;

        public void Limit(MartialLimit limit)
        {
            _min = Math.Max(_min ?? limit.Min, limit.Min);
            _max = Math.Min(_max ?? limit.Max, limit.Max);
        }

        public void Add(MartialOperation operation, double amount, int stacks)
        {
            if (operation == MartialOperation.Add)
            {
                var term = amount * stacks;
                var sum = _sum + term;
                _correction += Math.Abs(_sum) >= Math.Abs(term) ? (_sum - sum) + term : (term - sum) + _sum;
                _sum = sum;
                return;
            }

            // Сумма логарифмов позволяет взаимно сократить даже очень большие степени.
            if (amount == 0)
                _zero = true;
            else
            {
                _negative ^= amount < 0 && (stacks & 1) != 0;
                _logProduct += Math.Log(Math.Abs(amount)) * stacks;
            }
        }

        public readonly float Result(int neutral)
        {
            var sum = neutral + (_sum + _correction);
            if (_negative)
                sum = -sum;
            if (_zero || sum == 0)
                return Math.Max(0, _min ?? 0);

            var max = _max ?? float.MaxValue;
            if (_logProduct != 0)
            {
                var magnitude = Math.Log(Math.Abs(sum)) + _logProduct;
                sum = Math.CopySign(Math.Exp(Math.Min(Math.Log(max), magnitude)), sum);
            }
            return (float) Math.Clamp(sum, _min ?? 0, max);
        }
    }
}
