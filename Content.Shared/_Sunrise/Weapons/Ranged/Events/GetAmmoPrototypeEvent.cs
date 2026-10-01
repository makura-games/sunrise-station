using Robust.Shared.Prototypes;

namespace Content.Shared.Weapons.Ranged.Events;

/// <summary>
/// Позволяет заменить прототип снаряда перед его созданием.
/// </summary>
[ByRefEvent]
public struct GetAmmoPrototypeEvent
{
    public EntProtoId Prototype;
    public readonly int ShotIndex;

    public GetAmmoPrototypeEvent(EntProtoId prototype, int shotIndex)
    {
        Prototype = prototype;
        ShotIndex = shotIndex;
    }
}
