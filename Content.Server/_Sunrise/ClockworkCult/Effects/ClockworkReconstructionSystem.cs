using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Bible.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Emp;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.EntitySystems;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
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
    private readonly HashSet<EntityUid> _targets = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<ClockworkReconstructionEvent>(OnReconstruction);
        SubscribeLocalEvent<ClockworkMechComponent, ContainerVehicleEntryAttemptEvent>(OnMechEntry);
        SubscribeLocalEvent<ClockworkMechComponent, DamageModifyEvent>(OnMechDamage);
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

            _aura.ApplyEmpToMobAndEquipment(uid, 50000f, TimeSpan.FromSeconds(5), args.Source);
            _stun.TryAddParalyzeDuration(uid, TimeSpan.FromSeconds(5));
        }
    }

    private void ConvertMech(Entity<MechComponent> ent)
    {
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
        _damage.SetAllDamage(ent.Owner, 0);
        _mech.SetIntegrity(ent, ent.Comp.MaxIntegrity, ent.Comp);
        Dirty(ent);
    }

    private void OnMechEntry(Entity<ClockworkMechComponent> ent, ref ContainerVehicleEntryAttemptEvent args)
    {
        if (!HasComp<ClockworkCultistComponent>(args.Entering))
            args.Cancelled = true;
    }

    private void OnMechDamage(Entity<ClockworkMechComponent> ent, ref DamageModifyEvent args)
    {
        var reduced = new DamageSpecifier();
        foreach (var (type, amount) in args.Damage.DamageDict)
            reduced.DamageDict[type] = amount > 0 ? Math.Max(0, amount.Float() - 10) : amount;
        args.Damage = reduced;
    }
}

/// <summary>
/// Мех Ратвара: дополнительная броня и допуск только праведников.
/// </summary>
[RegisterComponent]
public sealed partial class ClockworkMechComponent : Component;
