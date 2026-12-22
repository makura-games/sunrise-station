using Content.Shared._Sunrise.Humanoid.Events;
using Content.Shared._Sunrise.Humanoid;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Humanoid;
using Robust.Server.GameObjects;
using Robust.Shared.Physics;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Humanoid;

public sealed partial class HumanoidPhysicalStatsSystem : EntitySystem
{
    [Dependency] private PhysicsSystem _physics = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SunriseHumanoidProfileComponent, SunriseHumanoidProfileChangedEvent>(OnProfileChanged);
        SubscribeLocalEvent<SunriseHumanoidProfileComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<SunriseHumanoidProfileComponent> ent, ref MapInitEvent args)
    {
        // При создании из меню спавна нет события применения профиля игрока.
        if ((ent.Comp.Width != 1f || ent.Comp.Height != 1f) && TryComp<HumanoidProfileComponent>(ent, out var profile))
            ApplyPhysicalStats(ent, profile.Species, ent.Comp.Width, ent.Comp.Height);
    }

    private void OnProfileChanged(Entity<SunriseHumanoidProfileComponent> ent, ref SunriseHumanoidProfileChangedEvent args)
    {
        ApplyPhysicalStats(ent, args.Species, args.Width, args.Height);
    }

    private void ApplyPhysicalStats(Entity<SunriseHumanoidProfileComponent> ent, ProtoId<SpeciesPrototype> speciesId, float width, float height)
    {
        if (!ProtoMan.TryIndex(speciesId, out var species))
            return;

        if (!TryComp<FixturesComponent>(ent.Owner, out var fixtures))
            return;

        var weightMultiplier = GetWeightMultiplier(species, width, height);
        var physicalStats = EnsureComp<HumanoidPhysicalStatsComponent>(ent.Owner);

        foreach (var (fixtureId, fixture) in fixtures.Fixtures)
        {
            if (!physicalStats.BaseDensities.TryGetValue(fixtureId, out var baseDensity))
            {
                baseDensity = fixture.Density;
                physicalStats.BaseDensities[fixtureId] = baseDensity;
            }

            _physics.SetDensity(ent.Owner, fixtureId, fixture, baseDensity * weightMultiplier, manager: fixtures);
        }
    }

    private static float GetWeightMultiplier(SpeciesPrototype species, float width, float height)
    {
        var defaultWeight = GetProfileWeight(species, species.DefaultWidth, species.DefaultHeight);
        if (MathF.Abs(defaultWeight) < 0.0001f)
            return 1f;

        return MathF.Max(0.01f, GetProfileWeight(species, width, height) / defaultWeight);
    }

    private static float GetProfileWeight(SpeciesPrototype species, float width, float height)
    {
        return species.StandardWeight + species.StandardDensity * (width * height - 1f);
    }
}
