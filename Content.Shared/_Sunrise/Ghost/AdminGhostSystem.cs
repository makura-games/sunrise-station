using Content.Shared.Actions;
using Content.Shared.Hands;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Robust.Shared.Network;

namespace Content.Shared._Sunrise.Ghost;

/// <summary>
/// System for <see cref="AdminGhostComponent"/>.
/// Lets an admin ghost forbid itself from interacting with the world.
/// </summary>
public sealed partial class AdminGhostSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<AdminGhostComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<AdminGhostComponent, ComponentShutdown>(OnShutdown);

        SubscribeLocalEvent<AdminGhostComponent, ToggleAdminGhostInteractionActionEvent>(OnToggleInteraction);

        // Тот же набор действий, который обычным призракам запрещает GhostComponent.CanGhostInteract.
        SubscribeLocalEvent<AdminGhostComponent, InteractionAttemptEvent>(OnInteractionAttempt);
        SubscribeLocalEvent<AdminGhostComponent, UseAttemptEvent>(OnUseAttempt);
        SubscribeLocalEvent<AdminGhostComponent, PickupAttemptEvent>(OnPickupAttempt);
        SubscribeLocalEvent<AdminGhostComponent, DropAttemptEvent>(OnDropAttempt);
        SubscribeLocalEvent<AdminGhostComponent, AttackAttemptEvent>(OnAttackAttempt);
    }

    private void OnMapInit(Entity<AdminGhostComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent.Owner, ref ent.Comp.InteractionToggleActionEntity, ent.Comp.InteractionToggleAction);
        // Самозапрет по умолчанию включён, поэтому сразу показываем кнопку в активном состоянии.
        _actions.SetToggled(ent.Comp.InteractionToggleActionEntity, ent.Comp.InteractionRestricted);
        Dirty(ent.Owner, ent.Comp);
    }

    private void OnShutdown(Entity<AdminGhostComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent.Owner, ent.Comp.InteractionToggleActionEntity);
    }

    private void OnToggleInteraction(Entity<AdminGhostComponent> ent, ref ToggleAdminGhostInteractionActionEvent args)
    {
        if (args.Handled)
            return;

        // Кулдаун кнопки после нажатия: следующее нажатие доступно только через несколько секунд.
        // Задаём именно задержку использования, потому что сам кулдаун действия снимается сразу после выполнения.
        _actions.SetUseDelay(ent.Comp.InteractionToggleActionEntity, ent.Comp.ToggleCooldown);

        args.Handled = true;

        // Состояние меняет только сервер, клиент получает его через синхронизацию компонента.
        if (!_net.IsServer)
            return;

        // Само переключение происходит сразу, без задержки.
        TrySetInteractionRestricted((ent.Owner, ent.Comp), !ent.Comp.InteractionRestricted);
    }

    private void OnInteractionAttempt(Entity<AdminGhostComponent> ent, ref InteractionAttemptEvent args)
    {
        // Проверка возможности выполнить собственное действие (Target == null) — это кнопки самого агоста
        // (переключение самозапрета, интерфейсы консолей). Их запрет блокировать не должен, иначе агост
        // не сможет снять запрет. Блокируем только взаимодействие с объектами мира.
        if (args.Target == null)
            return;

        if (ent.Comp.InteractionRestricted)
            args.Cancelled = true;
    }

    private void OnUseAttempt(Entity<AdminGhostComponent> ent, ref UseAttemptEvent args)
    {
        CancelIfRestricted(ent, args);
    }

    private void OnPickupAttempt(Entity<AdminGhostComponent> ent, ref PickupAttemptEvent args)
    {
        CancelIfRestricted(ent, args);
    }

    private void OnDropAttempt(Entity<AdminGhostComponent> ent, ref DropAttemptEvent args)
    {
        CancelIfRestricted(ent, args);
    }

    private void OnAttackAttempt(Entity<AdminGhostComponent> ent, ref AttackAttemptEvent args)
    {
        CancelIfRestricted(ent, args);
    }

    private void CancelIfRestricted(Entity<AdminGhostComponent> ent, CancellableEntityEventArgs args)
    {
        if (ent.Comp.InteractionRestricted)
            args.Cancel();
    }

    /// <summary>
    /// Tries to enable or disable the self-restriction on interacting with the world.
    /// </summary>
    public bool TrySetInteractionRestricted(Entity<AdminGhostComponent?> ent, bool value)
    {
        if (!Resolve(ent, ref ent.Comp))
            return false;

        if (!CanSetInteractionRestricted(ent, value))
            return false;

        SetInteractionRestricted((ent.Owner, ent.Comp), value);
        return true;
    }

    /// <summary>
    /// Checks whether the self-restriction state can be changed.
    /// </summary>
    public bool CanSetInteractionRestricted(Entity<AdminGhostComponent?> ent, bool value)
    {
        return Resolve(ent, ref ent.Comp)
               && ent.Comp.InteractionRestricted != value;
    }

    /// <summary>
    /// Enables or disables the self-restriction on interacting with the world.
    /// </summary>
    private void SetInteractionRestricted(Entity<AdminGhostComponent> ent, bool value)
    {
        ent.Comp.InteractionRestricted = value;
        Dirty(ent.Owner, ent.Comp);

        if (value
            && TryComp<PullerComponent>(ent, out var puller)
            && puller.Pulling is { } pulled
            && TryComp<PullableComponent>(pulled, out var pullable))
        {
            _pulling.TryStopPull(pulled, pullable, ent.Owner);
        }

        _actions.SetToggled(ent.Comp.InteractionToggleActionEntity, value);

        var message = Loc.GetString(value
            ? "admin-ghost-interaction-restricted-on"
            : "admin-ghost-interaction-restricted-off");

        _popup.PopupEntity(message, ent.Owner, ent.Owner);
    }
}
