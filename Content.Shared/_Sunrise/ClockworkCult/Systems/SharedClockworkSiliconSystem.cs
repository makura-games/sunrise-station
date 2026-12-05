using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StatusEffectNew;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Systems;

/// <summary>
/// Серверное событие выбора заводного шасси неспециализированным боргом-культистом.
/// </summary>
public sealed class SelectClockworkBorgTypeEvent(EntityUid borg) : EntityEventArgs
{
    public readonly EntityUid Borg = borg;
}

/// <summary>
/// Защищает обращённых силиконов и ядра ИИ от ЕМАГа и назначает заводное шасси неспециализированным боргам культа.
/// </summary>
public sealed partial class SharedClockworkSiliconSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private INetManager _net = default!;

    [Dependency] private EntityQuery<BorgChassisComponent> _borgQuery = default!;
    [Dependency] private EntityQuery<BorgSwitchableTypeComponent> _switchableTypeQuery = default!;
    [Dependency] private EntityQuery<CogscarabComponent> _scarabQuery = default!;
    [Dependency] private EntityQuery<SiliconLawProviderComponent> _lawProviderQuery = default!;
    [Dependency] private EntityQuery<StationAiHeldComponent> _aiHeldQuery = default!;
    [Dependency] private EntityQuery<StationAiCoreComponent> _aiCoreQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkCultistComponent, MapInitEvent>(OnCultistMapInit);
        SubscribeLocalEvent<ClockworkCultistComponent, BeforeGotEmaggedEvent>(OnCultSiliconBeforeGotEmagged);
        SubscribeLocalEvent<ClockworkConvertedAiCoreComponent, BeforeGotEmaggedEvent>(OnConvertedAiCoreBeforeGotEmagged);
        SubscribeLocalEvent<BorgSwitchableTypeComponent, BoundUserInterfaceMessageAttempt>(OnBorgBuiAttempt);
        SubscribeLocalEvent<ClockworkCultistComponent, BorgToggleSelectTypeEvent>(
            OnCultBorgSelectTypeAction,
            before: [typeof(SharedBorgSwitchableTypeSystem)]);
    }

    private void OnCultistMapInit(Entity<ClockworkCultistComponent> ent, ref MapInitEvent args)
    {
        ApplyBorgNightVision(ent.Owner);
    }

    /// <summary>Добавляет культовый источник ПНВ обращённому боргу.</summary>
    public void ApplyBorgNightVision(EntityUid uid, EntProtoId? prototype = null)
    {
        if (!_net.IsServer || !_borgQuery.HasComp(uid) || _scarabQuery.HasComp(uid) ||
            !TryComp<ClockworkCultistComponent>(uid, out var cultist))
            return;

        var effect = prototype ?? cultist.BorgNightVisionEffect;
        if (cultist.AppliedBorgNightVisionEffect is { } previous && previous != effect)
            RemoveBorgNightVision(uid);

        cultist.BorgNightVisionEffect = effect;
        if (_statusEffects.TrySetStatusEffectDuration(uid, effect))
            cultist.AppliedBorgNightVisionEffect = effect;
    }

    /// <summary>Удаляет источник ПНВ культа при деконверсии борга.</summary>
    public void RemoveBorgNightVision(EntityUid uid)
    {
        if (!_net.IsServer || TerminatingOrDeleted(uid) ||
            !TryComp<ClockworkCultistComponent>(uid, out var cultist))
            return;

        var prototype = cultist.AppliedBorgNightVisionEffect ?? cultist.BorgNightVisionEffect;
        cultist.AppliedBorgNightVisionEffect = null;
        if (_statusEffects.TryGetStatusEffect(uid, prototype, out var effect))
        {
            Del(effect.Value);
        }
    }

    private void OnBorgBuiAttempt(Entity<BorgSwitchableTypeComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.UiKey.Equals(BorgSwitchableTypeUiKey.SelectBorgType) && HasComp<ClockworkCultistComponent>(ent))
            args.Cancel();
    }

    private void OnCultBorgSelectTypeAction(Entity<ClockworkCultistComponent> ent, ref BorgToggleSelectTypeEvent args)
    {
        if (args.Handled)
            return;

        if (!_switchableTypeQuery.TryGetComponent(ent.Owner, out var switchable)
            || switchable.SelectedBorgType != null
            || !_borgQuery.HasComp(ent.Owner)
            || _scarabQuery.HasComp(ent.Owner))
        {
            return;
        }

        args.Handled = true;
        if (_net.IsServer)
            RaiseLocalEvent(new SelectClockworkBorgTypeEvent(ent.Owner));
    }

    private void OnCultSiliconBeforeGotEmagged(Entity<ClockworkCultistComponent> ent, ref BeforeGotEmaggedEvent args)
    {
        if (args.Cancelled)
            return;

        if (!_borgQuery.HasComp(ent.Owner)
            && !_lawProviderQuery.HasComp(ent.Owner)
            && !_aiHeldQuery.HasComp(ent.Owner)
            && !_aiCoreQuery.HasComp(ent.Owner))
        {
            return;
        }

        BlockEmag(ent.Owner, ref args);
    }

    private void OnConvertedAiCoreBeforeGotEmagged(Entity<ClockworkConvertedAiCoreComponent> ent, ref BeforeGotEmaggedEvent args)
    {
        if (args.Cancelled)
            return;

        BlockEmag(ent.Owner, ref args);
    }

    private void BlockEmag(EntityUid target, ref BeforeGotEmaggedEvent args)
    {
        args.Cancelled = true;

        _popup.PopupEntity(
            Loc.GetString("clockwork-silicon-emag-blocked"),
            target,
            args.UserUid,
            PopupType.MediumCaution);
    }
}
