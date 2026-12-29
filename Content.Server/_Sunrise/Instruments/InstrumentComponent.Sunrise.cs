// ReSharper disable once CheckNamespace
namespace Content.Server.Instruments;

public sealed partial class InstrumentComponent
{
    // Состояние проверок существует только во время воспроизведения.
    internal MidiPlaybackState? MidiPlayback;

    /// <summary>Инструмент должен находиться у исполнителя.</summary>
    [DataField]
    public bool Handheld;
}
