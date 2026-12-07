using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared.Emp;
using Content.Shared.EntityEffects.Effects;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.WorldConversion;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mind.Components;
using Content.Shared.Sound;
using Robust.Shared.Map;

namespace Content.Shared._Sunrise.ClockworkCult.ItemEnchant;

/// <summary>
/// Модуль Странного осколка <see cref="ClockworkItemEnchantSystem"/>: обрабатывает активацию чар при раздавливании
/// (ЭМИ-всплеск, купол стазиса, реконструкция области) и воскрешение мёртвого культиста в латунного голема.
/// </summary>
public sealed partial class ClockworkItemEnchantSystem
{

    [Dependency] private EntityQuery<ClockworkShardComponent> _shardQuery = default!;
    [Dependency] private EntityQuery<CogscarabComponent> _cogscarabQuery = default!;
    [Dependency] private EntityQuery<MindContainerComponent> _mindContainerQuery = default!;
    [Dependency] private EntityQuery<HumanoidProfileComponent> _humanoidQuery = default!;

    private readonly HashSet<EntityUid> _reconstructing = new();

    private void InitializeShard()
    {
        SubscribeLocalEvent<ClockworkCultistComponent, InteractUsingEvent>(OnCultistInteractUsingShard,
            before: [typeof(Content.Shared.Construction.SharedConstructionSystem),
                typeof(Content.Shared.Construction.EntitySystems.AnchorableSystem)]);
        SubscribeLocalEvent<ClockworkShardComponent, AfterInteractEvent>(OnShardAfterInteract);
        SubscribeLocalEvent<ClockworkShardComponent, UseInHandEvent>(OnShardUseInHand, before: new[] { typeof(SharedEmitSoundSystem) });
        SubscribeLocalEvent<ClockworkReconstructEffectComponent, MapInitEvent>(OnReconstructEffectMapInit);
    }

    private void OnReconstructEffectMapInit(Entity<ClockworkReconstructEffectComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.SpawnTime != TimeSpan.Zero)
            return;

