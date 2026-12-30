using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Shipyard.Events;

/// <summary>
/// Завершает разговор с диспетчером и удаляет эффект звонка, в том числе при отмене.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class ShipyardEmergencyCallDoAfterEvent : DoAfterEvent
{
    /// <summary>
    /// Консоль, владеющая продаваемым шаттлом.
    /// </summary>
    [DataField]
    public NetEntity Console;

    /// <summary>
    /// Шаттл, выбранный при начале звонка.
    /// </summary>
    [DataField]
    public NetEntity Shuttle;

    /// <summary>
    /// Смайлик, отображаемый на протяжении разговора.
    /// </summary>
    [DataField]
    public NetEntity Effect;

    private ShipyardEmergencyCallDoAfterEvent()
    {
    }

    /// <summary>
    /// Сохраняет выбранный шаттл, его консоль и эффект для обработки результата звонка.
    /// </summary>
    public ShipyardEmergencyCallDoAfterEvent(NetEntity console, NetEntity shuttle, NetEntity effect)
    {
        Console = console;
        Shuttle = shuttle;
        Effect = effect;
    }

    /// <inheritdoc />
    public override DoAfterEvent Clone() => new ShipyardEmergencyCallDoAfterEvent(Console, Shuttle, Effect);
}
