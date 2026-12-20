using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Audio;

/// <summary>
/// Прототип акустических параметров помещений, зон и градаций реверберации по площади комнаты.
/// </summary>
[Prototype]
public sealed partial class RoomReverbPrototype : IPrototype
{
    /// <summary>
    /// Идентификатор прототипа реверберации по умолчанию.
    /// </summary>

    /// <summary>
    /// Идентификатор прототипа реверберации для критического состояния персонажа.
    /// </summary>
    public static readonly ProtoId<RoomReverbPrototype> Critical = "Critical";

    /// <summary>
    /// Идентификатор прототипа реверберации внутри скафандра в открытом космосе.
    /// </summary>
    public static readonly ProtoId<RoomReverbPrototype> Vacuum = "Vacuum";
    public static readonly ProtoId<RoomReverbPrototype> Default = "Default";

    /// <summary>
    /// Идентификатор прототипа реверберации для инженерных, грузовых и технических отсеков.
    /// </summary>
    public static readonly ProtoId<RoomReverbPrototype> Technical = "Technical";

    /// <summary>
    /// Идентификатор прототипа реверберации для медицинских, научных и стерильных помещений.
    /// </summary>
    public static readonly ProtoId<RoomReverbPrototype> Sterile = "Sterile";

    /// <summary>
    /// Идентификатор прототипа реверберации для жилых и ковровых помещений.
    /// </summary>
    public static readonly ProtoId<RoomReverbPrototype> Soft = "Soft";

    /// <summary>
    /// Идентификатор прототипа реверберации для просторных залов, церкви и мостика.
    /// </summary>
    public static readonly ProtoId<RoomReverbPrototype> Hall = "Hall";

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
    public int MinRoomTiles = 18;

    /// <summary>
    /// Максимальный радиус поиска тайлов при определении площади помещения.
    /// </summary>
    [DataField]
    public int MaxSearchTiles = 220;

    /// <summary>
    /// Порог мягкости обстановки, выше которого эхо полностью подавляется.
    /// </summary>
    [DataField]
    public float MaxSoftnessCutoff = 0.55f;

    /// <summary>
    /// Максимально допустимая доля открытых в космос границ помещения, при которой сохраняется атмосфера для эха.
    /// </summary>
    [DataField]
    public float MaxVacuumExposure = 0.15f;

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
    public float DelayScale = 1f;

}
