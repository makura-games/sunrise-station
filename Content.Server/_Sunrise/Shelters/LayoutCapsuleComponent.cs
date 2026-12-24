using Content.Server._Sunrise.TileLayouts;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Shelters;

/// <summary>
/// Капсула, которая раскрывается в постройку вокруг того, кто держит её в руке.
/// </summary>
[RegisterComponent, Access(typeof(LayoutCapsuleSystem))]
public sealed partial class LayoutCapsuleComponent : Component
{
    /// <summary>
    /// Что ставит капсула. Центральная клетка должна быть проходимой: на ней стоит владелец.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<TileLayoutPrototype> Layout;

    /// <summary>
    /// Сколько капсула готовится раскрыться.
    /// </summary>
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(4);

    /// <summary>
    /// Чем отмечены на время подготовки клетки, где встанут стены и мебель.
    /// </summary>
    [DataField]
    public EntProtoId WarningEffect = "EffectRCDConstruct4";

    /// <summary>
    /// Звук начала подготовки.
    /// </summary>
    [DataField]
    public SoundSpecifier StartSound = new SoundPathSpecifier("/Audio/Machines/vessel_warning.ogg");

    /// <summary>
    /// Звук раскрытия.
    /// </summary>
    [DataField]
    public SoundSpecifier DeploySound = new SoundPathSpecifier("/Audio/Effects/metal_slam1.ogg");

    /// <summary>
    /// Тайл, вокруг которого капсула раскроется.
    /// </summary>
    [ViewVariables]
    public Vector2i Centre;

    /// <summary>
    /// Отметки текущей подготовки.
    /// </summary>
    [ViewVariables]
    public List<EntityUid> Warnings = new();
}
