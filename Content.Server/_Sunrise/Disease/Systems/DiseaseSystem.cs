using System.Diagnostics.CodeAnalysis;
using Content.Server._Sunrise.Disease.Components;
using Content.Server.Administration.Logs;
using Content.Shared._Sunrise.Disease.Components;
using Content.Shared._Sunrise.Disease.Events;
using Content.Shared._Sunrise.Disease.Prototypes;
using Content.Shared.Database;
using Content.Shared.EntityEffects;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Rejuvenate;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Disease.Systems;

/// <summary>
/// Единственный владелец состояния болезней: заражение, развитие, распространение, лечение и иммунитет.
/// Остальные системы меняют состояние болезней только через публичный API этой системы.
/// </summary>
/// <remarks>
/// Только сервер. Состояние болезней не сетевится; клиент видит лишь последствия симптомов.
/// </remarks>
public sealed partial class DiseaseSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private DiseaseRegistrySystem _registry = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedEntityEffectsSystem _effects = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    [Dependency] private EntityQuery<DiseaseCarrierComponent> _carrierQuery = default!;
    [Dependency] private EntityQuery<DiseaseHostComponent> _hostQuery = default!;
    [Dependency] private EntityQuery<InventoryComponent> _inventoryQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

    }

    [SubscribeLocalEvent]
    private void OnRejuvenate(Entity<DiseaseCarrierComponent> ent, ref RejuvenateEvent args)
    {
        CureAll(ent.AsNullable(), DiseaseCureReason.Rejuvenate);
    }

    #region Infection

    /// <summary>
    /// Пытается заразить сущность по указанному пути передачи.
    /// Проверяет, может ли цель заболеть, затем бросает <paramref name="chance"/> с учётом защиты цели.
    /// </summary>
    /// <param name="target">Сущность, подвергшаяся воздействию.</param>
    /// <param name="disease">Болезнь, которой подвергается цель.</param>
    /// <param name="route">Путь передачи. Болезнь должна его поддерживать.</param>
    /// <param name="source">Заражённый носитель или предмет, если есть.</param>
    /// <param name="chance">Шанс заражения до учёта защиты.</param>
    /// <param name="contact">Чем произошёл контакт: от этого зависит, какая экипировка защищает.</param>
    /// <param name="ignoreRoutes"> Заражать, даже если штамм не умеет передаваться этим путём.</param>
    /// <returns>True, если цель заразилась.</returns>
    public bool TryInfect(
        EntityUid target,
        EntityUid disease,
        DiseaseTransmissionRoute route,
        EntityUid? source = null,
        float chance = 1f,
        DiseaseContactKind contact = DiseaseContactKind.Touch,
        bool ignoreRoutes = false)
    {
        if (!CanInfect(target, disease, route, ignoreRoutes))
            return false;

        var multiplier = GetExposureMultiplier(target, disease, route, source, contact);
        if (!_random.Prob(Math.Clamp(chance * multiplier, 0f, 1f)))
            return false;

        return Infect(target, disease, route, source);
    }

    /// <summary>
    /// Проверяет, может ли сущность заразиться болезнью по указанному пути, без учёта защиты и шанса.
    /// </summary>
    /// <remarks>
    /// Умышленное заражение через <see cref="Infect"/>
    /// эту проверку не проходит и работает на любом мобе.
    /// </remarks>
    /// <param name="ignoreRoutes">Не требовать, чтобы штамм поддерживал путь <paramref name="route"/>.</param>
    public bool CanInfect(EntityUid target, EntityUid disease, DiseaseTransmissionRoute route, bool ignoreRoutes = false)
    {
        if (!_hostQuery.HasComp(target))
            return false;

        if (!_registry.TryGetData(disease, out var proto))
            return false;

        if (route == DiseaseTransmissionRoute.None || !ignoreRoutes && (proto.Routes & route) != route)
            return false;

        if (!_mobStateQuery.HasComp(target) || _mobState.IsDead(target))
            return false;

        if (!_whitelist.CheckBoth(target, proto.Blacklist, proto.Whitelist))
            return false;

        return !HasDisease(target, disease) && !HasImmunity(target, disease);
    }

    /// <summary>
    /// Собирает множитель защиты от воздействия с самой цели и её надетой экипировки.
    /// </summary>
    /// <returns>Множитель шанса заражения. Ноль, если воздействие заблокировано.</returns>
    public float GetExposureMultiplier(
        EntityUid target,
        EntityUid disease,
        DiseaseTransmissionRoute route,
        EntityUid? source = null,
        DiseaseContactKind contact = DiseaseContactKind.Touch)
    {
        var ev = new DiseaseExposureAttemptEvent(disease, route, source, contact);
        RaiseLocalEvent(target, ref ev);

        // Надетая экипировка (маски, перчатки) получает то же событие через релей инвентаря.
        if (_inventoryQuery.TryComp(target, out var inventory))
            _inventory.RelayEvent((target, inventory), ref ev);

        return ev.Cancelled ? 0f : MathF.Max(ev.Multiplier, 0f);
    }

    /// <summary>
    /// Заражает сущность без проверок и бросков шанса. Для игровых заражений используйте <see cref="TryInfect"/>.
    /// </summary>
    /// <param name="route"><see cref="DiseaseTransmissionRoute.None"/> для принудительных заражений, например админских.</param>
    /// <returns>False, если болезнь некорректна или сущность уже ею больна.</returns>
    public bool Infect(
        EntityUid target,
        EntityUid disease,
        DiseaseTransmissionRoute route = DiseaseTransmissionRoute.None,
        EntityUid? source = null)
    {
        if (!_registry.TryGetData(disease, out var proto))
            return false;

        if (proto.Stages.Count == 0)
        {
            Log.Error($"Disease {ToPrettyString(disease)} has no stages and cannot infect {ToPrettyString(target)}");
            return false;
        }

        if (HasDisease(target, disease))
            return false;

        var carrier = EnsureComp<DiseaseCarrierComponent>(target);
        if (carrier.Diseases.Count == 0)
            carrier.NextUpdate = _timing.CurTime + UpdateInterval;

        var instance = new DiseaseInstance(disease, _timing.CurTime);
        carrier.Diseases.Add(instance);

        if (source is { } sourceUid)
        {
            _adminLog.Add(LogType.Disease, LogImpact.Medium,
                $"{ToPrettyString(target):target} was infected with {proto.StrainCode} via {route} from {ToPrettyString(sourceUid):source}");
        }
        else
        {
            _adminLog.Add(LogType.Disease, LogImpact.Medium,
                $"{ToPrettyString(target):target} was infected with {proto.StrainCode} via {route}");
        }

        var ev = new DiseaseInfectedEvent(disease, route, source);
        RaiseLocalEvent(target, ref ev);

        EnterStage(target, instance, proto);
        return true;
    }

    #endregion

    #region Queries

    /// <summary>
    /// Проверяет, болеет ли сущность указанной болезнью.
    /// </summary>
    public bool HasDisease(Entity<DiseaseCarrierComponent?> ent, EntityUid disease)
    {
        return _carrierQuery.Resolve(ent, ref ent.Comp, false) && IndexOf(ent.Comp, disease) >= 0;
    }

    /// <summary>
    /// Возвращает состояние болезни у носителя.
    /// </summary>
    public bool TryGetDisease(
        Entity<DiseaseCarrierComponent?> ent,
        EntityUid disease,
        [NotNullWhen(true)] out DiseaseInstance? instance)
    {
        instance = null;
        if (!_carrierQuery.Resolve(ent, ref ent.Comp, false))
            return false;

        var index = IndexOf(ent.Comp, disease);
        if (index < 0)
            return false;

        instance = ent.Comp.Diseases[index];
        return true;
    }

    /// <summary>
    /// Возвращает все болезни сущности. Пусто, если сущность не заражена.
    /// </summary>
    public IReadOnlyList<DiseaseInstance> GetDiseases(Entity<DiseaseCarrierComponent?> ent)
    {
        return _carrierQuery.Resolve(ent, ref ent.Comp, false)
            ? ent.Comp.Diseases
            : Array.Empty<DiseaseInstance>();
    }

    #endregion

    #region Helpers

    private void Cure(Entity<DiseaseCarrierComponent> ent, int index, DiseaseCureReason reason)
    {
        var instance = ent.Comp.Diseases[index];
        ent.Comp.Diseases.RemoveAt(index);
        ResolveSymptoms(ent, instance, fromStage: 0);

        if (reason is DiseaseCureReason.Treatment or DiseaseCureReason.Natural &&
            _registry.TryGetData(instance.Disease, out var proto))
        {
            GrantImmunity(ent, instance.Disease, proto.Immunity);
        }

        _adminLog.Add(LogType.Disease, LogImpact.Low,
            $"{ToPrettyString(ent):target} recovered from {ToPrettyString(instance.Disease)} ({reason})");

        var ev = new DiseaseCuredEvent(instance.Disease, reason);
        RaiseLocalEvent(ent, ref ev);

        if (ent.Comp.Diseases.Count == 0)
            RemComp(ent, ent.Comp);
    }

    private static int IndexOf(DiseaseCarrierComponent carrier, EntityUid disease)
    {
        for (var i = 0; i < carrier.Diseases.Count; i++)
        {
            if (carrier.Diseases[i].Disease == disease)
                return i;
        }

        return -1;
    }

    #endregion
}
