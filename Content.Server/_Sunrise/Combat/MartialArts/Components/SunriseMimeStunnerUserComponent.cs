namespace Content.Server._Sunrise.Combat.MartialArts.Components;

/// <summary>Состояние способности сохраняется при временной потере стиля.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class SunriseMimeStunnerUserComponent : Component
{
    public EntityUid? Action;
    public EntityUid? Weapon;
    [AutoPausedField] public TimeSpan ReadyAt;
}
