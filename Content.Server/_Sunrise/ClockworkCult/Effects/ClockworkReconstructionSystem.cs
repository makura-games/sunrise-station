using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Bible.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Emp;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.EntitySystems;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Stunnable;
using Content.Shared.Vehicle;
using Content.Shared.Vehicle.Systems;

namespace Content.Server._Sunrise.ClockworkCult.Effects;

/// <summary>
/// Обращает живые силиконы и мехи, наказывает незащищённых врагов базовой реконструкцией.
/// </summary>
public sealed partial class ClockworkReconstructionSystem : EntitySystem
{
    [Dependency] private ClockworkAuraSystem _aura = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedMechSystem _mech = default!;
    [Dependency] private VehicleSystem _vehicle = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    private readonly HashSet<EntityUid> _targets = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<ClockworkReconstructionEvent>(OnReconstruction);
        SubscribeLocalEvent<ClockworkMechComponent, ContainerVehicleEntryAttemptEvent>(OnMechEntry);
        SubscribeLocalEvent<ClockworkMechComponent, DamageModifyEvent>(OnMechDamage);
        SubscribeLocalEvent<ClockworkMechComponent, ExaminedEvent>(OnMechExamined);
    }

    private void OnReconstruction(ClockworkReconstructionEvent args)
    {
        if (!float.IsFinite(args.Radius) || args.Radius <= 0)
            return;
        _aura.CollectTargets(args.Center, args.Radius, _targets);
        foreach (var uid in _targets)
        {
            if (TryComp<MechComponent>(uid, out var mech))
            {
                if (args.ConvertMechs)
                    ConvertMech((uid, mech));
                continue;
            }

            if (HasComp<ClockworkCultistComponent>(uid) ||
                (TryComp<MobStateComponent>(uid, out var state) && _mobState.IsDead(uid, state)))
                continue;

            if (HasComp<BorgChassisComponent>(uid) || HasComp<StationAiCoreComponent>(uid))
            {
                RaiseLocalEvent(new ConvertSiliconToClockworkEvent(uid, args.Source));
                continue;
            }

            if (!HasComp<HumanoidProfileComponent>(uid) || HasComp<BibleUserComponent>(uid))
                continue;

            _aura.ApplyEmpToMobAndEquipment(uid, args.HumanoidEmpEnergy, args.HumanoidEmpDuration, args.Source);
            _stun.TryAddParalyzeDuration(uid, args.HumanoidParalyzeDuration);
        }
    }

    private void ConvertMech(Entity<MechComponent> ent)
    {
        if (TryComp<ClockworkMechProtectionComponent>(ent, out var protection))
        {
            _popup.PopupEntity(Loc.GetString(protection.Popup), ent.Owner);
            return;
        }

        if (TryComp<ClockworkMechComponent>(ent, out var clockwork))
        {
            RepairMech(ent, clockwork);
            return;
        }

        // Чужого пилота извлекаем штатным API до изменения доступа; отказ сохраняет исходный мех.
        if (_vehicle.TryGetOperator(ent.Owner, out var pilot) &&
            !HasComp<ClockworkCultistComponent>(pilot.Value.Owner) && !_vehicle.TryExit(ent.Owner))
            return;

        EnsureComp<ClockworkMechComponent>(ent);
        var emagged = EnsureComp<EmaggedComponent>(ent);
        emagged.EmagType |= EmagType.All;
        Dirty(ent.Owner, emagged);
        ent.Comp.EquipmentWhitelist = null;
        if (TryComp<AccessReaderComponent>(ent, out var reader))
            _access.TryClearAccesses((ent, reader));
        Dirty(ent);
    }

    private void RepairMech(Entity<MechComponent> ent, ClockworkMechComponent clockwork)
    {
        if (!TryComp<DamageableComponent>(ent, out var damageable))
            return;

        var damage = _damage.GetPositiveDamage((ent.Owner, damageable));
        var targetIntegrity = FixedPoint2.Clamp(ent.Comp.Integrity + ent.Comp.MaxIntegrity * Math.Clamp(clockwork.RepairFraction, 0f, 1f),
            FixedPoint2.Zero, ent.Comp.MaxIntegrity);
        var targetDamage = ent.Comp.MaxIntegrity - targetIntegrity;
        var totalDamage = damage.GetTotal();
        var remainingRepair = FixedPoint2.Max(FixedPoint2.Zero, totalDamage - targetDamage);
        var repaired = new DamageSpecifier(damage);
        foreach (var (type, amount) in damage.DamageDict)
        {
            var healed = FixedPoint2.Min(amount, remainingRepair);
            repaired.DamageDict[type] -= healed;
            remainingRepair -= healed;
        }

        if (totalDamage < targetDamage)
            repaired.DamageDict[clockwork.IntegrityDamageType] = repaired.DamageDict.GetValueOrDefault(clockwork.IntegrityDamageType) + targetDamage - totalDamage;

        // Прямое обновление урона даёт точный ремонт без разброса и общих множителей лечения.
        _damage.SetDamage((ent.Owner, damageable), repaired);
        _mech.SetIntegrity(ent.Owner, targetIntegrity, ent.Comp);
    }

    private void OnMechExamined(Entity<ClockworkMechComponent> ent, ref ExaminedEvent args)
    {
        if (!TryComp<ClockworkMechAppearanceComponent>(ent, out var appearance) || appearance.BaseState == null)
            args.PushMarkup(Loc.GetString(ent.Comp.ExamineText));
    }

    private void OnMechEntry(Entity<ClockworkMechComponent> ent, ref ContainerVehicleEntryAttemptEvent args)
    {
        if (!HasComp<ClockworkCultistComponent>(args.Entering))
            args.Cancelled = true;
    }

    private void OnMechDamage(Entity<ClockworkMechComponent> ent, ref DamageModifyEvent args)
    {
        var reduced = new DamageSpecifier();
        var bonus = Math.Clamp(ent.Comp.ResistanceBonus, 0f, 1f) * (1f - Math.Clamp(args.ArmorPenetration, 0f, 1f));
        foreach (var (type, amount) in args.Damage.DamageDict)
        {
            // Прибавляем пункты сопротивления, сохраняя уже применённую броню и отрицательное лечение.
            reduced.DamageDict[type] = amount > 0
                ? FixedPoint2.Max(FixedPoint2.Zero, amount - args.UnmodifiedDamage.DamageDict.GetValueOrDefault(type) * bonus)
                : amount;
        }
        args.Damage = reduced;
    }
}
