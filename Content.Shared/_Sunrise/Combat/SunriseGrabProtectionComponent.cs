namespace Content.Shared._Sunrise.Combat;

[RegisterComponent]
public sealed partial class SunriseGrabProtectionComponent : Component
{
    /// <summary>Блокирует захват владельца или того, кто держит предмет.</summary>
    [DataField]
    public bool PreventsGrab = true;

    /// <summary>Количество удерживаемого оружия ближнего боя для защиты владельца.</summary>
    [DataField]
    public int MeleeWeaponsRequired;

    /// <summary>Защищает ли владельца удерживаемое двуручное оружие ближнего боя.</summary>
    [DataField]
    public bool PreventsGrabWhenWielded;

    /// <summary>Учитывается ли предмет как оружие ближнего боя для защиты владельца.</summary>
    [DataField]
    public bool CountsAsMeleeWeapon = true;
}

/// <summary>Сообщает о смене предметов в руках для обновления защиты от граба.</summary>
public sealed class SunriseGrabDefenseHandChangedEvent : EntityEventArgs
{
}

/// <summary>Проверяет, может ли атакующий обойти защиту цели от захвата.</summary>
[ByRefEvent]
public record struct SunriseGrabProtectionBypassEvent(EntityUid User, EntityUid Target)
{
    /// <summary>Разрешает ли другая система обойти защиту цели.</summary>
    public bool CanBypass;
}
