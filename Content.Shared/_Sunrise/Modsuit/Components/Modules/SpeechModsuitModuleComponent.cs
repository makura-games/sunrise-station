using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Content.Shared.Speech;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Модуль, который меняет манеру речи владельца, например усиливает его голос.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(SpeechModsuitModuleSystem))]
public sealed partial class SpeechModsuitModuleComponent : Component
{
    /// <summary>
    /// Манера речи, пока модуль работает.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<SpeechVerbPrototype> Verb;
}
