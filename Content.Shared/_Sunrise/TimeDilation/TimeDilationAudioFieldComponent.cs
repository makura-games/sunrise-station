using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.TimeDilation;

/// <summary>Передаёт клиенту параметры поля для локальных и предсказанных звуков.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TimeDilationAudioFieldComponent : Component
{
    [AutoNetworkedField]
    public float Radius;

    [AutoNetworkedField]
    public float Speed = 1f;
}
