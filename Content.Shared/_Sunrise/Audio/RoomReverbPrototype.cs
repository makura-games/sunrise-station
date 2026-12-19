using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Audio;

/// <summary>
/// Прототип акустических параметров помещений и градаций реверберации по площади комнаты.
/// </summary>
[Prototype]
public sealed partial class RoomReverbPrototype : IPrototype
{
    /// <summary>
    /// Идентификатор прототипа реверберации по умолчанию.
    /// </summary>
    public static readonly ProtoId<RoomReverbPrototype> Default = "Default";

    /// <inheritdoc />
    [IdDataField]
    public string ID { get; private set; } = string.Empty;

    /// <summary>
    /// Список акустических профилей, отсортированный по возрастанию площади комнаты в тайлах.
    /// </summary>
    [DataField(required: true)]
    public List<RoomReverbTier> Tiers = new();

    /// <summary>
    /// Базовый множитель интенсивности эффекта реверберации.
    /// </summary>
    [DataField]
    public float Amount = 1f;

    /// <summary>
    /// Минимальная площадь комнаты в тайлах, начиная с которой активируется эхо.
    /// </summary>
    [DataField]
    public int MinRoomTiles = 4;

    /// <summary>
    /// Максимальный радиус поиска тайлов при определении площади помещения.
    /// </summary>
    [DataField]
    public int MaxSearchTiles = 220;

    /// <summary>
    /// Порог мягкости обстановки, выше которого эхо полностью подавляется (например, в комнатах с коврами и мебелью).
    /// </summary>
    [DataField]
    public float MaxSoftnessCutoff = 0.55f;

    /// <summary>
    /// Минимальное давление атмосферы в кПа, необходимое для распространения эха.
    /// </summary>
    [DataField]
    public float MinPressure = 30f;

    /// <summary>
    /// Возвращает подходящий акустический профиль для указанной площади помещения.
    /// </summary>
    /// <returns>Профиль реверберации <see cref="RoomReverbTier"/> для заданного количества тайлов.</returns>
    public RoomReverbTier TierFor(int roomSize)
    {
        foreach (var tier in Tiers)
        {
            if (roomSize <= tier.MaxTiles)
                return tier;
        }

        return Tiers[^1];
    }
}

/// <summary>
/// Описывает параметры реверберации для конкретного диапазона размеров комнат.
/// </summary>
[DataDefinition]
public sealed partial class RoomReverbTier
{
    /// <summary>
    /// Максимальная площадь комнаты в тайлах для данного уровня.
    /// </summary>
    [DataField(required: true)]
    public int MaxTiles;

    /// <summary>
    /// Пресет OpenAL EFX из ванильных прототипов аудио.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<AudioPresetPrototype> Preset;

    /// <summary>
    /// Множитель длительности затухания реверберации.
    /// </summary>
    [DataField]
    public float DecayScale = 1f;

    /// <summary>
    /// Множитель задержки ранних и поздних отражений от стен.
    /// </summary>
    [DataField]
    public float DelayScale = 3f;
}
