using Robust.Shared.Audio.Components;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.TimeDilation;

/// <summary>Хранит скорость звука и накопленную задержку воспроизведения для новых слушателей.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class TimeDilatedAudioComponent : Component
{
    [AutoNetworkedField]
    public float Speed = 1f;

    [AutoNetworkedField]
    public TimeSpan Delay;

    [AutoNetworkedField, AutoPausedField]
    public TimeSpan ChangedAt;

    // Штатная перемотка задаёт новую точку отсчёта.
    internal TimeSpan LastAudioStart;
    internal TimeSpan? LastPauseTime;
    internal AudioState LastState;

    /// <summary>Возвращает отставание позиции звука от обычного хода времени.</summary>
    public TimeSpan GetDelay(TimeSpan now) =>
        Delay + (now > ChangedAt ? (now - ChangedAt) * (1f - Speed) : TimeSpan.Zero);
}
