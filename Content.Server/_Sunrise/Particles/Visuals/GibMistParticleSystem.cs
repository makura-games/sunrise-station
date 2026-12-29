using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Prototypes;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Gibbing;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Particles;

/// <summary>
/// Проигрывает кровавый туман цвета крови сущности, пока она ещё не удалена гибом.
/// </summary>
public sealed partial class GibMistParticleSystem : EntitySystem
{
    [Dependency] private ParticleOrchestraSystem _orchestra = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private static readonly ProtoId<ParticleOrchestraPrototype> GibOrchestra = "GibMist";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BloodstreamComponent, BeingGibbedEvent>(OnBeingGibbed);
    }

    private void OnBeingGibbed(Entity<BloodstreamComponent> ent, ref BeingGibbedEvent args)
    {
        var color = Color.Red;
        var contents = ent.Comp.BloodReferenceSolution.Contents;
        if (contents.Count > 0 && _proto.TryIndex(contents[0].Reagent.Prototype, out ReagentPrototype? reagent))
            color = reagent.SubstanceColor;

        _orchestra.Play(
            new ParticleOrchestraSpecifier(GibOrchestra)
            {
                ColorOverride = color,
            },
            ent);
    }
}
