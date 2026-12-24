using Content.Server._Sunrise.Modsuit.Systems;

namespace Content.Server._Sunrise.Modsuit.Components;

/// <summary>
/// Разовый модуль, который сам срабатывает, когда владельца костюма бьют.
/// </summary>
[RegisterComponent]
[Access(typeof(ReactiveModsuitModuleSystem))]
public sealed partial class ReactiveModsuitModuleComponent : Component;
