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

    /// <summary>
    /// Возвращает коэффициент преимущества атакующего с учётом массы, роста и усталости обоих участников.
    /// Чем он выше, тем сильнее толчок и тем сложнее цели вырваться из захвата.
    /// </summary>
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

    /// <summary>
    /// Возвращает отношение массы атакующего к массе цели.
    /// </summary>
    public float MassRatio(EntityUid attacker, EntityUid target)
    {
        var attackerWeight = ProfileWeight(attacker);
        var targetWeight = ProfileWeight(target);
        if (attackerWeight is > 0f && targetWeight is > 0f)
            return attackerWeight.Value / targetWeight.Value;

        if (TryComp<PhysicsComponent>(attacker, out var a) && TryComp<PhysicsComponent>(target, out var b)
            && a.FixturesMass > 0f && b.FixturesMass > 0f)
            return a.FixturesMass / b.FixturesMass;

        return 1f;
    }

    /// <summary>Общие весовые категории для броска из захвата и удара о стену.</summary>
    public (float StaminaFraction, int Blunt) GetGrabDamage(EntityUid? attacker, EntityUid target)
    {
        var ratio = attacker is { } user ? MassRatio(user, target) : 1f;
        return ratio switch
        {
            > 1.25f => (0.50f, 15),
            < 0.80f => (0.25f, 5),
            // 34% вместо трети исключают недобор до порога при округлении.
            _ => (0.34f, 10),
        };
    }

    /// <summary>
    /// Возвращает множитель дальности броска предметов от 0,85 до 1,15 в зависимости от веса
    /// персонажа относительно нормы для его вида. Без данных профиля возвращает 1.
    /// </summary>
    public float ThrowRangeFactor(EntityUid user)
    {
        if (!TryProfile(user, out var species, out var profile))
            return 1f;

        var standard = CalculateProfileWeight(species, species.DefaultWidth, species.DefaultHeight);
        var weight = CalculateProfileWeight(species, profile.Width, profile.Height);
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

    private float? ProfileWeight(EntityUid uid)
    {
        if (!TryProfile(uid, out var species, out var profile))
            return null;

        var weight = CalculateProfileWeight(species, profile.Width, profile.Height);
        return weight > 0f ? weight : null;
    }

    private static float CalculateProfileWeight(SpeciesPrototype species, float width, float height)
    {
        return species.StandardWeight + species.StandardDensity * (width * height - 1f);
    }
}
