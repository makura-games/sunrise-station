using System.Diagnostics.CodeAnalysis;
using Content.Shared._Sunrise.Modsuit.Components;
using Content.Shared.Inventory.Events;
using Content.Shared.Popups;
using Robust.Shared.Containers;

namespace Content.Shared._Sunrise.Modsuit.Systems;

/// <summary>
/// Раскладывание, складывание и поочерёдная герметизация деталей.
/// </summary>
public abstract partial class SharedModsuitSystem
{
    private void InitializeParts()
    {
        SubscribeLocalEvent<ModsuitPartComponent, ComponentInit>(OnPartInit);
        SubscribeLocalEvent<ModsuitPartComponent, GotUnequippedEvent>(OnPartUnequipped);
        SubscribeLocalEvent<ModsuitPartComponent, BeingUnequippedAttemptEvent>(OnPartUnequipAttempt);
        SubscribeLocalEvent<ModsuitPartComponent, EntityTerminatingEvent>(OnPartTerminating);
        SubscribeLocalEvent<ModsuitComponent, ModsuitToggleDeployEvent>(OnDeployAction);
        SubscribeLocalEvent<ModsuitComponent, ModsuitToggleActiveEvent>(OnActivateAction);
    }

    private void OnPartInit(Entity<ModsuitPartComponent> ent, ref ComponentInit args)
    {
        ent.Comp.OverslotContainer = _container.EnsureContainer<ContainerSlot>(ent.Owner, ModsuitPartComponent.OverslotContainerId);
    }

    private void OnPartUnequipped(Entity<ModsuitPartComponent> ent, ref GotUnequippedEvent args)
    {
        if (_timing.ApplyingState || ent.Comp.Modsuit == null)
            return;

        // Сам костюм снимает отметку до складывания. Если она стоит, слот освобождает кто-то другой, и занимать его вещью нельзя.
        var takenByForce = ent.Comp.Deployed;
        ent.Comp.Deployed = false;
        Dirty(ent);

        SetPartSealed(ent, false);
        ReturnOverslotItem(ent, args.EquipTarget, toSlot: !takenByForce);

        if (TerminatingOrDeleted(ent))
            return;

        if (!_modsuitQuery.TryComp(ent.Comp.Modsuit, out var modsuit) || TerminatingOrDeleted(ent.Comp.Modsuit))
        {
            PredictedQueueDel(ent.Owner);
            return;
        }

        Entity<ModsuitComponent> suit = (ent.Comp.Modsuit.Value, modsuit);
        _container.Insert(ent.Owner, modsuit.PartContainer);
        RefreshCoreLock(suit);

        // Без одной из деталей костюм уже не герметичен.
        if (modsuit.State is ModsuitState.Active or ModsuitState.Sealing)
            StartDeactivation(suit);

        UpdateUi(suit);
    }

    private void OnPartUnequipAttempt(Entity<ModsuitPartComponent> ent, ref BeingUnequippedAttemptEvent args)
    {
        if (ent.Comp.Modsuit == null)
            return;

        args.Cancel();
        args.Reason = "modsuit-popup-part-attached";
    }

    private void OnPartTerminating(Entity<ModsuitPartComponent> ent, ref EntityTerminatingEvent args)
    {
        if (_timing.ApplyingState)
            return;

        if (ent.Comp.Deployed)
            ReturnOverslotItem(ent, Transform(ent).ParentUid);

        if (!_modsuitQuery.TryComp(ent.Comp.Modsuit, out var modsuit) || !modsuit.PartEntities.Remove(ent.Comp.Slot))
            return;

        Dirty(ent.Comp.Modsuit.Value, modsuit);
    }

    private void OnDeployAction(Entity<ModsuitComponent> ent, ref ModsuitToggleDeployEvent args)
    {
        if (!args.Handled)
            args.Handled = TryToggleDeploy(ent, args.Performer);
    }

    private void OnActivateAction(Entity<ModsuitComponent> ent, ref ModsuitToggleActiveEvent args)
    {
        if (!args.Handled)
            args.Handled = TryToggleActive(ent, args.Performer);
    }

    #region Deploy

    /// <summary>
    /// Раскладывает недостающие детали, а если все уже разложены, складывает их.
    /// </summary>
    public bool TryToggleDeploy(Entity<ModsuitComponent> ent, EntityUid user)
    {
        if (!CanChangeParts(ent, user))
            return false;

        if (HasMissingParts(ent))
            return TryDeployAll(ent, user);

        foreach (var part in GetParts(ent))
        {
            RetractPart(ent, part);
        }

        _audio.PlayPredicted(ent.Comp.RetractSound, ent, user);
        return true;
    }

