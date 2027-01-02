using Content.Shared.Whitelist;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Throwing.Components;

/// <summary>
/// Правила перехвата брошенного предмета: список получателей, защита от попадания и обратная связь при ловле.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class AllyThrownCatchComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public EntityWhitelist Whitelist = new();

    [DataField, AutoNetworkedField]
    public bool ExcludeThrower = true;

    [DataField, AutoNetworkedField]
    public bool PreventDamage = true;

    [DataField, AutoNetworkedField]
    public bool PreventEmbedding = true;

    [DataField, AutoNetworkedField]
    public bool CheckActionBlocker = true;

    /// <summary>Останавливает бросок перед попыткой ловли, в том числе при занятых руках.</summary>
    [DataField, AutoNetworkedField]
    public bool StopBeforeCatch;

    [DataField]
    public SoundSpecifier? CatchSound;

    [DataField]
    public SoundSpecifier? FailedCatchSound;

    [DataField]
    public LocId? CatchPopup;

    [DataField]
    public LocId? FailedCatchPopup;
}
