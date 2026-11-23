using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.WorldConversion;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Sound;
using Robust.Shared.Map;

namespace Content.Shared._Sunrise.ItemEnchant;

/// <summary>
/// Strange Shard partial of <see cref="ItemEnchantSystem"/>: handles shard crushing enchantments
/// (EMP burst, temporal stasis dome, area reconstruction) and dead cultist golem resurrection.
/// </summary>
public sealed partial class ItemEnchantSystem
{
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainer = default!;
    [Dependency] private WorldConversionSystem _worldConversion = default!;

    [Dependency] private EntityQuery<ClockworkShardComponent> _shardQuery = default!;
    [Dependency] private EntityQuery<MindContainerComponent> _mindContainerQuery = default!;
    [Dependency] private EntityQuery<BloodstreamComponent> _bloodstreamQuery = default!;

    private void InitializeShard()
    {
        SubscribeLocalEvent<ClockworkCultistComponent, InteractUsingEvent>(OnCultistInteractUsingShard);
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
    /// Checks whether interacting with a world target via a strange shard is valid (cultist golem revival).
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
    /// Attempts to handle a world interaction with a strange shard.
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
    /// Checks whether <paramref name="user"/> can use a strange shard in hand (open enchant menu or crush to trigger).
    /// </summary>
    public bool CanUseShardInHand(Entity<ClockworkShardComponent?> shard, EntityUid user, bool quiet = false)
    {
        if (!_shardQuery.Resolve(shard, ref shard.Comp, false))
            return false;

        if (!_cultistQuery.HasComponent(user))
            return false;

        if (_activeEnchantQuery.TryGetComponent(shard.Owner, out var activeEnchant))
            return CanActivateShardEnchant((shard.Owner, shard.Comp), activeEnchant, user, quiet);

        return _enchantableQuery.HasComponent(shard.Owner);
    }

    /// <summary>
    /// Attempts to open the enchant selection menu or crush an already enchanted shard in hand.
    /// </summary>
    public bool TryUseShardInHand(Entity<ClockworkShardComponent?> shard, EntityUid user)
    {
        if (!_shardQuery.Resolve(shard, ref shard.Comp, false))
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
    /// Checks whether <paramref name="target"/> is a dead cultist with a mind present, eligible to be revived as a brass golem.
    /// </summary>
    public bool CanReviveCultistAsGolem(
        Entity<ClockworkShardComponent?> shard,
        EntityUid target,
        EntityUid user,
        bool quiet = false)
    {
        if (!_shardQuery.Resolve(shard, ref shard.Comp, false))
            return false;

        if (!_mobState.IsDead(target) || !_cultistQuery.HasComponent(target))
            return false;

        // На клиенте MindContainerComponent другого игрока может не иметь синхронизированного Mind — детальную проверку делает сервер.
        if (_net.IsServer)
        {
            if (!_mindContainerQuery.TryGetComponent(target, out var mindComp) || mindComp.Mind == null)
                return false;
        }
        else if (!_mindContainerQuery.TryGetComponent(target, out var clientMindComp) || !clientMindComp.HasMind)
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Attempts to consume <paramref name="shard"/> and revive a dead cultist into a brass golem.
    /// </summary>
    public bool TryReviveCultistAsGolem(Entity<ClockworkShardComponent?> shard, EntityUid target, EntityUid user)
    {
        if (!_shardQuery.Resolve(shard, ref shard.Comp, false))
            return false;

        if (!CanReviveCultistAsGolem((shard.Owner, shard.Comp), target, user))
            return false;

        DoReviveCultistAsGolem((shard.Owner, shard.Comp), target, user);
        return true;
    }

    private void DoReviveCultistAsGolem(Entity<ClockworkShardComponent> shard, EntityUid target, EntityUid user)
    {
        if (!_net.IsServer)
            return;

        if (!_mindContainerQuery.TryGetComponent(target, out var mindComp) || mindComp.Mind == null)
            return;

        var targetCoords = _transform.GetMoverCoordinates(target);

        // Сбрасываем предметы из рук и весь инвентарь трупа на пол перед удалением тела.
        foreach (var held in _hands.EnumerateHeld(target))
        {
            _hands.TryDrop(target, held, checkActionBlocker: false);
        }

        if (_inventory.TryGetContainerSlotEnumerator(target, out var slotEnumerator))
        {
            while (slotEnumerator.MoveNext(out var containerSlot))
            {
                _inventory.TryUnequip(target, target, containerSlot.ID, silent: true, force: true, reparent: true, checkDoafter: false);
            }
        }

        QueueDel(shard.Owner);

        var golem = Spawn(shard.Comp.GolemPrototype, targetCoords);

        _mind.TransferTo(mindComp.Mind.Value, golem);

        EnsureComp<ClockworkCultistComponent>(golem);

        QueueDel(target);

        _audio.PlayPvs(shard.Comp.ReviveSound, golem);
        _popup.PopupEntity(Loc.GetString("clockwork-shard-revive-success"), golem, user);
    }

    /// <summary>
    /// Checks whether <paramref name="user"/> can crush an enchanted shard to release its stored power.
    /// </summary>
    public bool CanActivateShardEnchant(
        Entity<ClockworkShardComponent?> shard,
        ActiveItemEnchantComponent activeEnchant,
        EntityUid user,
        bool quiet = false)
    {
        if (!_shardQuery.Resolve(shard, ref shard.Comp, false))
            return false;

        return _cultistQuery.HasComponent(user);
    }

    /// <summary>
    /// Attempts to crush <paramref name="shard"/> and trigger its active enchantment effect.
    /// </summary>
    public bool TryActivateShardEnchant(
        Entity<ClockworkShardComponent?> shard,
        ActiveItemEnchantComponent activeEnchant,
        EntityUid user)
    {
        if (!_shardQuery.Resolve(shard, ref shard.Comp, false))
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

        var userCoords = _transform.GetMapCoordinates(user);
        var moverCoords = _transform.GetMoverCoordinates(user);

        _audio.PlayPvs(shard.Comp.ShatterSound, user);
        _popup.PopupEntity(Loc.GetString("clockwork-shard-crush"), user, user);

        if (activeEnchant.EnchantId == shard.Comp.EmpEnchant)
        {
            // По DM-эталону (empulse 4, 6) запускаем внешний лёгкий и внутренний сильный ЭМИ-импульс.
            _emp.EmpPulse(userCoords, shard.Comp.EmpLightRange, shard.Comp.EmpLightEnergy, shard.Comp.EmpLightDisableDuration, user);
            _emp.EmpPulse(userCoords, shard.Comp.EmpRange, shard.Comp.EmpEnergy, shard.Comp.EmpDisableDuration, user);
        }
        else if (activeEnchant.EnchantId == shard.Comp.TimeEnchant)
        {
            Spawn(shard.Comp.TimeDomePrototype, moverCoords);
        }
        else if (activeEnchant.EnchantId == shard.Comp.ReconstructEnchant)
        {
            ActivateReconstruct(shard, user, moverCoords, userCoords);
        }

        QueueDel(shard.Owner);
    }

    #endregion

    #region Helpers

    private void ActivateReconstruct(Entity<ClockworkShardComponent> shard, EntityUid user, EntityCoordinates moverCoords, MapCoordinates userCoords)
    {
        _audio.PlayPvs(shard.Comp.ReconstructSound, moverCoords);

        // По DM сначала спавнится расширяющаяся волна, а конвертация и исцеление срабатывают через 2 секунды.
        var waveUid = Spawn(shard.Comp.ReconstructVisualPrototype, moverCoords);
        var wave = EnsureComp<ClockworkReconstructEffectComponent>(waveUid);
        wave.SpawnTime = _timing.CurTime;
        wave.TriggerTime = _timing.CurTime + wave.ExpandDuration;
        wave.Triggered = false;
        wave.User = user;
        wave.Radius = shard.Comp.ReconstructRadius;
        wave.ConversionMap = shard.Comp.ConversionMap;
        wave.BruteHeal = shard.Comp.ReconstructBruteHeal;
        wave.BurnHeal = shard.Comp.ReconstructBurnHeal;
        wave.EpinephrineReagent = shard.Comp.EpinephrineReagent;
        wave.EpinephrineAmount = shard.Comp.EpinephrineAmount;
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
        var mapCoords = _transform.GetMapCoordinates(waveUid, xform);

        _worldConversion.ConvertArea(coords, wave.Radius, wave.ConversionMap);

        foreach (var ent in _lookup.GetEntitiesInRange(mapCoords, wave.Radius))
        {
            // По DM волна реконструкции обращает в культ оказавшихся в радиусе киборгов и ИИ.
            if ((_borgQuery.HasComponent(ent) || _aiCoreQuery.HasComponent(ent))
                && !_cultistQuery.HasComponent(ent)
                && !_mobState.IsDead(ent))
            {
                RaiseLocalEvent(new ConvertSiliconToClockworkEvent(ent, wave.User ?? waveUid));
            }

            if (!_cultistQuery.HasComponent(ent) || _mobState.IsDead(ent))
                continue;

            HealUpTo(ent, wave.BruteHeal, wave.User, "Brute");
            HealUpTo(ent, wave.BurnHeal, wave.User, "Burn");
            _bloodstream.TryModifyBleedAmount(ent, -100f);

            if (_bloodstreamQuery.TryGetComponent(ent, out var blood)
                && blood.BloodSolution != null)
            {
                _solutionContainer.TryAddReagent(blood.BloodSolution.Value, wave.EpinephrineReagent, wave.EpinephrineAmount);
            }
        }
    }

    #endregion
}
