using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Модуль отключается и уходит на перезарядку, когда владелец дерётся, стреляет или получает удар.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(InterruptModsuitModuleSystem))]
public sealed partial class InterruptModsuitModuleComponent : Component;
