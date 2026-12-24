using Robust.Shared.Audio;

namespace Content.Server._Sunrise.BodyVault;

/// <summary>
/// Моб, который поглощает лежащих без сознания и мёртвых. Тела хранит <see cref="BodyVaultComponent"/>.
/// </summary>
[RegisterComponent, Access(typeof(BodySwallowSystem))]
public sealed partial class BodySwallowerComponent : Component
{
    /// <summary>
    /// Сколько длится поглощение. За это время тело можно оттащить, а моба - ранить.
    /// </summary>
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(4);

    /// <summary>
    /// Звук, с которым тело исчезает.
    /// </summary>
    [DataField]
    public SoundSpecifier? Sound;
}
