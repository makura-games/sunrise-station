// ReSharper disable once CheckNamespace
namespace Content.Shared.Weapons.Melee.Events;

public sealed partial class MeleeHitEvent
{
    /// <summary>Удерживаемый участник успешного финишера, в том числе при ударе об окружение.</summary>
    public EntityUid? SunriseFinisherTarget;
}
