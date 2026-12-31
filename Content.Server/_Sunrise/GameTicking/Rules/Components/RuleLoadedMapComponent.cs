using Robust.Shared.Map;

namespace Content.Server._Sunrise.GameTicking.Rules.Components;

/// <summary>
/// Запоминает карту, загруженную игровым правилом, чтобы удалить её вместе с правилом сорвавшегося режима.
/// </summary>
[RegisterComponent, Access(typeof(FailedPresetCleanupSystem))]
public sealed partial class RuleLoadedMapComponent : Component
{
    /// <summary>
    /// Карта, созданная правилом.
    /// </summary>
    [ViewVariables]
    public MapId Map = MapId.Nullspace;
}
