using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Prototypes;
using Content.Shared._Sunrise.Particles.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Nutrition.Components;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым классом
namespace Content.Shared.Nutrition.EntitySystems;

public sealed partial class IngestionSystem
{
    [Dependency] private SharedParticleOrchestraSystem _particleOrchestra = default!;

    private static readonly ProtoId<ParticleOrchestraPrototype> IngestionCrumbsOrchestra = "IngestionCrumbs";

    /// <summary>
    /// Сыплет крошки цвета еды после укуса; напитки крошек не дают.
    /// </summary>
    private void PlayIngestionParticles(EntityUid eater, EntityUid food, EntityUid user, Solution eaten)
    {
        if (!TryComp<EdibleComponent>(food, out var edible) || edible.Edible == Drink)
            return;

        _particleOrchestra.PlayPredicted(
            new ParticleOrchestraSpecifier(IngestionCrumbsOrchestra)
            {
                ColorSource = ParticleVisualColorSource.TargetSpriteDominant,
                FallbackColor = eaten.GetColor(ProtoMan),
            },
            eater,
            user,
            food);
    }
}
