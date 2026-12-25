using Content.Server.GameTicking.Presets;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Server._Sunrise.GameTicking.Events;

/// <summary>
/// Правило Secret выбрало режим и сейчас добавит его правила в раунд.
/// </summary>
/// <remarks>
/// Выбранный режим не становится текущим режимом раунда: им остаётся тот, в чей состав входит правило Secret.
/// </remarks>
/// <param name="Preset">Выбранный режим.</param>
[ByRefEvent]
public readonly record struct SecretPresetSelectedEvent(ProtoId<GamePresetPrototype> Preset);
