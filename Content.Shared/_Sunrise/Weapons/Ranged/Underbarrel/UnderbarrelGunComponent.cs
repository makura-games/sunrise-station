using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Weapons.Ranged.Underbarrel;

/// <summary>Хранит состояние встроенного дополнительного ствола.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class UnderbarrelGunComponent : Component
{
    /// <summary>Прототип внутреннего ствола, создаваемого в контейнере оружия.</summary>
    [DataField(required: true)]
    public EntProtoId LauncherPrototype;

    /// <summary>Выбран ли дополнительный ствол для стрельбы.</summary>
    [DataField, AutoNetworkedField]
    public bool Active;

    /// <summary>Открыта ли казённая часть для зарядки и извлечения.</summary>
    [DataField, AutoNetworkedField]
    public bool BreechOpen;

    /// <summary>Сущность встроенного ствола в контейнере оружия.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? LauncherEntity;

    /// <summary>Требуется ли двуручный хват для стрельбы.</summary>
    [DataField]
    public bool RequireWielded = true;

    /// <summary>Звук переключения режима и казённой части.</summary>
    [DataField]
    public SoundSpecifier? ToggleSound = new SoundPathSpecifier("/Audio/Weapons/Guns/Cock/revolver_cock.ogg");

}

/// <summary>Отмечает внутреннее оружие для проверки удержания винтовки.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class UnderbarrelLauncherComponent : Component;

[Serializable, NetSerializable]
public enum UnderbarrelGunVisuals : byte
{
    Active,
    BreechOpen,
}

[Serializable, NetSerializable]
public enum UnderbarrelGunVisualLayers : byte
{
    Launcher,
}

