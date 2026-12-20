using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Audio;

/// <summary>
/// Правила клиентского микшера. Файл из коллекции имеет приоритет над префиксом пути.
/// </summary>
[Prototype]
public sealed partial class SoundCategoryPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public SoundCategory Category;

    [DataField]
    public List<string> Paths = new();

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
