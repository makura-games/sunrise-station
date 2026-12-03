using Content.Shared._Sunrise.WorldConversion;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.WorldConversion;

/// <summary>
/// Обращает полы и сущности вокруг источника по профилю WorldConversionMapPrototype.
/// Выполняет автоматические и ручные импульсы с учётом интервала, закрепления и нахождения в контейнере.
/// </summary>
public sealed partial class WorldConversionPulseSystem : EntitySystem
{
    [Dependency] private WorldConversionSystem _conversion = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<WorldConversionPulseComponent>();
        while (query.MoveNext(out var uid, out var pulse))
        {
            if (pulse.Automatic)
                TryPulse((uid, pulse));
        }
    }

    /// <summary>Проверяет состояние источника, таймер, радиус и наличие профиля конверсии.</summary>
    public bool CanPulse(Entity<WorldConversionPulseComponent?> ent, bool quiet = false,
        float? radius = null, ProtoId<WorldConversionMapPrototype>? map = null)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;
        var range = radius ?? ent.Comp.Radius;
        var profile = map ?? ent.Comp.ConversionMap;
        return ent.Comp.Enabled && !Paused(ent) &&
               !TerminatingOrDeleted(ent) && !EntityManager.IsQueuedForDeletion(ent) &&
               ent.Comp.Interval >= TimeSpan.Zero && (!ent.Comp.Automatic || ent.Comp.Interval > TimeSpan.Zero) &&
               float.IsFinite(range) && range >= 0 && range <= (ent.Comp.ConvertArea ? 32 : 8) &&
               (ent.Comp.ConvertArea || ent.Comp.FloorConversions is > 0 and <= 8) &&
               _timing.CurTime >= ent.Comp.NextPulse && !string.IsNullOrEmpty(profile.Id) &&
               _prototypes.HasIndex(profile) &&
               (!ent.Comp.RequireAnchored || Transform(ent).Anchored) &&
               !_containers.IsEntityOrParentInContainer(ent);
    }

    /// <summary>Обращает полы или всю область вокруг источника согласно выбранному режиму.</summary>
    /// <returns>true, если импульс выполнен, даже если подходящих для замены целей нет.</returns>
    /// <remarks>Успешный запуск сдвигает NextPulse на Interval, в том числе при ручном вызове.</remarks>
    public bool TryPulse(Entity<WorldConversionPulseComponent?> ent, float? radius = null,
        ProtoId<WorldConversionMapPrototype>? map = null)
    {
        if (!CanPulse(ent, radius: radius, map: map) || !Resolve(ent, ref ent.Comp))
            return false;
        ent.Comp.NextPulse = _timing.CurTime + ent.Comp.Interval;
        var center = Transform(ent).Coordinates;
        var range = radius ?? ent.Comp.Radius;
        var profile = map ?? ent.Comp.ConversionMap;
        if (ent.Comp.ConvertArea)
            _conversion.ConvertArea(center, range, profile, playEffect: ent.Comp.PlayEffect);
        else
        {
            for (var i = 0; i < ent.Comp.FloorConversions; i++)
            {
                if (!_conversion.TryConvertNeighborFloor(center, profile,
                        (int) range, ent.Comp.PlayEffect))
                    break;
            }
        }
        return true;
    }
}
