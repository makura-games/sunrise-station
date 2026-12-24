using System.Diagnostics.CodeAnalysis;
using Content.Shared._Sunrise.Modsuit.Components;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Robust.Shared.Map;

namespace Content.Shared._Sunrise.Modsuit.Systems;

/// <summary>
/// Установка, извлечение, включение и применение модулей.
/// </summary>
public abstract partial class SharedModsuitSystem
{
    private void InitializeModules()
    {
        SubscribeLocalEvent<ModsuitModuleComponent, ModsuitModuleActionEvent>(OnModuleAction);
        SubscribeLocalEvent<ModsuitModuleComponent, ModsuitModuleTargetActionEvent>(OnModuleTargetAction);
        SubscribeLocalEvent<ModsuitModuleComponent, EmpAttemptEvent>(OnModuleEmpAttempt);
        SubscribeLocalEvent<ModsuitModuleComponent, ExaminedEvent>(OnModuleExamined);
    }

    private void OnModuleAction(Entity<ModsuitModuleComponent> ent, ref ModsuitModuleActionEvent args)
    {
        if (!args.Handled && TryGetModsuit(ent.AsNullable(), out var modsuit))
            args.Handled = TryUseModule(modsuit.Value, ent, args.Performer);
    }

    private void OnModuleTargetAction(Entity<ModsuitModuleComponent> ent, ref ModsuitModuleTargetActionEvent args)
    {
        if (!args.Handled && TryGetModsuit(ent.AsNullable(), out var modsuit))
            args.Handled = TryUseModule(modsuit.Value, ent, args.Performer, target: args.Target);
    }

    private void OnModuleEmpAttempt(Entity<ModsuitModuleComponent> ent, ref EmpAttemptEvent args)
    {
        if (TryGetModsuit(ent.AsNullable(), out var modsuit))
            RelayToModules(modsuit.Value, ref args);
    }

    private void OnModuleExamined(Entity<ModsuitModuleComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        using (args.PushGroup(nameof(ModsuitModuleComponent)))
        {
            args.PushMarkup(Loc.GetString("modsuit-module-examine-complexity", ("complexity", ent.Comp.Complexity)));

            if (!ent.Comp.Removable)
                args.PushMarkup(Loc.GetString("modsuit-module-examine-fixed"));
        }
    }

    #region Install

    /// <summary>
    /// Устанавливает в костюм модуль из рук <paramref name="user"/>.
    /// </summary>
    public bool TryInstallModule(Entity<ModsuitComponent> ent, Entity<ModsuitModuleComponent> module, EntityUid user)
    {
        if (!CanInstallModule(ent, module, user)
            || !_hands.TryDropIntoContainer(user, module, ent.Comp.ModuleContainer))
        {
            return false;
        }

        _audio.PlayPredicted(ent.Comp.ModuleSound, ent, user);
        _popup.PopupEntity(Loc.GetString("modsuit-popup-module-installed", ("module", module)), ent, user);
        return true;
    }

    /// <summary>
    /// Можно ли установить модуль в костюм прямо сейчас.
    /// </summary>
    public bool CanInstallModule(Entity<ModsuitComponent> ent, Entity<ModsuitModuleComponent> module, EntityUid user, bool quiet = false)
    {
        if (!CanChangeModules(ent, user, quiet))
            return false;

        if (GetInstallProblem(ent, module) is not { } problem)
            return true;

        if (!quiet)
            _popup.PopupEntity(problem, ent, user);

        return false;
    }

    /// <summary>
    /// Возвращает локализованную причину, по которой модуль не подходит костюму, или null, если он подходит.
    /// </summary>
    public string? GetInstallProblem(Entity<ModsuitComponent> ent, Entity<ModsuitModuleComponent> module)
    {
        if (GetUsedComplexity(ent) + module.Comp.Complexity > ent.Comp.MaxComplexity)
            return Loc.GetString("modsuit-popup-too-complex");

        foreach (var slot in module.Comp.RequiredParts)
        {
            if (!TryGetCoveringPart(ent, slot, out _))
                return Loc.GetString("modsuit-popup-missing-part");
        }

        var prototype = Prototype(module);

        foreach (var installed in GetModules(ent))
        {
            if (Prototype(installed) == prototype || installed.Comp.Conflicts.Overlaps(module.Comp.Conflicts))
                return Loc.GetString("modsuit-popup-module-conflict", ("module", installed));
        }

        var ev = new ModsuitModuleInstallAttemptEvent(ent);
        RaiseLocalEvent(module, ref ev);
        return ev.Cancelled ? Loc.GetString(ev.Reason ?? "modsuit-popup-module-rejected") : null;
    }