    /// <summary>
    /// Раскладывает или складывает одну деталь.
    /// </summary>
    public bool TryTogglePart(Entity<ModsuitComponent> ent, string slot, EntityUid user)
    {
        if (!TryGetPart(ent, slot, out var part) || !CanChangeParts(ent, user))
            return false;

        if (part.Value.Comp.Deployed)
        {
            RetractPart(ent, part.Value);
            _audio.PlayPredicted(ent.Comp.RetractSound, ent, user);
            return true;
        }

        if (!CanDeployPart(ent, part.Value, user) || !DeployPart(ent, part.Value))
            return false;

        _audio.PlayPredicted(ent.Comp.DeploySound, ent, user);
        return true;
    }

    /// <summary>
    /// Сразу выключает и складывает костюм владельца, чтобы его экипировку можно было снять или перенести как обычную.
    /// </summary>
    public void FoldWornSuit(EntityUid wearer)
    {
        var slots = _inventory.GetSlotEnumerator(wearer);
        while (slots.NextItem(out var item))
        {
            if (_modsuitQuery.TryComp(item, out var modsuit) && modsuit.Wearer == wearer)
                ResetSuit((item, modsuit));
        }
    }

    private bool CanChangeParts(Entity<ModsuitComponent> ent, EntityUid user, bool quiet = false)
    {
        if (ent.Comp.Wearer == null || !CanOperate(ent, user, quiet))
            return false;

        if (ent.Comp.State == ModsuitState.Inactive)
            return true;

        if (!quiet)
            _popup.PopupEntity(Loc.GetString("modsuit-popup-turn-off-first"), ent, user);

        return false;
    }

    private bool TryDeployAll(Entity<ModsuitComponent> ent, EntityUid user)
    {
        var changed = false;
        var success = true;

        foreach (var part in GetParts(ent))
        {
            if (part.Comp.Deployed || !IsPartWearable(ent, part))
                continue;

            if (!CanDeployPart(ent, part, user) || !DeployPart(ent, part))
            {
                success = false;
                break;
            }

            changed = true;
        }

        if (changed)
            _audio.PlayPredicted(ent.Comp.DeploySound, ent, user);

        return success;
    }

    private bool CanDeployPart(Entity<ModsuitComponent> ent, Entity<ModsuitPartComponent> part, EntityUid user, bool quiet = false)
    {
        if (ent.Comp.Wearer is not { } wearer || part.Comp.Deployed)
            return false;

        if (!TryGetCore(ent, out _))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("modsuit-popup-no-core"), ent, user);

