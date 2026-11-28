using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Doors;

/// <summary>
/// Запрещает удалённое управление дверью через радиальное меню станционного ИИ.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class StationAiRemoteAccessBlockedComponent : Component;
