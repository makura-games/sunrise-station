using Content.Shared._Sunrise.Schizophrenia;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Schizophrenia;

/// <summary>
/// Временное состояние отложенного появления теневого силуэта у цели галлюцинации.
/// </summary>
[RegisterComponent]
public sealed partial class PendingShadowStalkerComponent : Component
{
    /// <summary>
    /// Прототип настроек шизофрении, с которым был запущен эффект.
    /// </summary>
    public ProtoId<SchizophreniaPrototype> Config = "DefaultSchizophrenia";

    /// <summary>
    /// Время, когда должен появиться силуэт.
    /// </summary>
    public TimeSpan SpawnTime;

    /// <summary>
    /// Длительность преследования силуэтом цели.
    /// </summary>
    public float ChaseDuration;
}
