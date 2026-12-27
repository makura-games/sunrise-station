namespace Content.Server._Sunrise.Weapons.PointDefense;

/// <summary>Удаляет выбранную цель при выстреле противометеоритной турели.</summary>
[RegisterComponent, Access(typeof(SunrisePointDefenseSystem))]
public sealed partial class SunrisePointDefenseComponent : Component
{
    /// <summary>Ключ цели в доске состояний NPC.</summary>
    [DataField]
    public string TargetKey = "Target";
}
