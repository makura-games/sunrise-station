namespace Content.Server._Sunrise.Combat.MartialArts.Components;

/// <summary>Связывает воображаемый станнер с создавшим его мимом.</summary>
[RegisterComponent]
public sealed partial class SunriseMimeStunnerComponent : Component
{
    public EntityUid? Summoner;
}