    /// <summary>
    /// Извлекает модуль из костюма в руки <paramref name="user"/>.
    /// </summary>
    public bool TryEjectModule(Entity<ModsuitComponent> ent, Entity<ModsuitModuleComponent> module, EntityUid user)
    {
        if (!CanEjectModule(ent, module, user) || !_container.Remove(module.Owner, ent.Comp.ModuleContainer))
            return false;

        _hands.PickupOrDrop(user, module);
        _audio.PlayPredicted(ent.Comp.ModuleSound, ent, user);
        return true;
    }

    /// <summary>
    /// Можно ли извлечь модуль из костюма прямо сейчас.
    /// </summary>
    public bool CanEjectModule(Entity<ModsuitComponent> ent, Entity<ModsuitModuleComponent> module, EntityUid user, bool quiet = false)
    {
        if (!CanChangeModules(ent, user, quiet))
            return false;

        if (module.Comp.Removable)
            return true;

        if (!quiet)
            _popup.PopupEntity(Loc.GetString("modsuit-popup-module-fixed"), ent, user);

        return false;
    }

    /// <summary>
    /// Доступны ли сейчас ячейки костюма: модули, ядро и батарейку меняют только у выключенного.
    /// </summary>
    private bool CanChangeModules(Entity<ModsuitComponent> ent, EntityUid user, bool quiet = false)
    {
        if (!CanOperate(ent, user, quiet))
            return false;

        if (ent.Comp.State == ModsuitState.Inactive)
            return true;

        if (!quiet)
            _popup.PopupEntity(Loc.GetString("modsuit-popup-turn-off-first"), ent, user);

        return false;
    }

    private void OnModuleInserted(Entity<ModsuitComponent> ent, EntityUid uid)
    {
        if (!_moduleQuery.TryComp(uid, out var comp))
            return;

        Entity<ModsuitModuleComponent> module = (uid, comp);
        comp.Modsuit = ent;
        EnsureModuleAction(module);
        Dirty(module);

        var ev = new ModsuitModuleInstalledEvent(ent);
        RaiseLocalEvent(module, ref ev);

        RefreshModuleAction(ent, module);
    }

    private void OnModuleRemoved(Entity<ModsuitComponent> ent, EntityUid uid)
    {
        if (!_moduleQuery.TryComp(uid, out var comp))
            return;

        Entity<ModsuitModuleComponent> module = (uid, comp);
        SetModuleEnabled(ent, module, false);

        var ev = new ModsuitModuleRemovedEvent(ent);
        RaiseLocalEvent(module, ref ev);

        comp.Modsuit = null;
        Dirty(module);
        _actions.RemoveAction(comp.ActionEntity);
    }

    #endregion

    #region Use

    /// <summary>
    /// Включает, выключает или применяет модуль от имени владельца костюма.
    /// </summary>
    /// <param name="target">Точка применения. Без неё модуль сам решает, куда направить эффект.</param>
    public bool TryUseModule(
        Entity<ModsuitComponent> ent,
        Entity<ModsuitModuleComponent> module,
        EntityUid user,
        bool quiet = false,
        EntityCoordinates? target = null)
    {
        if (module.Comp.Enabled)
        {
            if (module.Comp.ModuleType == ModsuitModuleType.Passive || !CanOperate(ent, user, quiet))
                return false;

            SetModuleEnabled(ent, module, false);
            return true;
        }

        return CanUseModule(ent, module, user, quiet, target) && UseModule(ent, module, user, target);
    }

