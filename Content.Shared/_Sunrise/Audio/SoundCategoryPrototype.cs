using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Audio;

/// <summary>
/// Правила клиентского микшера. Точное совпадение файла имеет приоритет над самым длинным префиксом.
/// </summary>
[Prototype]
public sealed partial class SoundCategoryPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public SoundCategory Category;

    /// <summary>
    /// Для применения правила у источника звука должен быть хотя бы один из этих компонентов.
    /// Пустой список снимает ограничение. Если совпадений нет, звук относится к прочим эффектам.
    /// </summary>
    [DataField]
    public List<CompName> SourceComponents = new();

    /// <summary>
    /// Пути к файлам или префиксы каталогов с завершающим слешем.
    /// </summary>
    [DataField]
    public List<string> Paths = new();

    /// <summary>
    /// Все файлы коллекций учитываются по точному пути.
    /// </summary>
    [DataField]
    public List<ProtoId<SoundCollectionPrototype>> Collections = new();
}

public enum SoundCategory : byte
{
    Ignore,
    Footsteps,
    Combat,
    Voice,
    Announcements,
    Effects,
}
