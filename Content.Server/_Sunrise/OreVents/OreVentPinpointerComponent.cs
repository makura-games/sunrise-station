using Content.Shared.Pinpointer;

namespace Content.Server._Sunrise.OreVents;

/// <summary>
/// Включённый <see cref="PinpointerComponent"/> с этим компонентом ведёт к ближайшей жиле, которую ещё не обследовали.
/// </summary>
[RegisterComponent, Access(typeof(OreVentPinpointerSystem))]
public sealed partial class OreVentPinpointerComponent : Component;
