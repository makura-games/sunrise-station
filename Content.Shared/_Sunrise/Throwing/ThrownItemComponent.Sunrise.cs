// ReSharper disable once CheckNamespace
namespace Content.Shared.Throwing;

public sealed partial class ThrownItemComponent
{
    /// <summary>Серверный признак боевого удара, действующий в течение конкретного полёта.</summary>
    [NonSerialized]
    public bool SunriseCombatImpact;

    /// <summary>Обработанные сервером контакты броска из захвата за время конкретного полёта.</summary>
    [NonSerialized]
    public HashSet<EntityUid>? SunriseGrabContacts;
}
