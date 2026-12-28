namespace Content.Server._Sunrise.Weapons.PointDefense;

/// <summary>Настраивает выбор и перехват целей автоматической обороной.</summary>
[RegisterComponent, Access(typeof(SunrisePointDefenseSystem))]
public sealed partial class SunrisePointDefenseComponent : Component
{
    /// <summary>Перехватывать цель сразу при выстреле, не ожидая попадания снаряда.</summary>
    [DataField]
    public bool InterceptOnShot = true;

    /// <summary>Ключ цели в доске состояний NPC.</summary>
    [DataField]
    public string TargetKey = "Target";
}
