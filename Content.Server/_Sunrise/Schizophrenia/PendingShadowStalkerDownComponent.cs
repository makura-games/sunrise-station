using Content.Shared._Sunrise.Schizophrenia;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Schizophrenia;

/// <summary>
/// Временное состояние отложенного оглушения цели после поимки теневого силуэта.
/// </summary>
[RegisterComponent]
public sealed partial class PendingShadowStalkerDownComponent : Component
{
    /// <summary>
    /// Прототип настроек шизофрении, с которым был запущен эффект.
    /// </summary>
    public ProtoId<SchizophreniaPrototype> Config = "DefaultSchizophrenia";

    /// <summary>
    /// Время, когда цель должна получить урон по выносливости и вскрикнуть.
    /// </summary>
    public TimeSpan DownTime;
}
