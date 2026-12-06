using Content.Shared._Sunrise.Audio;

namespace Content.Client._Sunrise.Audio;

/// <summary>
/// Локальное событие сбора модификаторов слуха с текущей сущности игрока.
/// </summary>
[ByRefEvent]
public record struct GetListenerAudioModifiersEvent(TimeSpan CurTime)
{
    public AudioModifierSample World = AudioModifierSample.Identity;
    public AudioModifierSample Global = AudioModifierSample.Identity;

    /// <summary>
    /// Если true, клиентская система будет опрашивать событие каждый кадр.
    /// </summary>
    public bool RequiresPerFrameUpdate;

    /// <summary>
    /// Применяет сэмпл модификатора к указанным областям.
    /// </summary>
    public void Apply(AudioModifierSample sample, AudioModifierScope scope = AudioModifierScope.World)
    {
        if ((scope & AudioModifierScope.World) != 0)
            World = World.Combine(sample);

        if ((scope & AudioModifierScope.Global) != 0)
            Global = Global.Combine(sample);
    }

    /// <summary>
    /// Применяет множитель громкости и дополнительную окклюзию к указанным областям.
    /// </summary>
    public void Apply(float gain = 1f, float occlusion = 0f, AudioModifierScope scope = AudioModifierScope.World)
    {
        Apply(new AudioModifierSample(gain, occlusion), scope);
    }

    /// <summary>
    /// Умножает громкость для указанных областей.
    /// </summary>
    public void MultiplyGain(float gain, AudioModifierScope scope = AudioModifierScope.World)
    {
        Apply(new AudioModifierSample(gain, 0f), scope);
    }

    /// <summary>
    /// Добавляет окклюзию для указанных областей.
    /// </summary>
    public void AddOcclusion(float occlusion, AudioModifierScope scope = AudioModifierScope.World)
    {
        Apply(new AudioModifierSample(1f, occlusion), scope);
    }
}
