using Robust.Shared.Prototypes;
using Robust.Shared.Audio;

namespace Content.Shared.Chemistry.Reagent;

public sealed partial class ReagentPrototype
{
    /// <summary>Дополнительная настройка музыки, проигрываемой во время действия статусного эффекта.</summary>
    [DataField]
    public ReagentIntoxicationMusic? IntoxicationMusic;
}

/// <summary>Настраивает запуск музыки реагента по статусному эффекту.</summary>
[DataDefinition]
public sealed partial class ReagentIntoxicationMusic
{
    /// <summary>Статусный эффект, при применении которого запускается музыка.</summary>
    [DataField(required: true)]
    public EntProtoId StatusEffect;

    /// <summary>ID прототипа кассеты из дополнительного набора ресурсов.</summary>
    [DataField]
    public string? MusicTape;

    /// <summary>Звук, используемый вместо прототипа кассеты.</summary>
    [DataField]
    public SoundSpecifier? Sound;

    /// <summary>Проверяет, что выбран ровно один источник звука, не проверяя существование прототипа или аудиофайла.</summary>
    public bool HasSingleSoundSource => (MusicTape is not null) ^ (Sound is not null);
}
