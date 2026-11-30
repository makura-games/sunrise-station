using Content.Shared._Sunrise.WorldConversion;
using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Effects;

/// <summary>Последствия культовой волны; профиль выбирается при запуске.</summary>
[DataDefinition]
public sealed partial class ClockworkConversionProfile
{
    public static readonly ProtoId<WorldConversionMapPrototype> DefaultConversionMap = "ClockworkWorldConversion";

    /// <summary>Энергия ЭМИ для боргов, не поддавшихся обращению.</summary>
    [DataField] public float BorgEmpEnergy = 50000f;
    /// <summary>Длительность ЭМИ для боргов.</summary>
    [DataField] public TimeSpan BorgEmpDuration = TimeSpan.FromSeconds(15);
    /// <summary>Длительность сбивания защищённых целей.</summary>
    [DataField] public TimeSpan ResistKnockdownDuration = TimeSpan.FromSeconds(4);
    /// <summary>Длительность оглушения окаменевших целей.</summary>
    [DataField] public TimeSpan PetrifyStunDuration = TimeSpan.FromSeconds(30);
    /// <summary>Длительность немоты окаменевших целей.</summary>
    [DataField] public TimeSpan PetrifyMuteDuration = TimeSpan.FromSeconds(30);
    /// <summary>Эффект окаменения.</summary>
    [DataField] public EntProtoId PetrifyEffectProto = "SunriseClockworkGearConvertEffect";
    /// <summary>Эффект немоты.</summary>
    [DataField] public EntProtoId MutedStatusEffectProto = "StatusEffectMuted";
    /// <summary>Урон при сопротивлении обращению.</summary>
    [DataField] public DamageSpecifier WaveResistDamage = new() { DamageDict = { ["Heat"] = 25, ["Shock"] = 20 } };
    /// <summary>Звук прохождения фронта.</summary>
    [DataField] public SoundSpecifier WavePassSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/cult_spell.ogg", AudioParams.Default.WithVolume(-1f));
}
