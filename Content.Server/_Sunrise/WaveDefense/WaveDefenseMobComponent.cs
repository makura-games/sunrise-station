namespace Content.Server._Sunrise.WaveDefense;

/// <summary>
/// Моб из волны. Помнит цель, чтобы урон по нему зачёлся её защитникам.
/// </summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WaveDefenseSystem))]
public sealed partial class WaveDefenseMobComponent : Component
{
    [ViewVariables]
    public EntityUid Target;
}
