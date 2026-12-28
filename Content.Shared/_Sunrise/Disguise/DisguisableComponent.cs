using Content.Shared.Tools.Components;
using Robust.Shared.Audio;
using Robust.Shared.Utility;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Disguise;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class DisguisableComponent : Component
{
    /// <summary>Звук раскрытия маскировки.</summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier SparkSound = new SoundCollectionSpecifier("sparks");

    /// <summary>Видимые слои маскировки для прототипов, которым недостаточно одной иконки.</summary>
    [DataField]
    public Dictionary<EntProtoId, List<PrototypeLayerData>> DisguiseLayers = new();

    /// <summary>Явные иконки исключений для прототипов маскировки.</summary>
    [DataField, AutoNetworkedField]
    public Dictionary<EntProtoId, SpriteSpecifier> DisguiseIcons = new();

    /// <summary>
    /// Прототипы, доступные для маскировки.
    /// </summary>
    [DataField(required: true)]
    public List<EntProtoId> DisguisePrototypes = new();

    /// <summary>
    /// Прототип активной маскировки.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId? ActiveDisguise;

    /// <summary>
    /// Исходное имя сущности до маскировки.
    /// </summary>
    [DataField]
    public string? OriginalName;

    /// <summary>
    /// Исходное описание сущности до маскировки.
    /// </summary>
    [DataField]
    public string? OriginalDescription;

    /// <summary>
    /// Состояние крепления до первой маскировки текущего цикла.
    /// </summary>
    [DataField]
    public bool? OriginalStrapEnabled;

    /// <summary>
    /// Сохранённая копия компонента инструмента на время маскировки.
    /// </summary>
    public ToolComponent? OriginalTool;

    /// <summary>
    /// Раскрывать ли маскировку при получении урона.
    /// </summary>
    [DataField]
    public bool RevealOnDamage = true;

    /// <summary>
    /// Раскрывать ли маскировку при откреплении.
    /// </summary>
    [DataField]
    public bool RevealOnUnanchor = true;

    /// <summary>
    /// Раскрывать ли маскировку при взаимодействии другим предметом.
    /// </summary>
    [DataField]
    public bool RevealOnInteractUsing = true;
}

[Serializable, NetSerializable]
public enum DisguiseVisuals : byte
{
    Disguised,
    PrototypeId
}
