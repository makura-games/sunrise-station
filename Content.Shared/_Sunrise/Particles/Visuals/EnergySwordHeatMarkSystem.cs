using System.Numerics;
using Content.Shared._Sunrise.Particles.Systems;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Whitelist;

namespace Content.Shared._Sunrise.Particles;

/// <summary>
/// Оставляет тепловой след на конструкции, по которой попал включённый энергетический клинок.
/// </summary>
public sealed partial class EnergySwordHeatMarkSystem : EntitySystem
{
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private SharedParticleOrchestraSystem _orchestra = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<EnergySwordParticleVisualsComponent, MeleeHitEvent>(OnMeleeHit);
    }

    private void OnMeleeHit(Entity<EnergySwordParticleVisualsComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit || args.HitEntities.Count == 0)
            return;

        if (ent.Comp.HeatMarkWhitelist == null || !_toggle.IsActivated(ent.Owner))
            return;

        foreach (var target in args.HitEntities)
        {
            if (TerminatingOrDeleted(target) || !_whitelist.IsWhitelistPass(ent.Comp.HeatMarkWhitelist, target))
                continue;

            _orchestra.PlayPredicted(
                new ParticleOrchestraSpecifier(ent.Comp.HeatMarkOrchestra)
                {
                    SpawnOffset = GetContactOffset(target, args.User, ent.Comp.HeatMarkEdgeInset),
                },
                target,
                args.User);
        }
    }

    // Сервер не знает границ спрайта, поэтому точка контакта считается по тайлу цели.
    private Vector2 GetContactOffset(EntityUid target, EntityUid user, float inset)
    {
        var (targetPosition, targetRotation) = _transform.GetWorldPositionRotation(target);
        var toUser = (-targetRotation).RotateVec(_transform.GetWorldPosition(user) - targetPosition);
        var longestAxis = MathF.Max(MathF.Abs(toUser.X), MathF.Abs(toUser.Y));
        if (longestAxis < 0.0001f)
            return Vector2.Zero;

        return targetRotation.RotateVec(toUser * (0.5f * Math.Clamp(inset, 0f, 1f) / longestAxis));
    }
}
