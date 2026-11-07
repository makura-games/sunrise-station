using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.WorldConversion;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Emp;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ItemEnchant;

public sealed partial class ItemEnchantSystem
{
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainer = default!;

    [Dependency] private EntityQuery<MindContainerComponent> _mindContainerQuery = default!;

    private static readonly EntProtoId GolemPrototype = "SunriseMobClockworkGolem";
    private static readonly EntProtoId TimeDomePrototype = "SunriseClockworkTimeStopDome";
    private static readonly EntProtoId ReconstructVisualPrototype = "SunriseEffectReconstruct";
    private static readonly SoundSpecifier ShatterSound = new SoundCollectionSpecifier("WindowShatter");
    private static readonly SoundSpecifier ReconstructSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/reconstruct.ogg");

    private void InitializeShard()
    {
        SubscribeLocalEvent<ClockworkShardComponent, AfterInteractEvent>(OnShardAfterInteract);
        SubscribeLocalEvent<ClockworkShardComponent, UseInHandEvent>(OnShardUseInHand);
    }

    private void OnShardAfterInteract(Entity<ClockworkShardComponent> shard, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target == null)
            return;

        if (TryReviveCultistAsGolem(shard.Owner, args.Target.Value, args.User))
            args.Handled = true;
    }

    private void OnShardUseInHand(Entity<ClockworkShardComponent> shard, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (!_activeEnchantQuery.TryGetComponent(shard.Owner, out var activeEnchant))
        {
            if (_enchantableQuery.TryGetComponent(shard.Owner, out var enchantable))
            {
                OpenEnchantSelectionMenu(shard.Owner, (shard.Owner, enchantable), args.User);
                args.Handled = true;
            }
            return;
        }

        if (TryActivateShardEnchant(shard.Owner, activeEnchant, args.User))
            args.Handled = true;
    }

    #region Shard Resurrection

    public bool TryReviveCultistAsGolem(EntityUid shard, EntityUid target, EntityUid user)
    {
        if (!_mobState.IsDead(target))
            return false;

        if (!_cultistQuery.HasComponent(target))
            return false;

        if (!_net.IsServer)
            return true;

        var targetCoords = _transform.GetMoverCoordinates(target);

        QueueDel(shard);

        var golem = Spawn(GolemPrototype, targetCoords);

        if (_mindContainerQuery.TryGetComponent(target, out var mindComp) && mindComp.Mind != null)
        {
            _mind.TransferTo(mindComp.Mind.Value, golem);
        }

        EnsureComp<ClockworkCultistComponent>(golem);

        QueueDel(target);

        _audio.PlayPvs(ReformSound, golem);
        _popup.PopupEntity(Loc.GetString("clockwork-shard-revive-success"), golem, user);

        return true;
    }

    #endregion

    #region Shard Enchants Activation

    private bool TryActivateShardEnchant(EntityUid shard, ActiveItemEnchantComponent activeEnchant, EntityUid user)
    {
        if (!_net.IsServer)
            return true;

        var userCoords = _transform.GetMapCoordinates(user);
        var moverCoords = _transform.GetMoverCoordinates(user);

        _audio.PlayPvs(ShatterSound, user);
        _popup.PopupEntity(Loc.GetString("clockwork-shard-crush"), user, user);

        switch (activeEnchant.EnchantId.Id)
        {
            case "ClockworkEnchantShardEmp":
                _emp.EmpPulse(userCoords, 5f, 10000f, TimeSpan.FromSeconds(15), user);
                break;

            case "ClockworkEnchantShardTime":
                Spawn(TimeDomePrototype, moverCoords);
                break;

            case "ClockworkEnchantShardReconstruct":
                ActivateReconstruct(user, moverCoords, userCoords);
                break;
        }

        QueueDel(shard);
        return true;
    }

    private void ActivateReconstruct(EntityUid user, EntityCoordinates moverCoords, MapCoordinates userCoords)
    {
        _audio.PlayPvs(ReconstructSound, moverCoords);
        Spawn(ReconstructVisualPrototype, moverCoords);

        _worldConversion.ConvertArea(moverCoords, 4.0f, "ClockworkWorldConversion");

        var healDamage = new DamageSpecifier();
        healDamage.DamageDict["Blunt"] = -15;
        healDamage.DamageDict["Slash"] = -15;
        healDamage.DamageDict["Piercing"] = -10;
        healDamage.DamageDict["Heat"] = -40;

        foreach (var ent in _lookup.GetEntitiesInRange(userCoords, 4.0f))
        {
            if (!_cultistQuery.HasComponent(ent) || _mobState.IsDead(ent))
                continue;

            _damageable.TryChangeDamage(ent, healDamage, true, origin: user);
            _bloodstream.TryModifyBleedAmount(ent, -100f);

            if (TryComp<BloodstreamComponent>(ent, out var blood)
                && blood.BloodSolution != null)
            {
                _solutionContainer.TryAddReagent(blood.BloodSolution.Value, "Epinephrine", FixedPoint2.New(5));
            }
        }
    }

    #endregion
}