    /// <summary>
    /// Можно ли включить или применить модуль прямо сейчас.
    /// </summary>
    public bool CanUseModule(
        Entity<ModsuitComponent> ent,
        Entity<ModsuitModuleComponent> module,
        EntityUid user,
        bool quiet = false,
        EntityCoordinates? target = null)
    {
        if (module.Comp.ModuleType == ModsuitModuleType.Passive
            || ent.Comp.Wearer != user
            || !CanOperate(ent, user, quiet, module.Comp.AllowIncapacitated))
        {
            return false;
        }

        LocId? reason = null;

        if (ent.Comp.State != ModsuitState.Active && !module.Comp.AllowInactive)
        {
            reason = "modsuit-popup-suit-off";
        }
        else if (!module.Comp.AllowInactive && !HasRequiredParts(ent, module))
        {
            reason = "modsuit-popup-part-not-sealed";
        }
        else if (_timing.CurTime < module.Comp.NextUse)
        {
            reason = "modsuit-popup-cooldown";
        }
        else if (!HasCharge(ent, module.Comp.UseCost))
        {
            reason = "modsuit-popup-no-power";
        }
        else
        {
            var ev = new ModsuitModuleUseAttemptEvent(ent, user, target);
            RaiseLocalEvent(module, ref ev);
            if (!ev.Cancelled)
                return true;

            reason = ev.Reason;
        }

        if (!quiet && reason != null)
            _popup.PopupEntity(Loc.GetString(reason), ent, user);

        return false;
    }

    private bool UseModule(
        Entity<ModsuitComponent> ent,
        Entity<ModsuitModuleComponent> module,
        EntityUid user,
        EntityCoordinates? target)
    {
        if (module.Comp.ModuleType == ModsuitModuleType.Usable)
        {
            var ev = new ModsuitModuleUsedEvent(ent, user, target);
            RaiseLocalEvent(module, ref ev);
            if (!ev.Handled)
                return false;
        }
        else
        {
            if (module.Comp.ModuleType == ModsuitModuleType.Tool)
                DisableModules(ent, ModsuitModuleType.Tool);

            SetModuleEnabled(ent, module, true);
        }

        StartCooldown(module);

        if (module.Comp.UseCost > 0f)
            ChangeCharge(ent, -module.Comp.UseCost);

        UpdateUi(ent);
        return true;
    }

    /// <summary>
    /// Выключает работающий модуль, например когда его эффект прервался сам.
    /// </summary>
    public void DisableModule(Entity<ModsuitModuleComponent?> module)
    {
        if (_moduleQuery.Resolve(module, ref module.Comp, false) && TryGetModsuit(module, out var modsuit))
            SetModuleEnabled(modsuit.Value, (module, module.Comp), false);
    }

    private void DisableModules(Entity<ModsuitComponent> ent, ModsuitModuleType? type = null)
    {
        foreach (var module in GetModules(ent))
        {
            if (type == null || module.Comp.ModuleType == type)
                SetModuleEnabled(ent, module, false);
        }
    }

    private void SetModuleEnabled(Entity<ModsuitComponent> ent, Entity<ModsuitModuleComponent> module, bool enabled)
    {
        if (module.Comp.Enabled == enabled || ent.Comp.Wearer is not { } wearer)
            return;

        module.Comp.Enabled = enabled;
        Dirty(module);

        var anchor = GetAnchor(ent, module);

        if (enabled)
        {
            var ev = new ModsuitModuleEnabledEvent(ent, wearer, anchor);
            RaiseLocalEvent(module, ref ev);
        }
        else
        {
            var ev = new ModsuitModuleDisabledEvent(ent, wearer, anchor);
            RaiseLocalEvent(module, ref ev);
        }

        _actions.SetToggled(module.Comp.ActionEntity, enabled);
        _item.VisualsChanged(anchor);
        RefreshDraw(ent);
        UpdateUi(ent);
    }

    /// <summary>
    /// Запускает перезарядку модуля.
    /// </summary>
    public void StartCooldown(Entity<ModsuitModuleComponent> module)
    {
        if (module.Comp.Cooldown <= TimeSpan.Zero)
            return;

        module.Comp.NextUse = _timing.CurTime + module.Comp.Cooldown;
        Dirty(module);
        _actions.SetCooldown(module.Comp.ActionEntity, module.Comp.Cooldown);
    }

    #endregion

    #region Actions

    /// <summary>
    /// Выносит модуль на панель действий владельца или убирает его оттуда.
    /// </summary>
    public bool TryTogglePin(Entity<ModsuitComponent> ent, Entity<ModsuitModuleComponent> module, EntityUid user)
    {
        if (module.Comp.ModuleType == ModsuitModuleType.Passive || !CanOperate(ent, user))
            return false;

        module.Comp.Pinned = !module.Comp.Pinned;
        Dirty(module);

        RefreshModuleAction(ent, module);
        UpdateUi(ent);
        return true;
    }

