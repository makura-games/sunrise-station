using Content.Shared.Body.Components;
using Content.Shared.Mind.Components;
using Content.Shared.Popups;
using Content.Shared.Roles.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Verbs;
using Robust.Shared.Containers;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Silicons.Borgs;

/// <summary>
/// Сброс роли ММИ и гостевая роль пустого мозга, установленного в ММИ.
/// </summary>
public abstract partial class SharedBorgSystem
{
    private void InitializeMMISunrise()
    {
        SubscribeLocalEvent<MMIComponent, GetVerbsEvent<ActivationVerb>>(OnMmiGetVerbs);
        SubscribeLocalEvent<BrainComponent, MindAddedMessage>(OnMmiBrainMindAdded);
    }

    private void OnMmiGetVerbs(Entity<MMIComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null)
            return;

        var user = args.User;

        if (!CanResetMmiRole(ent, user, quiet: true))
            return;

        args.Verbs.Add(new ActivationVerb
        {
            Text = Loc.GetString("mmi-reset-role-verb-text"),
            Act = () => TryResetMmiRole(ent, user),
        });
    }

    /// <summary>
    /// Позднее появление разума у мозга внутри ММИ (например, призрак занял гостевую роль).
    /// Реагирует только на мозг, который действительно находится в слоте ММИ.
    /// </summary>
    private void OnMmiBrainMindAdded(Entity<BrainComponent> brain, ref MindAddedMessage args)
    {
        if (_timing.ApplyingState)
            return;

        if (!_container.TryGetContainingContainer(brain.Owner, out var container))
            return;

        if (!TryComp<MMIComponent>(container.Owner, out var mmi) || container.ID != mmi.BrainSlotId)
            return;

        EntityUid mmiUid = container.Owner;

        if (!_mind.TryGetMind(brain.Owner, out var mindId, out var mind))
            return;

        // ММИ уже занят другим разумом — не вытесняем текущего владельца.
        if (_mind.TryGetMind(mmiUid, out var existingMindId, out _) && existingMindId != mindId)
            return;

        OnMmiBrainGhostRoleTaken((mmiUid, mmi), brain.Owner);

        _mind.TransferTo(mindId, mmiUid, true, mind: mind);

        if (!_roles.MindHasRole<SiliconBrainRoleComponent>(mindId))
            _roles.MindAddRole(mindId, SiliconBrainRole, silent: true);
    }

    /// <summary>
    /// Проверяет возможность сброса роли, не изменяя состояние сущностей.
    /// </summary>
    public bool CanResetMmiRole(Entity<MMIComponent> ent, EntityUid? user, bool quiet = false)
    {
        if (ent.Comp.BrainSlot.Item == null)
        {
            PopupResetUnavailable(ent, user, quiet);
            return false;
        }

        if (!_mind.TryGetMind(ent, out var mindId, out _) ||
            !_roles.MindHasRole<SiliconBrainRoleComponent>(mindId))
        {
            PopupResetUnavailable(ent, user, quiet);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Единая точка входа для сброса роли ММИ: событие -> Try -> Can -> Do.
    /// </summary>
    public bool TryResetMmiRole(Entity<MMIComponent> ent, EntityUid actor)
    {
        if (!CanResetMmiRole(ent, actor, quiet: false))
            return false;

        DoResetMmiRole(ent, actor);
        return true;
    }

    private void DoResetMmiRole(Entity<MMIComponent> ent, EntityUid actor)
    {
        var brain = ent.Comp.BrainSlot.Item;
        if (brain == null)
            return;

        if (ent.Comp.BrainSlot.ContainerSlot is { } containerSlot &&
            containerSlot.ContainedEntity == brain)
        {
            // Извлечение триггерит OnMMILinkedRemoved: разум переносится с ММИ обратно на мозг,
            // а серверная часть убирает с мозга только гостевую роль, созданную системой ММИ.
            _container.Remove(brain.Value, containerSlot);

            // Нет свободной руки — PickupOrDrop положит мозг рядом с пользователем, мозг не потеряется.
            _hands.PickupOrDrop(actor, brain.Value, dropNear: true);
        }

        // После извлечения разум снова на мозге: переносим его в nullspace, игрок становится призраком.
        if (_mind.TryGetMind(brain.Value, out var brainMindId, out var brainMind))
            _mind.TransferTo(brainMindId, null, mind: brainMind);

        OnMmiRoleReset(ent);

        // Попап не повторяем при повторном предсказании на клиенте: PopupEntity с получателем
        // дополнительно дедуплицируется через PredictionInstance при приходе серверного события.
        if (_timing.IsFirstTimePredicted)
            _popup.PopupEntity(Loc.GetString("mmi-reset-role-popup"), ent, actor, PopupType.Large);
    }

    private void PopupResetUnavailable(Entity<MMIComponent> ent, EntityUid? user, bool quiet)
    {
        if (quiet || user == null)
            return;

        // При quiet попап не показываем вообще, а при повторном предсказании на клиенте — не дублируем.
        if (!_timing.IsFirstTimePredicted)
            return;

        _popup.PopupEntity(Loc.GetString("mmi-reset-role-unavailable"), ent, user.Value, PopupType.SmallCaution);
    }

    /// <summary>
    /// Вызывается после сброса роли ММИ. Серверная реализация убирает гостевую роль с самого ММИ.
    /// </summary>
    protected virtual void OnMmiRoleReset(Entity<MMIComponent> ent)
    {
    }

    /// <summary>
    /// Вызывается при вставке мозга. <paramref name="brainHadMind"/> — был ли мозг занят до переноса разума на ММИ.
    /// </summary>
    protected virtual void OnMmiBrainInserted(Entity<MMIComponent> ent, EntityUid brain, bool brainHadMind)
    {
    }

    /// <summary>
    /// Вызывается при извлечении мозга из ММИ.
    /// </summary>
    protected virtual void OnMmiBrainRemoved(Entity<MMIComponent> ent, EntityUid brain)
    {
    }

    /// <summary>
    /// Вызывается, когда мозг в ММИ получил разум. Серверная реализация снимает с мозга
    /// гостевую роль, созданную системой ММИ, чтобы она не перерегистрировалась после переноса разума на ММИ.
    /// </summary>
    protected virtual void OnMmiBrainGhostRoleTaken(Entity<MMIComponent> ent, EntityUid brain)
    {
    }
}
