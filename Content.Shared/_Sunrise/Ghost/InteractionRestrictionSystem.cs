using Content.Shared.Actions;
using Content.Shared.Hands;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory.Events;
using Content.Shared.Item;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Content.Shared.UserInterface;

namespace Content.Shared._Sunrise.Ghost;

/// <summary>
/// Система управления компонентом <see cref="InteractionRestrictionComponent"/>.
/// Позволяет сущности (например, агосту) временно запрещать себе взаимодействие с миром.
/// </summary>
public sealed partial class InteractionRestrictionSystem : EntitySystem
{
    // Базовая логика самозапрета на взаимодействие и обработка попыток действий.
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private EntityQuery<ActivatableUIComponent> _activatableUiQuery = default!;
    [Dependency] private EntityQuery<PullableComponent> _pullableQuery = default!;
    [Dependency] private EntityQuery<PullerComponent> _pullerQuery = default!;
    [Dependency] private EntityQuery<UserInterfaceUserComponent> _uiUserQuery = default!;

    [SubscribeLocalEvent]
    private void OnMapInit(Entity<InteractionRestrictionComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent.Owner, ref ent.Comp.InteractionToggleActionEntity, ent.Comp.InteractionToggleAction);
        // Самозапрет по умолчанию включён, поэтому сразу показываем кнопку в активном состоянии.
        _actions.SetToggled(ent.Comp.InteractionToggleActionEntity, ent.Comp.InteractionRestricted);
        Dirty(ent.Owner, ent.Comp);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<InteractionRestrictionComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent.Owner, ent.Comp.InteractionToggleActionEntity);
    }

    [SubscribeLocalEvent]
    private void OnToggleInteraction(Entity<InteractionRestrictionComponent> ent, ref ToggleInteractionRestrictionActionEvent args)
    {
        if (args.Handled)
            return;

        if (!TryToggleInteraction(ent))
            return;

        args.Handled = true;
    }

    [SubscribeLocalEvent]
    private void OnInteractionAttempt(Entity<InteractionRestrictionComponent> ent, ref InteractionAttemptEvent args)
    {
        // Взаимодействие с самим собой (Target == ent.Owner, например собственные BUI консолей) запрет блокировать
        // не должен, иначе агост не сможет пользоваться консолями.
        // Кнопки агоста (в том числе переключатель самозапрета) используют checkCanInteract: false и сюда не попадают.
        // Проверку без цели (Target == null) пропускать нельзя: через неё проходит, например, строительство.
        if (args.Target == ent.Owner)
            return;

        if (ent.Comp.InteractionRestricted)
            args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnUseAttempt(Entity<InteractionRestrictionComponent> ent, ref UseAttemptEvent args)
    {
        CancelIfRestricted(ent, args);
    }

    [SubscribeLocalEvent]
    private void OnPickupAttempt(Entity<InteractionRestrictionComponent> ent, ref PickupAttemptEvent args)
    {
        CancelIfRestricted(ent, args);
    }

    [SubscribeLocalEvent]
    private void OnDropAttempt(Entity<InteractionRestrictionComponent> ent, ref DropAttemptEvent args)
    {
        CancelIfRestricted(ent, args);
    }

    [SubscribeLocalEvent]
    private void OnAttackAttempt(Entity<InteractionRestrictionComponent> ent, ref AttackAttemptEvent args)
    {
        CancelIfRestricted(ent, args);
    }

    [SubscribeLocalEvent]
    private void OnThrowAttempt(Entity<InteractionRestrictionComponent> ent, ref ThrowAttemptEvent args)
    {
        CancelIfRestricted(ent, args);
    }

    [SubscribeLocalEvent]
    private void OnEquipAttempt(Entity<InteractionRestrictionComponent> ent, ref IsEquippingAttemptEvent args)
    {
        CancelIfRestricted(ent, args);
    }

    [SubscribeLocalEvent]
    private void OnUnequipAttempt(Entity<InteractionRestrictionComponent> ent, ref IsUnequippingAttemptEvent args)
    {
        CancelIfRestricted(ent, args);
    }

    [SubscribeLocalEvent]
    private void OnUserOpenActivatableUiAttempt(Entity<InteractionRestrictionComponent> ent, ref UserOpenActivatableUIAttemptEvent args)
    {
        // Собственные интерфейсы агоста остаются доступны, а внешние singleUser-консоли нельзя занимать при самозапрете.
        if (!ent.Comp.InteractionRestricted || args.Target == ent.Owner)
            return;

        if (_activatableUiQuery.TryComp(args.Target, out var aui) && aui.SingleUser)
            args.Cancel();
    }

    /// <summary>
    /// Пытается переключить самозапрет на взаимодействие с миром.
    /// </summary>
    public bool TryToggleInteraction(Entity<InteractionRestrictionComponent> ent)
    {
        if (!CanToggleInteraction(ent))
            return false;

        return TrySetInteractionRestricted(ent, !ent.Comp.InteractionRestricted);
    }

    /// <summary>
    /// Проверяет, можно ли переключить самозапрет на взаимодействие.
    /// </summary>
    public bool CanToggleInteraction(Entity<InteractionRestrictionComponent> ent)
    {
        return CanSetInteractionRestricted(ent, !ent.Comp.InteractionRestricted);
    }

    /// <summary>
    /// Пытается включить или выключить самозапрет на взаимодействие с миром.
    /// </summary>
    public bool TrySetInteractionRestricted(Entity<InteractionRestrictionComponent> ent, bool value)
    {
        if (!CanSetInteractionRestricted(ent, value))
            return false;

        // Перед включением запрета прекращаем активное перетаскивание; если остановить не удалось — состояние не меняем.
        if (value
            && _pullerQuery.TryComp(ent, out var puller)
            && puller.Pulling is { } pulled
            && _pullableQuery.TryComp(pulled, out var pullable)
            && !_pulling.TryStopPull(pulled, pullable, ent.Owner))
        {
            return false;
        }

        if (value)
            CloseExternalSingleUserUis(ent.Owner);

        SetInteractionRestricted(ent, value);
        return true;
    }

    /// <summary>
    /// Проверяет, можно ли изменить состояние самозапрета на взаимодействие.
    /// </summary>
    public bool CanSetInteractionRestricted(Entity<InteractionRestrictionComponent> ent, bool value)
    {
        return ent.Comp.InteractionRestricted != value;
    }

    private void SetInteractionRestricted(Entity<InteractionRestrictionComponent> ent, bool value)
    {
        ent.Comp.InteractionRestricted = value;
        Dirty(ent.Owner, ent.Comp);

        _actions.SetToggled(ent.Comp.InteractionToggleActionEntity, value);

        var message = Loc.GetString(value
            ? "admin-ghost-interaction-restricted-on"
            : "admin-ghost-interaction-restricted-off");

        _popup.PopupEntity(message, ent.Owner, ent.Owner);
    }

    private void CloseExternalSingleUserUis(EntityUid user)
    {
        if (!_uiUserQuery.TryComp(user, out var uiUser) || uiUser.OpenInterfaces.Count == 0)
            return;

        List<(EntityUid Target, Enum Key)>? toClose = null;
        foreach (var (target, keys) in uiUser.OpenInterfaces)
        {
            if (target == user
                || !_activatableUiQuery.TryComp(target, out var aui)
                || !aui.SingleUser
                || aui.Key == null
                || !keys.Contains(aui.Key))
            {
                continue;
            }

            toClose ??= new List<(EntityUid, Enum)>();
            toClose.Add((target, aui.Key));
        }

        if (toClose == null)
            return;

        foreach (var (target, key) in toClose)
        {
            _ui.CloseUi(target, key, user);
        }
    }

    private void CancelIfRestricted(Entity<InteractionRestrictionComponent> ent, CancellableEntityEventArgs args)
    {
        if (ent.Comp.InteractionRestricted)
            args.Cancel();
    }
}
