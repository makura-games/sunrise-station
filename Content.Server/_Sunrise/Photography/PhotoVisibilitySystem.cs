using Content.Shared.Clothing.Components;
using Content.Shared.Eye;
using Content.Shared.Stealth;
using Content.Shared.SubFloor;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Polymorph.Components;
using Content.Shared.Stealth.Components;
using Robust.Shared.Light;
using Robust.Shared.Map;

namespace Content.Server._Sunrise.Photography;

/// <summary>
/// Правила обычной камеры. Специальные режимы зрения не расширяют область съёмки.
/// </summary>
public sealed partial class PhotoVisibilitySystem : EntitySystem
{
    [Dependency] private SharedStealthSystem _stealth = default!;
    [Dependency] private LightLevelSystem _lights = default!;
    [Dependency] private OccluderSystem _occluders = default!;

    public bool CanSee(EntityUid viewer)
    {
        return TryComp<EyeComponent>(viewer, out var eye) &&
               (eye.VisibilityMask & EyeComponent.DefaultVisibilityMask) != 0 &&
               (eye.Target == null || eye.Target == viewer) &&
               !(TryComp<BlindableComponent>(viewer, out var blind) && blind.IsBlind);
    }

    public bool IsPublic(EntityUid uid)
    {
        return (!TryComp<VisibilityComponent>(uid, out var visibility) || (visibility.Layer & (int) VisibilityFlags.Normal) != 0) &&
               (!TryComp<StealthComponent>(uid, out var stealth) || !stealth.Enabled || _stealth.GetVisibility(uid, stealth) >= 1f) &&
               !(TryComp<SubFloorHideComponent>(uid, out var underFloor) && underFloor.IsUnderCover);
    }

    public string? VisiblePrototype(EntityUid uid)
    {
        if (TryComp<ChameleonDisguisedComponent>(uid, out var player))
            return CompOrNull<ChameleonDisguiseComponent>(player.Disguise)?.SourceProto?.Id;

        if (TryComp<ChameleonClothingComponent>(uid, out var clothing) && clothing.Default is { } disguise)
            return disguise.Id;

        return MetaData(uid).EntityPrototype?.ID;
    }

    public bool InSight(MapCoordinates origin, MapCoordinates point, EntityUid? surface = null, float range = 5f)
    {
        return _occluders.InRangeUnoccluded(origin, point, range, surface,
            static (entity, ignored) => entity.Owner == ignored);
    }

    public bool Visible(MapCoordinates origin, MapCoordinates point, EntityUid? surface = null, float range = 5f)
    {
        return InSight(origin, point, surface, range) && IsLit(point);
    }

    public bool IsLit(MapCoordinates point)
    {
        return _lights.TryCalculateLightLevel(point, out var level) && level >= 0.1f;
    }
}
