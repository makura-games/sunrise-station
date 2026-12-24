namespace Content.Shared._Sunrise.DmArena;

/// <summary>
/// Точка появления бойцов.
/// </summary>
[RegisterComponent]
public sealed partial class DmArenaSpawnPointComponent : Component
{
    // Метка точки появления; ищется в DmArenaSystem.Loadout
}
