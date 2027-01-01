using Content.Shared._Sunrise.Schizophrenia;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Schizophrenia;

/// <summary>
/// Временное состояние галлюцинации BrainTickle 4: паника и случайные эмоции.
/// </summary>
[RegisterComponent]
public sealed partial class BrainTickle4Component : Component
{
    /// <summary>
    /// Прототип настроек шизофрении, с которым был запущен эффект.
    /// </summary>
    public ProtoId<SchizophreniaPrototype> Config = "DefaultSchizophrenia";

    /// <summary>
    /// Время, когда эффект должен закончиться.
    /// </summary>
    public TimeSpan EndTime;

    /// <summary>
    /// Время следующей случайной эмоции.
    /// </summary>
    public TimeSpan NextEmoteTime;
}