            return false;
        }

        if (_inventory.TryGetSlotEntity(wearer, part.Comp.Slot, out var worn)
            && !(part.Comp.CanOverslot && _inventory.CanUnequip(wearer, part.Comp.Slot, out _)))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("modsuit-popup-slot-occupied", ("item", worn.Value)), ent, user);

            return false;
        }

        if (_inventory.CanEquip(wearer, part, part.Comp.Slot, out var reason, assumeEmpty: true))
            return true;

        if (!quiet)
            _popup.PopupEntity(Loc.GetString(reason), ent, user);

        return false;
    }

    private bool DeployPart(Entity<ModsuitComponent> ent, Entity<ModsuitPartComponent> part)
    {
        if (ent.Comp.Wearer is not { } wearer)
            return false;

        if (_inventory.TryUnequip(wearer, part.Comp.Slot, out var worn, silent: true, force: true))
            _container.Insert(worn.Value, part.Comp.OverslotContainer);

        if (!_inventory.TryEquip(wearer, part, part.Comp.Slot, silent: true, force: true))
        {
            ReturnOverslotItem(part, wearer);
            return false;
        }

        part.Comp.Deployed = true;
        Dirty(part);
        RefreshCoreLock(ent);

        // Надевание пересчитало скорость раньше, чем деталь стала считаться разложенной.
        _movementSpeed.RefreshMovementSpeedModifiers(wearer);
        UpdateUi(ent);
        return true;
    }

    private void RetractPart(Entity<ModsuitComponent> ent, Entity<ModsuitPartComponent> part)
    {
        if (!part.Comp.Deployed || ent.Comp.Wearer is not { } wearer)
            return;

        part.Comp.Deployed = false;
        Dirty(part);
        _inventory.TryUnequip(wearer, part.Comp.Slot, silent: true, force: true);
    }

    /// <summary>
    /// Возвращает владельцу вещь, поверх которой была надета деталь: в слот, а если нельзя, то на пол.
    /// </summary>
    private void ReturnOverslotItem(Entity<ModsuitPartComponent> part, EntityUid wearer, bool toSlot = true)
    {
        if (part.Comp.OverslotContainer.ContainedEntity is not { } item || TerminatingOrDeleted(wearer))
            return;

        // Надетое на разорванное тело исчезнет вместе с ним.
        toSlot &= !EntityManager.IsQueuedForDeletion(wearer);

        if (toSlot && _inventory.TryEquip(wearer, item, part.Comp.Slot, silent: true, force: true))
            return;

        _container.Remove(item, part.Comp.OverslotContainer);
        _transform.DropNextTo(item, wearer);
    }

    #endregion

    #region Seal

    /// <summary>
    /// Включает выключенный костюм или выключает работающий.
    /// </summary>
    public bool TryToggleActive(Entity<ModsuitComponent> ent, EntityUid user)
    {
        switch (ent.Comp.State)
        {
            case ModsuitState.Inactive:
                return TryActivate(ent, user);

            case ModsuitState.Active:
                return TryDeactivate(ent, user);

            default:
                _popup.PopupEntity(Loc.GetString("modsuit-popup-busy"), ent, user);
                return false;
        }
    }

    private bool TryActivate(Entity<ModsuitComponent> ent, EntityUid user)
    {
        if (!CanActivate(ent, user) || !TryDeployAll(ent, user))
            return false;

        SetState(ent, ModsuitState.Sealing);
        StartSealing(ent);
        return true;
    }

    private bool CanActivate(Entity<ModsuitComponent> ent, EntityUid user, bool quiet = false)
    {
        return ent.Comp.Wearer != null
               && CanOperate(ent, user, quiet)
               && CheckPower(ent, user, quiet);
    }

    private bool TryDeactivate(Entity<ModsuitComponent> ent, EntityUid user)
    {
        if (!CanDeactivate(ent, user))
            return false;

        StartDeactivation(ent);
        return true;
    }

    private bool CanDeactivate(Entity<ModsuitComponent> ent, EntityUid user, bool quiet = false)
    {
        if (!CanOperate(ent, user, quiet))
            return false;

        var ev = new ModsuitDeactivateAttemptEvent();
        RaiseOnModules(ent, ref ev);
        if (!ev.Cancelled)
            return true;

        if (!quiet && ev.Reason != null)
            _popup.PopupEntity(Loc.GetString(ev.Reason), ent, user);

        return false;
    }

    private void StartDeactivation(Entity<ModsuitComponent> ent)
    {
        DisableModules(ent);
        SetState(ent, ModsuitState.Unsealing);
        StartSealing(ent);
    }

    private void StartSealing(Entity<ModsuitComponent> ent)
    {
        var seal = EnsureComp<ActiveModsuitSealComponent>(ent);
        seal.NextStep = _timing.CurTime + GetSealDelay(ent);
        Dirty(ent, seal);
    }

    private TimeSpan GetSealDelay(Entity<ModsuitComponent> ent)
    {
        var ev = new ModsuitGetSealDelayEvent(ent.Comp.SealDelay);
        RaiseOnModules(ent, ref ev);
        return ev.Delay;
    }

    private void UpdateSealing()
    {
        var query = EntityQueryEnumerator<ActiveModsuitSealComponent, ModsuitComponent>();
        while (query.MoveNext(out var uid, out var seal, out var modsuit))
        {
            if (seal.NextStep <= _timing.CurTime)
                DoSealStep((uid, seal, modsuit));
        }
    }

    /// <summary>
    /// Меняет герметичность следующей детали. Когда детали заканчиваются, последним шагом переключается сам блок.
    /// </summary>
    private void DoSealStep(Entity<ActiveModsuitSealComponent, ModsuitComponent> ent)
    {
        Entity<ModsuitComponent> modsuit = (ent.Owner, ent.Comp2);
        var sealing = modsuit.Comp.State == ModsuitState.Sealing;

        foreach (var part in GetParts(modsuit))
        {
            if (!part.Comp.Deployed || part.Comp.Sealed == sealing)
                continue;

            SetPartSealed(part, sealing);
            PlayTimedSound(modsuit.Comp.SealSound, modsuit);

            StartSealing(modsuit);
            UpdateUi(modsuit);
            return;
        }

        RemComp<ActiveModsuitSealComponent>(ent);

        if (sealing)
            FinishActivation(modsuit);
        else
            SetState(modsuit, ModsuitState.Inactive);
    }

    private void FinishActivation(Entity<ModsuitComponent> ent)
    {
        SetState(ent, ModsuitState.Active);

        foreach (var module in GetModules(ent))
        {
            if (module.Comp.ModuleType == ModsuitModuleType.Passive && HasRequiredParts(ent, module))
                SetModuleEnabled(ent, module, true);
        }

        PlayTimedSound(ent.Comp.ActivateSound, ent);
        _popup.PopupEntity(Loc.GetString("modsuit-popup-activated"), ent, ent.Comp.Wearer);
    }

    private void SetPartSealed(Entity<ModsuitPartComponent> part, bool isSealed)
    {
        if (part.Comp.Sealed == isSealed)
            return;

        part.Comp.Sealed = isSealed;
        Dirty(part);
        SetHiddenLayers(part, isSealed);

        if (TerminatingOrDeleted(part))
            return;

        if (isSealed)
            EntityManager.AddComponents(part, part.Comp.SealedComponents, removeExisting: false);
        else
            EntityManager.RemoveComponents(part, part.Comp.SealedComponents);

        _clothing.SetEquippedPrefix(part, isSealed ? part.Comp.SealedPrefix : null);
        _appearance.SetData(part, ModsuitVisuals.Sealed, isSealed);
        _item.VisualsChanged(part);
    }

    /// <summary>
    /// Прячет или открывает тело владельца под деталью и обновляет то, кем его видят окружающие.
    /// </summary>
    private void SetHiddenLayers(Entity<ModsuitPartComponent> part, bool hidden)
    {
        if (!_modsuitQuery.TryComp(part.Comp.Modsuit, out var modsuit)
            || modsuit.Wearer is not { } wearer
            || TerminatingOrDeleted(wearer)
            || !_inventory.TryGetSlot(wearer, part.Comp.Slot, out var slot))
        {
            return;
        }

        foreach (var layer in part.Comp.SealedHiddenLayers)
        {
            _hideableLayers.SetLayerOcclusion(wearer, layer, hidden, slot.SlotFlags);
        }

        _identity.QueueIdentityUpdate(wearer);
    }

    #endregion

    #region Lookup

    /// <summary>
    /// Детали костюма в порядке раскладывания.
    /// </summary>
    public IEnumerable<Entity<ModsuitPartComponent>> GetParts(Entity<ModsuitComponent> ent)
    {
        foreach (var entry in ent.Comp.Parts)
        {
            if (TryGetPart(ent, entry.Slot, out var part))
                yield return part.Value;
        }
    }

    /// <summary>
    /// Находит деталь костюма по слоту инвентаря.
    /// </summary>
    public bool TryGetPart(Entity<ModsuitComponent> ent, string slot, [NotNullWhen(true)] out Entity<ModsuitPartComponent>? part)
    {
        part = null;

        if (!ent.Comp.PartEntities.TryGetValue(slot, out var uid) || !_partQuery.TryComp(uid, out var comp))
            return false;

        part = (uid, comp);
        return true;
    }

    /// <summary>
    /// Находит деталь, которая закрывает слот: его собственную или ту, что её заменяет.
    /// </summary>
    public bool TryGetCoveringPart(Entity<ModsuitComponent> ent, string slot, [NotNullWhen(true)] out Entity<ModsuitPartComponent>? part)
    {
        if (TryGetPart(ent, slot, out part))
            return true;

        foreach (var entry in ent.Comp.Parts)
        {
            if (entry.Covers.Contains(slot))
                return TryGetPart(ent, entry.Slot, out part);
        }

        return false;
    }

    /// <summary>
    /// Есть ли у владельца слот под эту деталь.
    /// </summary>
    public bool IsPartWearable(Entity<ModsuitComponent> ent, Entity<ModsuitPartComponent> part)
    {
        return ent.Comp.Wearer is { } wearer && _inventory.HasSlot(wearer, part.Comp.Slot);
    }

    /// <summary>
    /// Разложена ли хотя бы одна деталь.
    /// </summary>
    public bool HasDeployedParts(Entity<ModsuitComponent> ent)
    {
        foreach (var part in GetParts(ent))
        {
            if (part.Comp.Deployed)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Остались ли детали, которые ещё можно разложить на владельца.
    /// </summary>
    public bool HasMissingParts(Entity<ModsuitComponent> ent)
    {
        foreach (var part in GetParts(ent))
        {
            if (!part.Comp.Deployed && IsPartWearable(ent, part))
                return true;
        }

        return false;
    }

    #endregion

    private void SpawnParts(Entity<ModsuitComponent> ent)
    {
        foreach (var entry in ent.Comp.Parts)
        {
            if (ent.Comp.PartEntities.ContainsKey(entry.Slot))
                continue;

            if (!TrySpawnInContainer(entry.Prototype, ent.Owner, ModsuitComponent.PartContainerId, out var part))
            {
                Log.Error($"Failed to spawn part {entry.Prototype} for {ToPrettyString(ent)}");
                continue;
            }

            var comp = EnsureComp<ModsuitPartComponent>(part.Value);
            comp.Modsuit = ent;
            comp.Slot = entry.Slot;
            Dirty(part.Value, comp);

            _toggleableClothing.AttachTo(part.Value, ent);
            ent.Comp.PartEntities[entry.Slot] = part.Value;
        }
    }
}
