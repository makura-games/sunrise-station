using Content.Server._Sunrise.ClockworkCult.Silicons;
using Content.Shared._Sunrise.ClockworkCult.Effects;
using Content.Shared._Sunrise.EntityEffects.Effects;
using Content.Shared.Humanoid;
using Content.Shared.Mech.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;

namespace Content.Server._Sunrise.ClockworkCult.Effects;

public sealed partial class ClockworkConvertHumanoidEntityEffectSystem : ConversionEntityEffectSystem<HumanoidProfileComponent, ClockworkConvertHumanoid>
{
    [Dependency] private ClockworkCultistSystem _cultists = default!;
    protected override bool TryConvert(Entity<HumanoidProfileComponent> entity, ClockworkConvertHumanoid effect, EntityUid? user)
        => _cultists.TryConvertFinalWaveHumanoid((entity.Owner, entity.Comp));
}

public sealed partial class ClockworkConvertBorgEntityEffectSystem : ConversionEntityEffectSystem<BorgChassisComponent, ClockworkConvertBorg>
{
    [Dependency] private ClockworkBorgUpgradeSystem _borgs = default!;
    protected override bool TryConvert(Entity<BorgChassisComponent> entity, ClockworkConvertBorg effect, EntityUid? user)
        => _borgs.TryConvertBorgFull(entity);
}

public sealed partial class ClockworkConvertAiEntityEffectSystem : ConversionEntityEffectSystem<StationAiCoreComponent, ClockworkConvertAi>
{
    [Dependency] private ClockworkBorgUpgradeSystem _borgs = default!;
    protected override bool TryConvert(Entity<StationAiCoreComponent> entity, ClockworkConvertAi effect, EntityUid? user)
        => _borgs.TryConvertStationAiToClockwork(entity);
}

