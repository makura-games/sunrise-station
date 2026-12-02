using Content.Shared.Actions;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Hands;

/// <summary>
/// Переключает заданное ручное заклинание через общее действие.
/// </summary>
public sealed partial class ToggleHandSpellActionEvent : InstantActionEvent
{
    [DataField(required: true)]
    public EntProtoId Prototype;

    [DataField]
    public bool DropHeldItem;

    [DataField]
    public LocId? NoFreeHandPopup;
}
