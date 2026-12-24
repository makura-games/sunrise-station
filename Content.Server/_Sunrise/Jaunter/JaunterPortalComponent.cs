namespace Content.Server._Sunrise.Jaunter;

/// <summary>
/// Портал прыжкового маяка: проводит вместе с человеком того, кого он тащит, и не пропускает мобов без игрока.
/// </summary>
[RegisterComponent, Access(typeof(JaunterSystem))]
public sealed partial class JaunterPortalComponent : Component;
