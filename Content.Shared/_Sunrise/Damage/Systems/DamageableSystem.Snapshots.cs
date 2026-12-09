using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.FixedPoint;

namespace Content.Shared.Damage.Systems;

public sealed partial class DamageableSystem
{
    /// <summary>Сохраняет положительный урон без выделения словаря для неповреждённых объектов.</summary>
    public DamageSpecifier? CaptureDamageSnapshot(Entity<DamageableComponent> ent)
    {
        DamageSpecifier? snapshot = null;
        foreach (var (type, amount) in ent.Comp.Damage.DamageDict)
        {
            if (amount <= FixedPoint2.Zero)
                continue;

            snapshot ??= new DamageSpecifier();
            snapshot.DamageDict.Add(type, amount);
        }

        return snapshot;
    }

    /// <summary>Восстанавливает снимок урона; null обозначает отсутствие повреждений.</summary>
    public void RestoreDamageSnapshot(Entity<DamageableComponent> ent, DamageSpecifier? snapshot)
    {
        // Нулевые записи и отсутствующие типы равнозначны. Не рассылаем события неизменившимся стенам и предметам.
        foreach (var (type, amount) in ent.Comp.Damage.DamageDict)
        {
            var saved = snapshot != null && snapshot.DamageDict.TryGetValue(type, out var value)
                ? value
                : FixedPoint2.Zero;
            if (amount != saved)
            {
                SetDamage((ent.Owner, ent.Comp), snapshot ?? new DamageSpecifier());
                return;
            }
        }

        if (snapshot == null)
            return;

        foreach (var (type, amount) in snapshot.DamageDict)
        {
            if (amount != FixedPoint2.Zero && !ent.Comp.Damage.DamageDict.ContainsKey(type))
            {
                SetDamage((ent.Owner, ent.Comp), snapshot);
                return;
            }
        }
    }
}
