using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Salvage.Fulton;

/// <summary>
/// Фултон для раненых: поднимает только тех, кто сам уже не уйдёт.
/// </summary>
[RegisterComponent, NetworkedComponent, Access(typeof(MedevacFultonSystem))]
public sealed partial class MedevacFultonComponent : Component;
