namespace Content.Server._Sunrise.BodyVault;

/// <summary>
/// Тело из <see cref="BodyVaultComponent"/> или его орган. Время для них стоит, даже если карту сняли с паузы.
/// </summary>
[RegisterComponent, UnsavedComponent, Access(typeof(BodyVaultSystem))]
public sealed partial class StoredBodyComponent : Component;
