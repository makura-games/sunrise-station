using Robust.Shared.Containers;

namespace Content.Server._Sunrise.BodyVault;

/// <summary>
/// Хранилище тел: прячет в себе раненых и мёртвых и отдаёт их такими же, когда погибает.
/// </summary>
[RegisterComponent, Access(typeof(BodyVaultSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class BodyVaultComponent : Component
{
    public const string ContainerId = "body_vault";

    /// <summary>
    /// Сколько тел помещается внутри. Пусто - сколько угодно.
    /// </summary>
    [DataField]
    public int? Capacity;

    /// <summary>
    /// Тела, которые сейчас внутри.
    /// </summary>
    [ViewVariables]
    public Container Bodies = default!;
}
