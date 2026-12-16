using Content.Server.Polymorph.Systems;
using Content.Shared._Sunrise.Xenobiology.EntityEffects;
using Content.Shared.EntityEffects;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Polymorph;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Xenobiology;

public sealed partial class SpeciesMutationEntityEffectSystem : EntityEffectSystem<HumanoidProfileComponent, SpeciesMutation>
{
    [Dependency] private PolymorphSystem _polymorph = default!;

    private readonly Dictionary<EntityUid, ProtoId<SpeciesPrototype>> _pending = new();

    protected override void Effect(Entity<HumanoidProfileComponent> entity, ref EntityEffectEvent<SpeciesMutation> args)
    {
        var targetSpecies = args.Effect.Species;
        if (entity.Comp.Species == targetSpecies || args.Effect.RequiredAmount <= 0f || args.Scale <= 0f)
            return;

        var doseComponent = EnsureComp<SpeciesMutationDoseComponent>(entity);
        var doses = doseComponent.Doses;

        doses.TryGetValue(targetSpecies, out var progress);
        progress += args.Scale;
        if (progress < args.Effect.RequiredAmount)
        {
            doses[targetSpecies] = progress;
            return;
        }

        doses.Remove(targetSpecies);
        if (doses.Count == 0)
            RemComp<SpeciesMutationDoseComponent>(entity);

        // Создание нового тела меняет коллекцию, которую обходит система метаболизма.
        _pending.TryAdd(entity.Owner, targetSpecies);
    }

    public override void Update(float frameTime)
    {
        foreach (var (entity, targetSpecies) in _pending)
        {
            if (TerminatingOrDeleted(entity) || !ProtoMan.TryIndex(targetSpecies, out SpeciesPrototype? species))
                continue;

            _polymorph.PolymorphEntity(entity, new PolymorphConfiguration
            {
                Entity = species.Prototype,
                Forced = true,
                TransferDamage = true,
                TransferName = true,
                TransferHumanoidAppearance = false,
                Inventory = PolymorphInventoryChange.Transfer,
                IgnoreAllowRepeatedMorphs = true,
                RevertOnCrit = false,
                RevertOnDeath = false,
                RevertOnDelete = false,
                PolymorphPopup = null,
            });
        }

        _pending.Clear();
    }
}

[RegisterComponent]
public sealed partial class SpeciesMutationDoseComponent : Component
{
    public Dictionary<ProtoId<SpeciesPrototype>, float> Doses = new();
}
