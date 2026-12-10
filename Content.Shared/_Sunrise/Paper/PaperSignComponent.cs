using Robust.Shared.GameStates;
using Robust.Shared.Maths;
using Robust.Shared.Utility;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Paper;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class PaperSignComponent : Component
{
    /// <summary>
    /// Имена персонажей, уже подписавших этот лист.
    /// </summary>
    [DataField, AutoNetworkedField]
    public HashSet<string> SignedBy = new();

    /// <summary>
    /// Иконка пункта «Подписать» в контекстном меню.
    /// </summary>
    [DataField]
    public SpriteSpecifier SignIcon = new SpriteSpecifier.Texture(new("/Textures/_Sunrise/Objects/Misc/Paper/pencil.png"));

    /// <summary>
    /// Цвет текста и рамки подписи в UI-окне документа.
    /// </summary>
    [DataField]
    public Color SignColor = Color.FromHex("#1A237E");
    [Serializable, NetSerializable]
    public sealed class PaperSaveRejectedMessage : BoundUserInterfaceMessage
    {
    }
}
