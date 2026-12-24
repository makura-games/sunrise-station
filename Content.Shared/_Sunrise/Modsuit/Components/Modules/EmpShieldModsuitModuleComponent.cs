using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Модуль, который экранирует костюм, его ядро и модули от ЭМИ. Экран пассивный и работает без питания.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(EmpShieldModsuitModuleSystem))]
public sealed partial class EmpShieldModsuitModuleComponent : Component;
