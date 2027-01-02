using Content.Shared.Whitelist;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.RadialSelector;

/// <summary>
/// Универсальное радиальное меню сущности, например ритуального кинжала, плиты или выбора заклинания.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RadialSelectorComponent : Component
{
    /// <summary>
    /// Статический список прототипов для выбора в радиальном меню.
    /// </summary>
    [DataField, AutoNetworkedField]
    public List<EntProtoId> Prototypes = new();

    /// <summary>
    /// Цвет фоновой подсветки всех кнопок радиального меню.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Color? ButtonModulate;

    /// <summary>
    /// Необязательный список допуска к открытию радиального меню.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityWhitelist? Whitelist;

    /// <summary>
    /// Текст глагола активации в контекстном меню, если задан.
    /// </summary>
    [DataField, AutoNetworkedField]
    public LocId? VerbText;

}

[Serializable, NetSerializable]
public enum RadialSelectorUiKey : byte
{
    Key,
}