        ent.Comp.SpawnTime = _timing.CurTime;
        Dirty(ent);
    }

    #region Event Handlers

    private void OnCultistInteractUsingShard(Entity<ClockworkCultistComponent> target, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (!_shardQuery.TryGetComponent(args.Used, out var shardComp))
            return;

        if (TryReviveCultistAsGolem((args.Used, shardComp), target.Owner, args.User))
            args.Handled = true;
    }

    private void OnShardAfterInteract(Entity<ClockworkShardComponent> shard, ref AfterInteractEvent args)
    {
        if (args.Handled)
            return;

        if (TryShardAfterInteract((shard.Owner, shard.Comp), args.User, args.Target, args.CanReach))
            args.Handled = true;
    }

    private void OnShardUseInHand(Entity<ClockworkShardComponent> shard, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (TryUseShardInHand((shard.Owner, shard.Comp), args.User))
            args.Handled = true;
    }

    #endregion

    #region Main Logic

    /// <summary>
    /// Проверяет допустимость взаимодействия Странным осколком по цели в мире (воскрешение культиста в голема).
    /// </summary>
    public bool CanShardAfterInteract(
        Entity<ClockworkShardComponent?> shard,
        EntityUid user,
        EntityUid? target,
        bool canReach,
        bool quiet = false)
    {
        if (!canReach || target is not { } targetUid)
            return false;

        return CanReviveCultistAsGolem(shard, targetUid, user, quiet);
    }

    /// <summary>
    /// Пытается выполнить взаимодействие Странным осколком с целью в мире.
    /// </summary>
    public bool TryShardAfterInteract(
        Entity<ClockworkShardComponent?> shard,
        EntityUid user,
        EntityUid? target,
        bool canReach)
    {
        if (!CanShardAfterInteract(shard, user, target, canReach))
            return false;

        return TryReviveCultistAsGolem(shard, target!.Value, user);
    }

    /// <summary>
    /// Проверяет, может ли <paramref name="user"/> использовать Странный осколок в руке (открыть меню чар или раздавить).
    /// </summary>
    public bool CanUseShardInHand(Entity<ClockworkShardComponent?> shard, EntityUid user, bool quiet = false)
    {
        if (TerminatingOrDeleted(shard.Owner) || EntityManager.IsQueuedForDeletion(shard.Owner) ||
            _reconstructing.Contains(shard.Owner) ||
            !_shardQuery.Resolve(shard, ref shard.Comp, false))
            return false;

        if (!_cultistQuery.HasComponent(user))
            return false;

        if (_activeEnchantQuery.TryGetComponent(shard.Owner, out var activeEnchant))
            return CanActivateShardEnchant((shard.Owner, shard.Comp), activeEnchant, user, quiet);

        return _enchantableQuery.HasComponent(shard.Owner);
    }

    /// <summary>
    /// Открывает меню выбора чар или раздавливает уже зачарованный осколок в руке.
    /// </summary>
    public bool TryUseShardInHand(Entity<ClockworkShardComponent?> shard, EntityUid user)
    {
        if (TerminatingOrDeleted(shard.Owner) || EntityManager.IsQueuedForDeletion(shard.Owner) ||
            !_shardQuery.Resolve(shard, ref shard.Comp, false))
            return false;

        if (!CanUseShardInHand((shard.Owner, shard.Comp), user))
            return false;

        DoUseShardInHand((shard.Owner, shard.Comp), user);
        return true;
    }

    private void DoUseShardInHand(Entity<ClockworkShardComponent> shard, EntityUid user)
    {
        if (!_activeEnchantQuery.TryGetComponent(shard.Owner, out var activeEnchant))
        {
            if (_enchantableQuery.TryGetComponent(shard.Owner, out var enchantable))
                OpenEnchantSelectionMenu(shard.Owner, (shard.Owner, enchantable), user);
            return;
        }

        DoActivateShardEnchant(shard, activeEnchant, user);
    }

    /// <summary>
    /// Проверяет, может ли культист <paramref name="user"/> воскресить мёртвого культиста <paramref name="target"/>
    /// в латунного голема с помощью Странного осколка (в том числе незачарованного).
    /// </summary>
    public bool CanReviveCultistAsGolem(
        Entity<ClockworkShardComponent?> shard,
        EntityUid target,
        EntityUid user,
        bool quiet = false)
    {
        if (TerminatingOrDeleted(shard.Owner) || EntityManager.IsQueuedForDeletion(shard.Owner) ||
            !_shardQuery.Resolve(shard, ref shard.Comp, false))
            return false;

        if (TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target) ||
            _reconstructing.Contains(target) || _reconstructing.Contains(shard.Owner))
            return false;

        if (!_cultistQuery.HasComponent(user) ||
            !_humanoidQuery.HasComponent(target) ||
            !_mobState.IsDead(target) ||
            !_cultistQuery.HasComponent(target))
            return false;

        return true;
    }

    /// <summary>
    /// Поглощает <paramref name="shard"/> и воскрешает мёртвого культиста в латунного голема.
    /// </summary>
    public bool TryReviveCultistAsGolem(Entity<ClockworkShardComponent?> shard, EntityUid target, EntityUid user)
    {
        if (TerminatingOrDeleted(shard.Owner) || EntityManager.IsQueuedForDeletion(shard.Owner) ||
            !_shardQuery.Resolve(shard, ref shard.Comp, false))
            return false;

        if (!CanReviveCultistAsGolem((shard.Owner, shard.Comp), target, user))
            return false;

        return DoReviveCultistAsGolem((shard.Owner, shard.Comp), target, user);
    }

    private bool DoReviveCultistAsGolem(Entity<ClockworkShardComponent> shard, EntityUid target, EntityUid user)
    {
        if (!_net.IsServer)
            return true;

        if (!ProtoMan.HasIndex(shard.Comp.GolemPrototype))
            return false;

        var mind = _mindContainerQuery.TryGetComponent(target, out var mindComp) ? mindComp.Mind : null;

        _reconstructing.Add(shard.Owner);
        _reconstructing.Add(target);
        EntityUid? candidate = null;
        var committed = false;
        try
        {
            var golem = Spawn(shard.Comp.GolemPrototype, _transform.GetMoverCoordinates(target));
            candidate = golem;
            EnsureComp<ClockworkCultistComponent>(golem);
            var created = new ClockworkGolemCreatedEvent(golem, mind, target);
            RaiseLocalEvent(created);
            if (!created.Success)
                return false;

            // Исходники и экипировка сохраняются до подтверждения владения новым телом.
            var heldItems = new List<EntityUid>();
            foreach (var held in _hands.EnumerateHeld(target))
                heldItems.Add(held);
            foreach (var held in heldItems)
            {
                if (_hands.TryDrop(target, held, checkActionBlocker: false))
                    continue;
                if (_hands.IsHolding(target, held, out var handId) &&
                    _containers.TryGetContainer(target, handId, out var handContainer))
                    _containers.Remove(held, handContainer, force: true);
            }
            if (_inventory.TryGetContainerSlotEnumerator(target, out var slots))
            {
                while (slots.MoveNext(out var slot))
                    _inventory.TryUnequip(target, target, slot.ID, silent: true, force: true, reparent: true, checkDoafter: false);
            }

            committed = true;
            QueueDel(target);
            QueueDel(shard.Owner);
            _audio.PlayPvs(shard.Comp.ReviveSound, golem);
            _popup.PopupEntity(Loc.GetString("clockwork-shard-revive-success"), golem, user);
            return true;
        }
        finally
        {
            _reconstructing.Remove(target);
            _reconstructing.Remove(shard.Owner);
            if (!committed && candidate is { } failed && !TerminatingOrDeleted(failed))
                QueueDel(failed);
        }
    }

    /// <summary>
    /// Проверяет, может ли <paramref name="user"/> раздавить зачарованный осколок для высвобождения силы.
    /// </summary>
    public bool CanActivateShardEnchant(
        Entity<ClockworkShardComponent?> shard,
        ActiveItemEnchantComponent activeEnchant,
        EntityUid user,
        bool quiet = false)
    {
        if (TerminatingOrDeleted(shard.Owner) || EntityManager.IsQueuedForDeletion(shard.Owner) ||
            _reconstructing.Contains(shard.Owner) ||
            !_shardQuery.Resolve(shard, ref shard.Comp, false))
            return false;

        return _cultistQuery.HasComponent(user);
    }

    /// <summary>
    /// Раздавливает <paramref name="shard"/> и запускает эффект активной чары.
    /// </summary>
    public bool TryActivateShardEnchant(
        Entity<ClockworkShardComponent?> shard,
        ActiveItemEnchantComponent activeEnchant,
        EntityUid user)
    {
        if (TerminatingOrDeleted(shard.Owner) || EntityManager.IsQueuedForDeletion(shard.Owner) ||
            !_shardQuery.Resolve(shard, ref shard.Comp, false))
            return false;

        if (!CanActivateShardEnchant((shard.Owner, shard.Comp), activeEnchant, user))
            return false;

        DoActivateShardEnchant((shard.Owner, shard.Comp), activeEnchant, user);
        return true;
    }

    private void DoActivateShardEnchant(Entity<ClockworkShardComponent> shard, ActiveItemEnchantComponent activeEnchant, EntityUid user)
    {
        if (!_net.IsServer)
            return;

        QueueDel(shard.Owner);
        var userCoords = _transform.GetMapCoordinates(user);
        var moverCoords = _transform.GetMoverCoordinates(user);

        _audio.PlayPvs(shard.Comp.ShatterSound, user);
        _popup.PopupEntity(Loc.GetString("clockwork-shard-crush"), user, user);

        if (activeEnchant.EnchantId == shard.Comp.EmpEnchant)
        {
            // Запускаем внешний лёгкий и внутренний сильный культовый ЭМИ-импульс (не затрагивающий служителей Ратвара).
            TriggerClockworkEmpPulse(userCoords, shard.Comp.EmpLightRange, shard.Comp.EmpLightEnergy, shard.Comp.EmpLightDisableDuration, user);
            TriggerClockworkEmpPulse(userCoords, shard.Comp.EmpRange, shard.Comp.EmpEnergy, shard.Comp.EmpDisableDuration, user, playSound: false);
            _expandingWave.SpawnEmpWave(userCoords, shard.Comp.EmpRange, shard.Comp.StrongEmpVisual);
            _expandingWave.SpawnEmpWave(userCoords, shard.Comp.EmpLightRange, shard.Comp.LightEmpVisual);
        }
        else if (activeEnchant.EnchantId == shard.Comp.TimeEnchant)
        {
            Spawn(shard.Comp.TimeDomePrototype, moverCoords);
        }
        else if (activeEnchant.EnchantId == shard.Comp.ReconstructEnchant)
        {
            ActivateReconstruct(shard, user, moverCoords, userCoords);
        }

    }

    #endregion

    #region Helpers

    /// <summary>
    /// Запускает культовый ЭМИ-импульс, не затрагивающий служителей Ратвара (включая обращённых боргов и когскарабов).
    /// </summary>
    private void TriggerClockworkEmpPulse(
        MapCoordinates mapCoordinates,
        float range,
        float energyConsumption,
        TimeSpan duration,
        EntityUid? user = null,
        bool playSound = true)
    {
        foreach (var uid in _lookup.GetEntitiesInRange(mapCoordinates, range))
        {
            if (_cultistQuery.HasComponent(uid) || _cogscarabQuery.HasComponent(uid))
                continue;

            _emp.TryEmpEffects(uid, energyConsumption, duration, user);
        }

        if (_net.IsServer)
            Spawn(SharedEmpSystem.EmpPulseEffectPrototype, mapCoordinates);

        if (playSound)
            _audio.PlayPredicted(SharedEmpSystem.EmpSound, _transform.ToCoordinates(mapCoordinates), user);
    }

    private void ActivateReconstruct(Entity<ClockworkShardComponent> shard, EntityUid user, EntityCoordinates moverCoords, MapCoordinates userCoords)
    {
        _audio.PlayPvs(shard.Comp.ReconstructSound, moverCoords);

        // Сначала спавнится расширяющаяся волна, а конвертация и исцеление срабатывают через 2 секунды.
        var waveUid = Spawn(shard.Comp.ReconstructVisualPrototype, moverCoords);
        var wave = EnsureComp<ClockworkReconstructEffectComponent>(waveUid);
        wave.SpawnTime = _timing.CurTime;
        wave.TriggerTime = _timing.CurTime + wave.ExpandDuration;
        wave.Triggered = false;
        wave.User = user;
        wave.Radius = shard.Comp.ReconstructRadius;
        wave.ConversionMap = shard.Comp.ConversionMap;
        wave.ReconstructionPenalty = shard.Comp.ReconstructionPenalty;
        wave.ReconstructionMechConversion = shard.Comp.ReconstructionMechConversion;
        wave.ReconstructionEffect = shard.Comp.ReconstructionEffect;
        Dirty(waveUid, wave);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_net.IsServer)
            return;

        var curTime = _timing.CurTime;
        var query = EntityQueryEnumerator<ClockworkReconstructEffectComponent, TransformComponent>();
        while (query.MoveNext(out var waveUid, out var wave, out var xform))
        {
            if (wave.Triggered || curTime < wave.TriggerTime)
                continue;

            wave.Triggered = true;
            ExecuteReconstructWave(waveUid, wave, xform);
        }
    }

    private void ExecuteReconstructWave(EntityUid waveUid, ClockworkReconstructEffectComponent wave, TransformComponent xform)
    {
        var coords = xform.Coordinates;

        RaiseLocalEvent(new WorldConversionRequestedEvent(coords, wave.Radius, wave.ConversionMap));
        RaiseLocalEvent(new ClockworkReconstructionEvent(
            coords, wave.Radius, wave.User ?? waveUid, wave.ReconstructionPenalty, wave.ReconstructionMechConversion));

        _effects.TryApplyEffect(waveUid, new Content.Shared._Sunrise.EntityEffects.Effects.SunriseAreaEffect
        {
            Targets = new() { Radius = wave.Radius },
            Effects = [new NestedEffect { Proto = wave.ReconstructionEffect }],
        }, user: wave.User);
    }

    #endregion
}
