using Content.Server.Popups;
using Content.Shared._Sunrise.Antag;
using Content.Shared.Actions;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Roles;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Antag;

public sealed partial class ClownAntagSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private StatusEffectsSystem _effects = default!;
    [Dependency] private PopupSystem _popup = default!;

    private static readonly EntProtoId ToggleAction = "SunriseActionToggleClownClumsiness";
    private static readonly EntProtoId Clumsy = "StatusEffectClumsyClown";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoleAddedEvent>(args => RefreshAction(args.Mind.OwnedEntity));
        SubscribeLocalEvent<RoleRemovedEvent>(args => RefreshAction(args.Mind.OwnedEntity));
        SubscribeLocalEvent<PermanentStatusEffectsComponent, MindAddedMessage>((uid, _, _) => RefreshAction(uid));
        SubscribeLocalEvent<PermanentStatusEffectsComponent, MindRemovedMessage>((uid, _, _) => RefreshAction(uid));
        SubscribeLocalEvent<PermanentStatusEffectsComponent, ComponentStartup>((uid, _, _) => RefreshAction(uid));
        SubscribeLocalEvent<PermanentStatusEffectsComponent, ComponentShutdown>((uid, _, _) => RemoveAction(uid, restore: false));
        SubscribeLocalEvent<PermanentStatusEffectsComponent, ToggleClownClumsinessEvent>(OnToggle);
    }

    private void RefreshAction(EntityUid? body)
    {
        if (body is not { } uid || TerminatingOrDeleted(uid) ||
            !TryComp<PermanentStatusEffectsComponent>(uid, out var permanent) ||
            !permanent.StatusEffects.Contains(Clumsy))
            return;

        if (!IsAntagonist(uid))
        {
            RemoveAction(uid, restore: true);
            return;
        }

        if (FindAction(uid) == null)
            _actions.AddAction(uid, ToggleAction);
    }

    private bool IsAntagonist(EntityUid uid)
    {
        return _minds.TryGetMind(uid, out var mind, out var component) &&
               component.OwnedEntity == uid && _roles.MindIsAntagonist(mind);
    }

    private EntityUid? FindAction(EntityUid uid)
    {
        foreach (var action in _actions.GetActions(uid))
        {
            if (MetaData(action).EntityPrototype?.ID == ToggleAction.Id)
                return action.Owner;
        }

        return null;
    }

    private void RemoveAction(EntityUid uid, bool restore)
    {
        if (TerminatingOrDeleted(uid) || FindAction(uid) is not { } action)
            return;

        _actions.RemoveAction(action);
        if (restore && !_effects.HasStatusEffect(uid, Clumsy))
            _effects.TrySetStatusEffectDuration(uid, Clumsy);
    }

    private void OnToggle(Entity<PermanentStatusEffectsComponent> ent, ref ToggleClownClumsinessEvent args)
    {
        if (!args.Handled && args.Performer == ent.Owner)
            args.Handled = TryToggle(ent, args.Action.Owner);
    }

    private bool TryToggle(Entity<PermanentStatusEffectsComponent> ent, EntityUid action)
    {
        if (!CanToggle(ent, action))
            return false;

        var focused = _effects.TryGetStatusEffect(ent, Clumsy, out var effect);
        if (effect is { } clumsy)
        {
            // Удаляем сразу, чтобы потеря роли в том же тике могла вернуть эффект.
            Del(clumsy);
        }
        else if (!_effects.TrySetStatusEffectDuration(ent, Clumsy))
            return false;

        _actions.SetToggled(action, focused);
        var message = focused ? "sunrise-clown-antag-focused" : "sunrise-clown-antag-clumsy";
        _popup.PopupEntity(Loc.GetString(message), ent.Owner, ent.Owner);
        return true;
    }

    private bool CanToggle(Entity<PermanentStatusEffectsComponent> ent, EntityUid action)
    {
        return ent.Comp.StatusEffects.Contains(Clumsy) && IsAntagonist(ent.Owner) && FindAction(ent.Owner) == action;
    }
}
