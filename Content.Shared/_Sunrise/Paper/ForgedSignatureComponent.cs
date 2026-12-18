using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Paper;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class ForgedSignatureComponent : Component
{
    /// <summary>
    /// Введённая фальшивая подпись. Если пусто — используется настоящее имя персонажа.
    /// </summary>
    [DataField, AutoNetworkedField]
    public string ForgedName = string.Empty;

    /// <summary>
    /// Максимальная длина фальшивой подписи.
    /// </summary>
    [DataField]
    public int MaxLength = 64;
}

[Serializable, NetSerializable]
public enum ForgedSignatureUiKey : byte
{
    Key
}

[Serializable, NetSerializable]
public sealed class ForgedSignatureChangedMessage : BoundUserInterfaceMessage
{
    public string Signature { get; }

    public ForgedSignatureChangedMessage(string signature)
    {
        Signature = signature;
    }
}
