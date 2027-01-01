using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.Power.Components;
using Content.Shared._Sunrise.AlwaysPoweredMap;
using Content.Shared.Power;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;

namespace Content.Server._Sunrise.Weapons.PointDefense;

/// <summary>При потере внешнего питания приостанавливает поворот и автоматическую стрельбу турелей.</summary>
public sealed partial class SunrisePoweredTurretSystem : EntitySystem
{
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private SharedPowerNetSystem _power = default!;

    private const float PowerRetryInterval = 0.25f;
    private float _powerRetryAccumulator;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SunrisePoweredTurretComponent, MapInitEvent>(OnMapInit, after: [typeof(HTNSystem)]);
        SubscribeLocalEvent<SunrisePoweredTurretComponent, PowerChangedEvent>(OnPowerChanged);
        SubscribeLocalEvent<SunrisePoweredTurretComponent, ApcPowerReceiverBatteryChangedEvent>(OnBatteryChanged);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _powerRetryAccumulator += frameTime;
        if (_powerRetryAccumulator < PowerRetryInterval)
            return;

        _powerRetryAccumulator = 0f;
        // После роста нагрузки зарядки сеть может восстановиться без нового события питания.
        var query = EntityQueryEnumerator<SunrisePoweredTurretComponent>();
        while (query.MoveNext(out var uid, out var turret))
        {
            if (turret.Suspended && !Paused(uid))
                TryUpdatePower((uid, turret));
        }
    }

    private void OnMapInit(Entity<SunrisePoweredTurretComponent> ent, ref MapInitEvent args)
    {
        TryUpdatePower(ent);
    }

    private void OnPowerChanged(Entity<SunrisePoweredTurretComponent> ent, ref PowerChangedEvent args)
    {
        TryUpdatePower(ent);
    }

    private void OnBatteryChanged(Entity<SunrisePoweredTurretComponent> ent, ref ApcPowerReceiverBatteryChangedEvent args)
    {
        TryUpdatePower(ent);
    }

    private bool TryUpdatePower(Entity<SunrisePoweredTurretComponent> ent)
    {
        if (!CanUpdatePower(ent))
            return false;

        var htn = Comp<HTNComponent>(ent);
        var receiver = Comp<ApcPowerReceiverComponent>(ent);
        // Заряд боезапаса не заменяет внешнее питание приводов наведения.
        var powered = HasComp<AlwaysPoweredMapComponent>(Transform(ent).MapUid) || _power.IsPoweredCalculate(receiver);
        DoUpdatePower(ent, htn, powered);
        return true;
    }

    private bool CanUpdatePower(Entity<SunrisePoweredTurretComponent> ent)
    {
        return !TerminatingOrDeleted(ent) && HasComp<HTNComponent>(ent) && HasComp<ApcPowerReceiverComponent>(ent);
    }

    private void DoUpdatePower(Entity<SunrisePoweredTurretComponent> ent, HTNComponent htn, bool powered)
    {
        if (!powered)
        {
            if (htn.Enabled)
            {
                _htn.SetHTNEnabled((ent, htn), false);
                ent.Comp.Suspended = true;
            }

            RemComp<NPCRangedCombatComponent>(ent);
        }
        else if (ent.Comp.Suspended)
        {
            _htn.SetHTNEnabled((ent, htn), true);
            ent.Comp.Suspended = false;
        }
    }
}
