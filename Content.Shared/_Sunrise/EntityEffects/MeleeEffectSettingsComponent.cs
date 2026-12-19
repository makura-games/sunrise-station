using Content.Shared.Whitelist;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.EntityEffects;

/// <summary>Ограничивает цели EntityEffectMelee и условия срабатывания эффектов при ударе.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class MeleeEffectSettingsComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityWhitelist? TargetWhitelist;

    [DataField, AutoNetworkedField]
    public EntityWhitelist? TargetBlacklist;

    /// <summary>Максимальное число целей; ноль позволяет обработать все попадания.</summary>
    [DataField, AutoNetworkedField]
    public int MaxTargets;

    [DataField, AutoNetworkedField]
    public bool RequiresWielding;

    /// <summary>Подавляет предсказанное применение эффектов, если проверка допуска требует серверных компонентов.</summary>
    [DataField, AutoNetworkedField]
    public bool ServerOnly = true;
}

/// <summary>Требует двуручный хват для эффектов независимо от выбранной цепочки зачарования.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class MeleeEffectWieldingComponent : Component;
