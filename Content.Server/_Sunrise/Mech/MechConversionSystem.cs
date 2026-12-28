using Content.Shared._Sunrise.Mech;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.StatusEffectNew;
using Content.Shared.Vehicle.Systems;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Mech;

/// <summary>Безопасно меняет принадлежность меха, извлекает чужого пилота и обслуживает обращённую модель.</summary>
public sealed partial class MechConversionSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private VehicleSystem _vehicles = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedMechSystem _mechs = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StatusEffectsSystem _status = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ConvertedMechComponent, ContainerIsInsertingAttemptEvent>(OnEntry);
        SubscribeLocalEvent<ConvertedMechComponent, DamageModifyEvent>(OnDamage);
        SubscribeLocalEvent<ConvertedMechComponent, ExaminedEvent>(OnExamined);
    }

    /// <summary>Проверяет профиль и защиту модели без изменения сущности.</summary>
    public bool CanConvert(Entity<MechComponent?> entity, ProtoId<MechConversionPrototype> profile, bool quiet = false)
    {
        if (!Resolve(entity, ref entity.Comp, false) || TerminatingOrDeleted(entity) ||
            EntityManager.IsQueuedForDeletion(entity) || !_prototypes.TryIndex(profile, out var settings))
            return false;

        if (!_whitelist.IsWhitelistPass(settings.Blacklist, entity))
            return true;

        if (!quiet && settings.ProtectionPopup is { } message)
            _popup.PopupEntity(Loc.GetString(message), entity);
        return false;
    }

    /// <summary>Извлекает несовместимого пилота до смены доступа; повторное обращение ремонтирует мех.</summary>
    public bool TryConvert(Entity<MechComponent?> entity, ProtoId<MechConversionPrototype> profile, bool quiet = false)
    {
        if (!CanConvert(entity, profile, quiet) || !_prototypes.TryIndex(profile, out var settings))
            return false;

        var mech = Comp<MechComponent>(entity);
        if (TryComp<ConvertedMechComponent>(entity, out var previous) && previous.Profile == profile)
        {
            Repair((entity.Owner, mech), settings.RepairFraction);

            return true;
        }

        if (_vehicles.TryGetOperator(entity.Owner, out var pilot) &&
            !_whitelist.IsWhitelistPassOrNull(settings.OperatorWhitelist, pilot.Value.Owner))
        {
            var occupant = pilot.Value.Owner;
            if (!_vehicles.TryExit(entity.Owner))
                return false;

            var sleep = GetPilotSleep(entity.Owner, settings);
            if (sleep > TimeSpan.Zero)
                _status.TryAddStatusEffectDuration(occupant, settings.PilotSleepEffect, sleep);
        }

        var converted = EnsureComp<ConvertedMechComponent>(entity);
        converted.Profile = profile;
        Dirty(entity, converted);

        if (settings.Emag)
        {
            var emagged = EnsureComp<EmaggedComponent>(entity);
            emagged.EmagType |= EmagType.All;
            Dirty(entity, emagged);
        }

        if (settings.UnlockEquipment)
            mech.EquipmentWhitelist = null;
        if (settings.ClearAccess && TryComp<AccessReaderComponent>(entity, out var reader))
            _access.TryClearAccesses((entity.Owner, reader));
        Dirty(entity.Owner, mech);
        EntityManager.AddComponents(entity, settings.Components, false);

        return true;
    }

    private TimeSpan GetPilotSleep(EntityUid uid, MechConversionPrototype settings)
    {
        if (MetaData(uid).EntityPrototype is not { } prototype || settings.PilotSleepByModel.Count == 0)
            return settings.PilotSleep;

        if (settings.PilotSleepByModel.TryGetValue(prototype.ID, out var direct))
            return direct;

        foreach (var (id, _) in _prototypes.EnumerateAllParents<EntityPrototype>(prototype.ID))
        {
            if (settings.PilotSleepByModel.TryGetValue(id, out var duration))
                return duration;
        }

        return settings.PilotSleep;
    }

    private void OnEntry(Entity<ConvertedMechComponent> entity, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Cancelled || !_vehicles.TryGetOperatorContainer(entity.Owner, out var seat) || args.Container != seat)
            return;

        if (_prototypes.TryIndex(entity.Comp.Profile, out var settings) &&
            !_whitelist.IsWhitelistPassOrNull(settings.OperatorWhitelist, args.EntityUid))
            args.Cancel();
    }

    private void OnDamage(Entity<ConvertedMechComponent> entity, ref DamageModifyEvent args)
    {
        if (_prototypes.TryIndex(entity.Comp.Profile, out var settings) &&
            settings.DamageModifierSet is { } id && _prototypes.TryIndex(id, out var set))
            args.Damage = DamageSpecifier.ApplyModifierSet(args.Damage, set, args.ArmorPenetration, args.CanHeal);
    }

    private void OnExamined(Entity<ConvertedMechComponent> entity, ref ExaminedEvent args)
    {
        if (_prototypes.TryIndex(entity.Comp.Profile, out var settings) && settings.ExamineText is { } text)
            args.PushMarkup(Loc.GetString(text));
    }

    private void Repair(Entity<MechComponent> entity, float fraction)
    {
        if (!TryComp<DamageableComponent>(entity, out var damageable))
            return;

        var remaining = entity.Comp.MaxIntegrity * Math.Clamp(fraction, 0, 1);
        var damage = _damage.GetPositiveDamage((entity.Owner, damageable));
        var types = new List<ProtoId<DamageTypePrototype>>(damage.DamageDict.Keys);
        types.Sort(static (left, right) => StringComparer.Ordinal.Compare(left.Id, right.Id));

        foreach (var type in types)
        {
            var healed = FixedPoint2.Min(FixedPoint2.Max(damage.DamageDict[type], FixedPoint2.Zero), remaining);
            damage.DamageDict[type] -= healed;
            remaining -= healed;
        }

        _damage.SetDamage((entity.Owner, damageable), damage);
        _mechs.SetIntegrity(entity.Owner, entity.Comp.MaxIntegrity - damage.GetTotal(), entity.Comp);
    }
}
