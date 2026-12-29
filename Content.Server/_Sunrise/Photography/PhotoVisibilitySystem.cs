using System.Numerics;
using Content.Shared.Wall;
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

    // Пол и стены задают границы карты даже в полумраке. Порог света применяется к
    // содержимому, смываемым следам и допуску кадра, иначе на месте тёмного пола виден параллакс.
    internal bool GeometryVisible(MapCoordinates origin, MapCoordinates center, Angle rotation, float range,
        EntityUid? surface, out bool lit)
    {
        var seen = false;
        bool Check(Vector2 local)
        {
            var point = new MapCoordinates(center.Position + rotation.RotateVec(local), center.MapId);
            if (!InSight(origin, point, surface, range))
                return false;

            seen = true;
            return IsLit(point);
        }

        if (surface == null)
        {
            lit = Check(Vector2.Zero) || Check(new Vector2(-0.49f, -0.49f)) ||
                  Check(new Vector2(-0.49f, 0.49f)) || Check(new Vector2(0.49f, -0.49f)) ||
                  Check(new Vector2(0.49f, 0.49f));
            return seen;
        }

        // При взгляде вдоль стены луч к её центру пересекает соседнюю секцию.
        // Проверяем середину и края каждой обращённой к наблюдателю грани.
        bool Face(Vector2 normal, Vector2 tangent)
        {
            var middle = normal * 0.501f;
            return Check(middle) || Check(middle - tangent * 0.49f) || Check(middle + tangent * 0.49f);
        }

        var delta = (-rotation).RotateVec(origin.Position - center.Position);
        lit = MathF.Abs(delta.X) > 0.5f && Face(Vector2.UnitX * MathF.Sign(delta.X), Vector2.UnitY) ||
              MathF.Abs(delta.Y) > 0.5f && Face(Vector2.UnitY * MathF.Sign(delta.Y), Vector2.UnitX);
        if (seen || MathF.Abs(delta.X) <= 0.5f || MathF.Abs(delta.Y) <= 0.5f ||
            !HasComp<WallComponent>(surface.Value))
            return seen;

        // Во внутреннем углу обе грани закрыты соседними стенами. Проверяем общую
        // вершину со стороны наблюдателя. Для стыка нужен только спрайт стены,
        // поэтому эта проверка не открывает крепления и декали на закрытых гранях.
        var corner = new Vector2(MathF.Sign(delta.X), MathF.Sign(delta.Y)) * 0.501f;
        var vertex = new MapCoordinates(center.Position + rotation.RotateVec(corner), center.MapId);
        return InSight(origin, vertex, range: range);
    }
}
