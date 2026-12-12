using Robust.Shared.Prototypes;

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

    /// <summary>Строковый ID entity-прототипа с <see cref="Content.Shared._Sunrise.TapePlayer.MusicTapeComponent"/>; ищется при запуске музыки и используется вместо <see cref="Way"/>.</summary>
    [DataField]
    public string? MusicTape;

    /// <summary>Путь к звуковому файлу в ресурсах, используемый вместо прототипа кассеты.</summary>
    [DataField("way")]
    public string? Way;

    public bool HasSingleSoundSource => (MusicTape is not null) ^ !string.IsNullOrWhiteSpace(Way);
}
