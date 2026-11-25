using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Network;

namespace Content.Shared._Sunrise.ClockworkCult.Systems;

/// <summary>
/// Event raised on the server when an unspecialized cultist borg triggers type selection to become a Clocked Borg.
/// </summary>
public sealed class SelectClockworkBorgTypeEvent(EntityUid borg) : EntityEventArgs
{
    public readonly EntityUid Borg = borg;
}

/// <summary>
/// Protects converted clockwork silicons and AI cores from being emagged and forces unspecialized cult borgs into the Clockwork chassis.
/// </summary>
public sealed partial class SharedClockworkSiliconSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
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

        SubscribeLocalEvent<ClockworkCultistComponent, BeforeGotEmaggedEvent>(OnCultSiliconBeforeGotEmagged);
        SubscribeLocalEvent<ClockworkConvertedAiCoreComponent, BeforeGotEmaggedEvent>(OnConvertedAiCoreBeforeGotEmagged);
        SubscribeLocalEvent<ClockworkCultistComponent, BeforeBorgSelectTypeEvent>(OnCultBorgBeforeSelectType);
        SubscribeLocalEvent<ClockworkCultistComponent, BorgToggleSelectTypeEvent>(
            OnCultBorgSelectTypeAction,
            before: [typeof(SharedBorgSwitchableTypeSystem)]);
    }

    private void OnCultBorgBeforeSelectType(Entity<ClockworkCultistComponent> ent, ref BeforeBorgSelectTypeEvent args)
    {
        args.Cancelled = true;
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
