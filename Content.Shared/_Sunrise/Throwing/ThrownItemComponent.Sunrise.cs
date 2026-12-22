// ReSharper disable once CheckNamespace
namespace Content.Shared.Throwing;

public sealed partial class ThrownItemComponent
{
    // Только сервер. Флаг принадлежит конкретному полёту и исчезает вместе с ним.
    public bool SunriseCombatImpact;

    // Только для броска из захвата. Одна цель может иметь несколько фикстур.
    public HashSet<EntityUid>? SunriseGrabContacts;
}