    private void EnsureModuleAction(Entity<ModsuitModuleComponent> module)
    {
        if (module.Comp.ModuleType == ModsuitModuleType.Passive
            || module.Comp.ActionEntity != null
            || !_actionContainer.EnsureAction(module.Owner, ref module.Comp.ActionEntity, out var action, module.Comp.Action))
        {
            return;
        }

        var uid = module.Comp.ActionEntity.Value;
        _actions.SetEntityIcon((uid, action), module);
        _metaData.SetEntityName(uid, Name(module));
        _metaData.SetEntityDescription(uid, Description(module));
    }

    private void RefreshModuleActions(Entity<ModsuitComponent> ent)
    {
        foreach (var module in GetModules(ent))
        {
            RefreshModuleAction(ent, module);
        }
    }

    private void RefreshModuleAction(Entity<ModsuitComponent> ent, Entity<ModsuitModuleComponent> module)
    {
        if (_actions.GetAction(module.Comp.ActionEntity) is not { } action)
            return;

        if (ent.Comp.Wearer is not { } wearer || !module.Comp.Pinned)
            _actions.RemoveAction(action.AsNullable());
        else if (action.Comp.AttachedEntity != wearer)
            _actions.AddAction(wearer, action.AsNullable(), module.Owner);
    }

    #endregion

    #region Lookup

    /// <summary>
    /// Установленные в костюм модули.
    /// </summary>
    public IEnumerable<Entity<ModsuitModuleComponent>> GetModules(Entity<ModsuitComponent> ent)
    {
        // Клиент рисует костюм на владельце раньше, чем инициализирует его, поэтому поле с контейнером может быть пустым.
        if (!_container.TryGetContainer(ent, ModsuitComponent.ModuleContainerId, out var container))
            yield break;

        foreach (var uid in container.ContainedEntities)
        {
            if (_moduleQuery.TryComp(uid, out var comp))
                yield return (uid, comp);
        }
    }

    /// <summary>
    /// Находит костюм, в который установлен модуль.
    /// </summary>
    public bool TryGetModsuit(Entity<ModsuitModuleComponent?> module, [NotNullWhen(true)] out Entity<ModsuitComponent>? modsuit)
    {
        modsuit = null;

        if (!_moduleQuery.Resolve(module, ref module.Comp, false) || !_modsuitQuery.TryComp(module.Comp.Modsuit, out var comp))
            return false;

        modsuit = (module.Comp.Modsuit.Value, comp);
        return true;
    }

    /// <summary>
    /// Действует ли сейчас модуль. Разовые модули наготове всё время, пока включён костюм.
    /// </summary>
    public bool IsModuleWorking(Entity<ModsuitComponent> ent, Entity<ModsuitModuleComponent> module)
    {
        return module.Comp.Enabled
               || module.Comp.ModuleType == ModsuitModuleType.Usable
               && ent.Comp.State == ModsuitState.Active
               && HasRequiredParts(ent, module);
    }

    /// <summary>
    /// Деталь или блок управления, на котором держится модуль.
    /// </summary>
    public EntityUid GetAnchor(Entity<ModsuitComponent> ent, Entity<ModsuitModuleComponent> module)
    {
        return module.Comp.RequiredParts.Count > 0 && TryGetCoveringPart(ent, module.Comp.RequiredParts[0], out var part)
            ? part.Value.Owner
            : ent.Owner;
    }

    /// <summary>
    /// Загерметизированы ли все детали, нужные модулю.
    /// </summary>
    public bool HasRequiredParts(Entity<ModsuitComponent> ent, Entity<ModsuitModuleComponent> module)
    {
        foreach (var slot in module.Comp.RequiredParts)
        {
            if (!TryGetCoveringPart(ent, slot, out var part) || !part.Value.Comp.Sealed)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Сложность, занятая установленными модулями.
    /// </summary>
    public int GetUsedComplexity(Entity<ModsuitComponent> ent)
    {
        var used = 0;

        foreach (var module in GetModules(ent))
        {
            used += module.Comp.Complexity;
        }

        return used;
    }

    #endregion
}
