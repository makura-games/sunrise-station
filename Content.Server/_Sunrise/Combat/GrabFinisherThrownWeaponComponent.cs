using System.Numerics;
using Robust.Shared.Audio;
using Robust.Shared.GameObjects;

namespace Content.Server._Sunrise.Combat;

[RegisterComponent]
public sealed partial class GrabFinisherThrownWeaponComponent : Component
{
    public EntityUid Target;

    /// <summary>Исходные настройки втыкания. Если компонент добавлен приёмом, сохранять нечего.</summary>
    public (SoundSpecifier? Sound, Vector2 Offset)? OriginalEmbedding;
}
