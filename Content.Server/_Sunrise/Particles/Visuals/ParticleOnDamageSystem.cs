using System.Numerics;
using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Prototypes;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Destructible;
using Content.Shared.Materials;
using Robust.Shared.Map;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Particles;

/// <summary>
/// Проигрывает оркестры частиц в точке попадания и при разрушении сущности.
/// </summary>
public sealed partial class ParticleOnDamageSystem : EntitySystem
{
    [Dependency] private ParticleOrchestraSystem _orchestra = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityQuery<PhysicalCompositionComponent> _compositionQuery = default!;
    [Dependency] private EntityQuery<DamageableComponent> _damageableQuery = default!;

    private static readonly ProtoId<DamageTypePrototype> HeatDamage = "Heat";
    private static readonly ProtoId<DamageTypePrototype> ShockDamage = "Shock";

    private readonly Dictionary<ProtoId<MaterialPrototype>, ParticleMaterialReactionPrototype> _materialReactions = [];
    private readonly Dictionary<ProtoId<DamageModifierSetPrototype>, ParticleMaterialReactionPrototype> _modifierReactions = [];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ParticleOnDamageComponent, DamageDealtEvent>(OnDamageDealt);
        SubscribeLocalEvent<ParticleOnDamageComponent, ParticleDamageImpactEvent>(OnContact);
        SubscribeLocalEvent<ParticleOnDamageComponent, DestructionEventArgs>(OnDestruction);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        RebuildMaterialReactions();
    }

    /// <summary>
    /// Подбирает реакцию материала: явная из компонента, затем по преобладающему материалу состава,
    /// затем по набору модификаторов урона.
    /// </summary>
    public ParticleMaterialReactionPrototype? ResolveMaterialReaction(
        ParticleOnDamageComponent component,
        PhysicalCompositionComponent? composition,
        DamageableComponent? damageable)
    {
        if (component.Material is { } explicitMaterial && _proto.TryIndex(explicitMaterial, out var explicitReaction))
            return explicitReaction;

        if (composition != null)
        {
            ParticleMaterialReactionPrototype? dominantReaction = null;
            var dominantAmount = 0;
            foreach (var (material, amount) in composition.MaterialComposition)
            {
                if (amount <= dominantAmount || !_materialReactions.TryGetValue(material, out var reaction))
                    continue;

                dominantReaction = reaction;
                dominantAmount = amount;
            }

            if (dominantReaction != null)
                return dominantReaction;
        }

        return damageable?.DamageModifierSetId is { } modifier
            ? _modifierReactions.GetValueOrDefault(modifier)
            : null;
    }

    private void OnContact(Entity<ParticleOnDamageComponent> ent, ref ParticleDamageImpactEvent args)
    {
        ent.Comp.ContactPosition = args.WorldPosition;
        ent.Comp.ContactMovement = args.Movement;
        ent.Comp.ContactTick = _timing.CurTick;
    }

    private void OnDamageDealt(Entity<ParticleOnDamageComponent> ent, ref DamageDealtEvent args)
    {
        if (args.Origin is not { } origin || TerminatingOrDeleted(origin))
            return;

        var damage = args.Damage.GetTotal().Float();
        if (!float.IsFinite(damage) || damage <= 0f || damage < ent.Comp.MinimumImpactDamage)
            return;

        if (_timing.CurTime < ent.Comp.NextImpactTime)
            return;

        _damageableQuery.TryComp(ent, out var damageable);
        if (!TryResolveImpactOrchestra(ent, damageable, args.Damage, out var orchestra))
            return;

        MapCoordinates coordinates;
        Vector2 movement;
        if (ent.Comp.ContactTick == _timing.CurTick)
        {
            coordinates = new MapCoordinates(ent.Comp.ContactPosition, Transform(ent).MapID);
            movement = ent.Comp.ContactMovement;
        }
        else
        {
            coordinates = GetImpactCoordinates(ent, origin, out movement);
        }

        ent.Comp.NextImpactTime = _timing.CurTime + ent.Comp.ImpactCooldown;
        _orchestra.PlayAt(
            new ParticleOrchestraSpecifier(orchestra)
            {
                ColorOverride = ent.Comp.ColorOverride,
                Intensity = ent.Comp.ImpactIntensity,
            },
            coordinates,
            ent,
            origin,
            movement);
    }

    private void OnDestruction(Entity<ParticleOnDamageComponent> ent, ref DestructionEventArgs args)
    {
        if (!TryResolveDestructionOrchestra(ent, out var orchestra))
            return;

        _orchestra.Play(
            new ParticleOrchestraSpecifier(orchestra)
            {
                ColorOverride = ent.Comp.ColorOverride,
                Intensity = ent.Comp.DestructionIntensity,
            },
            ent);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<ParticleMaterialReactionPrototype>())
            RebuildMaterialReactions();
    }

    private bool TryResolveImpactOrchestra(
        Entity<ParticleOnDamageComponent> ent,
        DamageableComponent? damageable,
        DamageSpecifier damage,
        out ProtoId<ParticleOrchestraPrototype> orchestra)
    {
        if (ent.Comp.ImpactOrchestra is { } impactOverride)
        {
            orchestra = impactOverride;
            return true;
        }

        _compositionQuery.TryComp(ent, out var composition);
        var reaction = ResolveMaterialReaction(ent.Comp, composition, damageable);
        var resolved = GetImpactKind(damage) switch
        {
            ParticleImpactKind.Energy => reaction?.EnergyImpactOrchestra,
            ParticleImpactKind.Electrical => reaction?.ElectricalImpactOrchestra,
            _ => reaction?.KineticImpactOrchestra,
        };

        orchestra = resolved ?? default;
        return resolved != null;
    }

    private bool TryResolveDestructionOrchestra(
        Entity<ParticleOnDamageComponent> ent,
        out ProtoId<ParticleOrchestraPrototype> orchestra)
    {
        if (ent.Comp.DestructionOrchestra is { } destructionOverride)
        {
            orchestra = destructionOverride;
            return true;
        }

        orchestra = default;
        if (!ent.Comp.UseMaterialDestruction)
            return false;

        _compositionQuery.TryComp(ent, out var composition);
        _damageableQuery.TryComp(ent, out var damageable);
        if (ResolveMaterialReaction(ent.Comp, composition, damageable)?.DestructionOrchestra is not { } materialOrchestra)
            return false;

        orchestra = materialOrchestra;
        return true;
    }

    private static ParticleImpactKind GetImpactKind(DamageSpecifier damage)
    {
        var heat = GetPositiveDamage(damage, HeatDamage);
        var shock = GetPositiveDamage(damage, ShockDamage);

        if (shock > heat && shock > 0f)
            return ParticleImpactKind.Electrical;

        return heat > 0f
            ? ParticleImpactKind.Energy
            : ParticleImpactKind.Kinetic;
    }

    private static float GetPositiveDamage(DamageSpecifier damage, ProtoId<DamageTypePrototype> damageType)
    {
        return damage.DamageDict.TryGetValue(damageType, out var amount) && amount > 0
            ? amount.Float()
            : 0f;
    }

    private void RebuildMaterialReactions()
    {
        _materialReactions.Clear();
        _modifierReactions.Clear();

        foreach (var reaction in _proto.EnumeratePrototypes<ParticleMaterialReactionPrototype>())
        {
            foreach (var material in reaction.Materials)
            {
                if (!_materialReactions.TryAdd(material, reaction))
                    Log.Error($"Particle material '{material}' is assigned by more than one reaction prototype");
            }

            foreach (var modifier in reaction.DamageModifiers)
            {
                if (!_modifierReactions.TryAdd(modifier, reaction))
                    Log.Error($"Damage modifier '{modifier}' is assigned by more than one particle material reaction prototype");
            }
        }
    }

    // Без точной точки контакта берётся ближайшая к источнику урона точка на цели.
    private MapCoordinates GetImpactCoordinates(EntityUid target, EntityUid origin, out Vector2 movement)
    {
        var targetCoordinates = _transform.GetMapCoordinates(target);
        var originCoordinates = _transform.GetMapCoordinates(origin);
        movement = Vector2.Zero;

        if (targetCoordinates.MapId != originCoordinates.MapId)
            return targetCoordinates;

        if (_physics.TryGetNearest(target, origin, out var targetPoint, out _, out _))
            targetCoordinates = new MapCoordinates(targetPoint, targetCoordinates.MapId);

        movement = targetCoordinates.Position - originCoordinates.Position;
        return targetCoordinates;
    }

    private enum ParticleImpactKind : byte
    {
        Kinetic,
        Energy,
        Electrical,
    }
}
