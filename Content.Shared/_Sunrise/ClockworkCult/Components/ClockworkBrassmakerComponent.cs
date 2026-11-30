using Content.Shared.Materials;
using Content.Shared.Tag;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Плавильщик, собирающий незакреплённые стальные предметы и переплавляющий их в небесную латунь.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class ClockworkBrassmakerComponent : Component
{
    /// <summary>Радиус сбора незакреплённых предметов.</summary>
    [DataField]
    public float CollectRange = 0.5f;

    /// <summary>
    /// Накопленные единицы стали для переплавки в латунные листы.
    /// </summary>
    [DataField]
    public int StoredSteel;

    /// <summary>
    /// Число единиц стали на один лист латуни.
    /// </summary>
    [DataField]
    public int SteelPerBrass = 400;

    /// <summary>
    /// Предельное число непереплавленных предметов внутри плавильщика.
    /// </summary>
    [DataField]
    public int MaxCollectedItems = 30;

    /// <summary>
    /// Предельный размер стопки латуни за одну переплавку или при пополнении в руке.
    /// </summary>
    [DataField]
    public int MaxBrassStack = 30;

    /// <summary>
    /// Идентификатор материала, расходуемого при переплавке.
    /// </summary>
    [DataField]
    public ProtoId<MaterialPrototype> SteelMaterialId = "Steel";

    /// <summary>
    /// Тег латунных листов, которые нельзя собрать обратно в плавильщик.
    /// </summary>
    [DataField]
    public ProtoId<TagPrototype> BrassSheetTag = "SunriseClockworkBrassSheet";

    /// <summary>
    /// Идентификатор контейнера собранных стальных предметов до переплавки.
    /// </summary>
    [DataField]
    public string StorageContainerId = "brassmaker_storage";

    /// <summary>
    /// Прототип латунного листа, создаваемого из стали.
    /// </summary>
    [DataField]
    public EntProtoId BrassPrototype = "SheetBrass1";

    /// <summary>
    /// Задержка между переплавками в секундах.
    /// </summary>
    [DataField]
    public float Cooldown = 1f;

    /// <summary>
    /// Время следующей доступной переплавки.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUse;

    /// <summary>
    /// Звук переплавки стали в латунь.
    /// </summary>
    [DataField]
    public SoundSpecifier? ProduceSound = new SoundPathSpecifier("/Audio/Machines/blender.ogg");
}
