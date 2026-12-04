using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.TimeDilation;

/// <summary>Летящий импульс с визуалом и серверным состоянием исходного выстрела.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class TimeDilatedHitscanComponent : Component
{
    [DataField, AutoNetworkedField]
    public SpriteSpecifier? Sprite;

    [DataField, AutoNetworkedField]
    public Color Color = Color.White;

    [DataField, AutoNetworkedField]
    public Vector2 Scale = Vector2.One;

    /// <summary>Текущий множитель времени импульса, включая пересечения полей.</summary>
    [AutoNetworkedField]
    public float TimeScale = 1f;

    internal EntityUid Payload;
    internal EntityUid Gun;
    internal EntityUid? Shooter;
    internal EntityUid? Target;
    internal Vector2 Direction;
    internal float TravelSpeed;

    /// <summary>Дальность, оставшаяся после уже пройденных участков луча и импульса.</summary>
    public float RemainingDistance { get; internal set; }
}
