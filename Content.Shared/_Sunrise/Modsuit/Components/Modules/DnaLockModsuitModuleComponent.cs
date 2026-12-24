using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Модуль, который разрешает управлять костюмом только запомненному носителю ДНК.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(DnaLockModsuitModuleSystem))]
public sealed partial class DnaLockModsuitModuleComponent : Component
{
    /// <summary>
    /// Запомненная ДНК. Пока её нет, замок открыт для всех.
    /// </summary>
    [DataField, AutoNetworkedField]
    public string? Dna;

    /// <summary>
    /// Запомнит ли замок первого, кто наденет костюм. Сбрасывается после первой записи.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool BindOnWear;

    /// <summary>
    /// Устойчив ли замок к ЭМИ и криптографическому секвенсору.
    /// </summary>
    [DataField]
    public bool Reinforced;

    /// <summary>
    /// Звук записи и стирания ДНК.
    /// </summary>
    [DataField]
    public SoundSpecifier? Sound = new SoundPathSpecifier("/Audio/Machines/high_tech_confirm.ogg", AudioParams.Default.WithVolume(-4f));
}
