using Content.Shared.Damage.Components;
using Content.Shared.Database;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Damage.Systems;

public abstract partial class SharedStaminaSystem
{
    /// <summary>Проверяет изменение ресурса: положительное значение расходует его, отрицательное восстанавливает.</summary>
    public bool CanChangeStaminaResource(Entity<StaminaComponent?> ent, float amount)
    {
        if (!float.IsFinite(amount) || !Resolve(ent, ref ent.Comp, false))
            return false;

        var damage = GetStaminaDamage(ent, ent.Comp);
        return amount <= 0 || !ent.Comp.Critical && damage + amount < ent.Comp.CritThreshold;
    }

    /// <summary>Списывает или восстанавливает ресурс без сопротивлений урону и глобального множителя урона.</summary>
    public bool TryChangeStaminaResource(Entity<StaminaComponent?> ent, float amount, EntityUid? source = null)
    {
        if (!Resolve(ent, ref ent.Comp, false) || !CanChangeStaminaResource(ent, amount))
            return false;

        var damage = GetStaminaDamage(ent, ent.Comp);
        ent.Comp.StaminaDamage = MathF.Max(0, damage + amount);
        if (ent.Comp.Critical && ent.Comp.StaminaDamage < ent.Comp.CritThreshold)
            ExitStamCrit(ent, ent.Comp);
        if (amount > 0)
            ent.Comp.NextUpdate = Timing.CurTime + TimeSpan.FromSeconds(ent.Comp.Cooldown);
        else if (ent.Comp.NextUpdate < Timing.CurTime)
            ent.Comp.NextUpdate = Timing.CurTime;
        if (ent.Comp.StaminaDamage <= 0 && ent.Comp.AfterCritical)
        {
            ent.Comp.AfterCritical = false;
            _status.TryRemoveStatusEffect(ent, StaminaLow);
        }

        AdjustStatus(ent);
        UpdateStaminaVisuals((ent, ent.Comp));
        EnsureComp<ActiveStaminaComponent>(ent);
        Dirty(ent);
        if (source is { } actor && amount != 0)
            _adminLogger.Add(LogType.Stamina,
                $"{ToPrettyString(actor):actor} changed stamina resource of {ToPrettyString(ent):target} by {-amount}");
        return true;
    }
}
