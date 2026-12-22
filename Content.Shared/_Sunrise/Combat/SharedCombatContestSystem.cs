using Content.Shared._Sunrise.Humanoid;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Physics.Components;

namespace Content.Shared._Sunrise.Combat;

public sealed partial class SharedCombatContestSystem : EntitySystem
{
    [Dependency] private SharedStaminaSystem _stamina = default!;

    public float Advantage(EntityUid attacker, EntityUid target)
    {
        var mass = 1f;
        if (TryComp<PhysicsComponent>(attacker, out var a) && TryComp<PhysicsComponent>(target, out var b)
            && a.FixturesMass > 0 && b.FixturesMass > 0)
            mass = MathF.Sqrt(a.FixturesMass / b.FixturesMass);

        var leverage = Height(attacker) is { } ha && Height(target) is { } hb
            ? Math.Clamp(1f + 0.25f * (ha / hb - 1f), 0.95f, 1.05f)
            : 1f;

        // Усталость атакующего ослабляет действие, усталость цели облегчает удержание.
        var fatigue = 1f + 0.2f * (Fatigue(target) - Fatigue(attacker));
        return Math.Clamp(mass * leverage * fatigue, 0.8f, 1.25f);
    }

    public float ThrowRangeFactor(EntityUid user)
    {
        if (!TryProfile(user, out var species, out var profile))
            return 1f;

        var standard = species.StandardWeight + species.StandardDensity * (species.DefaultWidth * species.DefaultHeight - 1f);
        var weight = species.StandardWeight + species.StandardDensity * (profile.Width * profile.Height - 1f);
        return standard > 0 ? Math.Clamp(MathF.Sqrt(MathF.Max(weight, 0) / standard), 0.85f, 1.15f) : 1f;
    }

    private float Fatigue(EntityUid uid)
    {
        return TryComp<StaminaComponent>(uid, out var stamina) && stamina.CritThreshold > 0
            ? Math.Clamp(_stamina.GetStaminaDamage(uid, stamina) / stamina.CritThreshold, 0f, 1f)
            : 0f;
    }

    private float? Height(EntityUid uid)
    {
        if (!TryProfile(uid, out var species, out var profile))
            return null;

        var span = species.MaxHeight - species.MinHeight;
        var t = span > 0 ? Math.Clamp((profile.Height - species.MinHeight) / span, 0f, 1f) : 0f;
        return MathF.Max(1f, species.MinHeightCm + (species.MaxHeightCm - species.MinHeightCm) * t);
    }

    private bool TryProfile(EntityUid uid, out SpeciesPrototype species, out SunriseHumanoidProfileComponent profile)
    {
        species = default!;
        return TryComp(uid, out profile!) && TryComp<HumanoidProfileComponent>(uid, out var humanoid)
            && ProtoMan.TryIndex(humanoid.Species, out species!);
    }
}
