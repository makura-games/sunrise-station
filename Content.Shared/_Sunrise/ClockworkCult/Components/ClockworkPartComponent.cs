using Content.Shared.Damage;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Тип небесной детали, снимающей соответствующую печать с Сердца Ратвара.
/// </summary>
[Serializable, NetSerializable]
public enum ClockworkPartType : byte
{
    Dial,
    Upper,
    Lower
}

/// <summary>
/// Компонент потерянной детали Сердца Ратвара (циферблат, верхний или нижний механизм).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkPartComponent : Component
{
    /// <summary>
    /// Какую печать Сердца снимает данная деталь.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ClockworkPartType PartType = ClockworkPartType.Dial;

    /// <summary>
    /// Длительность установки детали в Сердце (по DM — 5 секунд).
    /// </summary>
    [DataField]
    public TimeSpan InstallDelay = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Ожоговый урон не-культисту при попытке взять или потянуть деталь.
    /// </summary>
    [DataField]
    public DamageSpecifier NonCultistBurnDamage = new()
    {
        DamageDict = { ["Heat"] = 35 }
    };
}
