// ReSharper disable once CheckNamespace
namespace Content.Shared.Weapons.Misc;

/// <summary>Позволяет цели запретить захват гравитационным оружием.</summary>
public sealed class TetherAttemptEvent(EntityUid? user) : CancellableEntityEventArgs
{
    public readonly EntityUid? User = user;
}
