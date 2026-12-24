using Content.Shared._Sunrise.TTS;
using Content.Shared.FixedPoint;
using Content.Shared.Radio;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Trigger;

/// <summary>
/// Отправляет предупреждение в выбранный канал связи от имени сущности,
/// когда её суммарный урон достигает или превышает заданный порог.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class RattleOnDamageComponent : Component
{
    [DataField]
    public HashSet<ProtoId<RadioChannelPrototype>> RadioChannels = new() { "Security" };

    [DataField]
    public FixedPoint2 DamageThreshold = FixedPoint2.New(10);

    [DataField]
    public LocId Message = "rattle-on-damage-breach-message";

    [DataField]
    public SoundSpecifier? Sound;

    [DataField]
    public ProtoId<TTSVoicePrototype>? TtsVoice = "Portal2FactCore";

    [DataField]
    public bool SendToMessenger;

    [DataField]
    public bool ResetOnHeal = true;

    [DataField]
    public bool IgnoreWhenUnlocked = true;

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(15);

    [ViewVariables, NonSerialized]
    public bool Triggered;

    [ViewVariables, AutoPausedField, NonSerialized]
    public TimeSpan NextAlertTime = TimeSpan.Zero;
}
