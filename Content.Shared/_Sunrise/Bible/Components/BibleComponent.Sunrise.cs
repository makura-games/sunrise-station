using Content.Shared.Damage;

namespace Content.Shared.Bible.Components;

public sealed partial class BibleComponent
{
    /// <summary>
    /// Урон нечестивому пользователю при использовании Библии.
    /// </summary>
    [DataField(required: true)]
    public DamageSpecifier DamageOnUnholyUse = default!;

    /// <summary>
    /// Дополнительный урон нечестивой цели.
    /// </summary>
    [DataField(required: true)]
    public DamageSpecifier DamageUnholy = default!;

    /// <summary>
    /// Длительность DoAfter молитвы священника для деконвертации.
    /// </summary>
    [DataField]
    public TimeSpan PrayerDuration = TimeSpan.FromSeconds(15);
}
