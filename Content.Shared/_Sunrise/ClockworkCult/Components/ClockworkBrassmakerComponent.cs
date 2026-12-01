using Content.Shared.Materials;
using Content.Shared.Tag;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Плавильщик, собирающий незакреплённые стальные предметы и переплавляющий их в небесную латунь.
/// </summary>
[RegisterComponent]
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
    /// Предельный размер стопки латуни при пополнении в руке.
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
    /// Идентификатор материала латуни для выпуска стопок через <c>MaterialStorageSystem</c>.
    /// </summary>
    [DataField]
    public ProtoId<MaterialPrototype> BrassMaterialId = "Brass";

    /// <summary>
    /// Звук переплавки стали в латунь.
    /// </summary>
    [DataField]
    public SoundSpecifier? ProduceSound = new SoundPathSpecifier("/Audio/Machines/blender.ogg");
}
