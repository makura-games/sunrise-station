namespace Content.Server._Sunrise.Weapons.PointDefense;

/// <summary>Останавливает автоматическое наведение турели без внешнего питания.</summary>
[RegisterComponent, Access(typeof(SunrisePoweredTurretSystem))]
public sealed partial class SunrisePoweredTurretComponent : Component
{
    /// <summary>Автоматика приостановлена системой питания и должна возобновиться при подключении сети.</summary>
    public bool Suspended;
}
