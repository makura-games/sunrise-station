using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Заводной марадёр с фронтальным щитом, порогом урона, ударом по выносливости при разоружении и выпадающей бронёй.
/// </summary>
[RegisterComponent]
public sealed partial class ClockworkMarauderComponent : Component
{
    /// <summary>Минимальный шанс отражения пули.</summary>
    [DataField]
    public float BallisticMinReflectChance = 0.10f;

    /// <summary>Масштаб штрафа шанса за урон пули.</summary>
    [DataField]
    public float BallisticDamageChanceDivisor = 100f;

    /// <summary>Разброс отражения в градусах.</summary>
    [DataField]
    public float ReflectScatter = 35f;

    /// <summary>
    /// Базовая вероятность фронтального отражения энергетических атак и hitscan (0..1).
    /// </summary>
    [DataField]
    public float EnergyReflectChance = 0.30f;

    /// <summary>
    /// Минимальный положительный урон для повреждения марадёра; меньшие попадания игнорируются.
    /// </summary>
    [DataField]
    public float ForceThreshold = 8f;

    /// <summary>
    /// Урон выносливости живым неправедникам при разоружении марадёром.
    /// </summary>
    [DataField]
    public float DisarmStaminaDamage = 25f;

    /// <summary>
    /// Сущность добычи при разрушении марадёра.
    /// </summary>
    [DataField]
    public EntProtoId FallenArmorPrototype = "SunriseFallenArmor";

    /// <summary>
    /// Звук отражения энергетического снаряда или снаряда с уроном выносливости.
    /// </summary>
    [DataField]
    public SoundSpecifier? EnergyReflectSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/searwall.ogg");

    /// <summary>
    /// Звук отражения баллистического снаряда.
    /// </summary>
    [DataField]
    public SoundSpecifier? BallisticReflectSound = new SoundCollectionSpecifier("armor_ricochet");

    /// <summary>
    /// Звук удара марадёра по выносливости при разоружении.
    /// </summary>
    [DataField]
    public SoundSpecifier? DisarmSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/clash.ogg");
}
