using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Nuke;

/// <summary>
/// Маппа празников и музыкальных колекций связанных сними ними.
/// </summary>
[Prototype]
public sealed partial class SunriseHolidayNukeMusicMapPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Список музыкальных колекция привязаных к празнику
    /// </summary>
    [DataField]
    public List<SunriseHolidayNukeMusicEntry> Entries = new();
}

/// <summary>
/// Музыкальная коллекция для одного праздника.
/// </summary>
[DataDefinition]
public sealed partial class SunriseHolidayNukeMusicEntry
{
    /// <summary>
    /// Идентификатор праздника.
    /// </summary>
    [DataField(required: true)]
    public string HolidayId = string.Empty;

    /// <summary>
    /// Коллекция звуков для праздника.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<SoundCollectionPrototype> SoundCollection;
}
