using Content.Shared._Sunrise.Light.ColorGrading;
using Content.Shared._Sunrise.TTS;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130
namespace Content.Shared.AlertLevel;

public sealed partial class AlertLevelPrototype
{
    [DataField]
    public bool ForceEndRound;

    [DataField]
    public ExtendedAccessOptions? ExtendedAccessOptions;

    /// <summary>Голос оповещения о смене кода тревоги.</summary>
    [DataField]
    public ProtoId<TTSVoicePrototype>? AnnounceVoice;

    /// <summary>
    /// Цветокоррекция обзора на гридах станции, пока действует этот уровень.
    /// </summary>
    [DataField]
    public ProtoId<ColorGradePrototype>? ColorGrade;
}

[DataDefinition]
public partial record struct ExtendedAccessOptions
{
    [DataField]
    public LocId? Announcement;

    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(60);
}
