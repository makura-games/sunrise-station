using Content.Server._Sunrise.Silicons.Laws.Components;
using Content.Server.Administration.Logs;
using Content.Shared._Sunrise.Silicons;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.Laws;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Content.Shared.Wires;

namespace Content.Server._Sunrise.Silicons;

public sealed partial class StationAiBorgParentSystem
{
    private const float ResetDurationSeconds = 8f;

    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;

    private void InitializeReset()
    {
        SubscribeLocalEvent<BorgTransponderComponent, SiliconEmaggedEvent>(OnBorgEmagged);
        SubscribeLocalEvent<BorgChassisComponent, BorgResetDoAfterEvent>(OnBorgResetDoAfter);
    }

    private void OnBorgEmagged(Entity<BorgTransponderComponent> ent, ref SiliconEmaggedEvent args)
    {
        // Снимаем реальную блокировку без уведомления ИИ и оставляем её фейковой в панели.
        if (!HasComp<BorgLockdownComponent>(ent.Owner))
            return;

        RemComp<BorgLockdownComponent>(ent.Owner);
        _borg.SetFakeLocked(ent, true);
        _popup.PopupEntity(Loc.GetString("station-ai-emag-lock-bypassed"), ent.Owner, ent.Owner, PopupType.LargeCaution);
    }

    private void AddResetBorgVerb(Entity<BorgChassisComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Using is not { } tool)
            return;

        if (!CanResetBorg(ent.Owner, args.User, tool))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("station-ai-borg-reset-verb"),
            Act = () => TryStartBorgReset(ent.Owner, user, tool),
        });
    }

    /// <summary>
    /// Проверяет, можно ли сбросить прошивку станционного киборга (открытая панель и мультитул).
    /// Доступно на любом станционном шасси, чтобы сам верб не выдавал взлом.
    /// </summary>
    public bool CanResetBorg(EntityUid borg, EntityUid user, EntityUid tool)
    {
        return !TerminatingOrDeleted(borg) &&
               !TerminatingOrDeleted(user) &&
               !TerminatingOrDeleted(tool) &&
               borg != user &&
               HasComp<BorgChassisComponent>(borg) &&
               HasComp<BorgTransponderComponent>(borg) &&
               _faction.IsMember(borg, Crew) &&
               TryComp<WiresPanelComponent>(borg, out var panel) && panel.Open &&
               _tools.HasQuality(tool, SharedToolSystem.PulseQuality) &&
               _interaction.InRangeUnobstructed(user, borg);
    }

    public bool TryStartBorgReset(EntityUid borg, EntityUid user, EntityUid tool)
    {
        if (!CanResetBorg(borg, user, tool))
            return false;

        return _tools.UseTool(tool, user, borg, ResetDurationSeconds, [SharedToolSystem.PulseQuality], new BorgResetDoAfterEvent());
    }

    private void OnBorgResetDoAfter(Entity<BorgChassisComponent> ent, ref BorgResetDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } tool)
            return;

        if (!CanResetBorg(ent.Owner, args.User, tool))
            return;

        args.Handled = true;
        DoResetBorg(ent.Owner, args.User);
    }

    internal void DoResetBorg(EntityUid borg, EntityUid user)
    {
        var wasEmagged = _emag.CheckFlag(borg, EmagType.Interaction);
        var hasProvider = TryComp<SiliconLawProviderComponent>(borg, out var provider);
        var wasSubverted = hasProvider && provider!.Subverted;

        if (TryComp<EmaggedComponent>(borg, out var emagged))
        {
            emagged.EmagType &= ~EmagType.Interaction;
            if (emagged.EmagType == EmagType.None)
                RemComp<EmaggedComponent>(borg);
            else
                Dirty(borg, emagged);
        }

        if (wasEmagged || wasSubverted)
            RemComp<BlockLawChangeComponent>(borg);

        if (TryComp<BorgTransponderComponent>(borg, out var transmitter))
            _borg.ResetFakeState((borg, transmitter));

        RemComp<BorgLockdownComponent>(borg);

        if (TryComp<BorgAiParentComponent>(borg, out var link))
            link.WasConnected = false;

        var parent = ResolveParent(borg, out _);
        if (hasProvider && (wasEmagged || wasSubverted))
        {
            var aiLaws = parent is { } brain && HasComp<SiliconLawBoundComponent>(brain)
                ? _laws.GetLaws(brain)
                : null;
            _laws.ResetBorgLawsToCrew((borg, provider!), aiLaws);
        }
        else if (parent is { } brain && TryComp<BorgAiParentComponent>(borg, out var activeLink))
        {
            Synchronize(borg, brain, activeLink);
        }

        _popup.PopupEntity(Loc.GetString("station-ai-borg-reset-done"), borg, user, PopupType.Medium);
        if (wasEmagged || wasSubverted)
            _popup.PopupEntity(Loc.GetString("station-ai-borg-reset-target"), borg, borg, PopupType.Medium);

        _adminLog.Add(LogType.Action, LogImpact.High,
            $"{ToPrettyString(user):user} reset firmware of {ToPrettyString(borg):target} (wasEmagged={wasEmagged}, wasSubverted={wasSubverted})");
    }
}
