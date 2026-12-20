using Content.Shared._Sunrise.AreaEffects;
using Content.Shared.EntityEffects;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.AreaEffects;

/// <summary>Правила выбора целей, набор эффектов и расписание импульсов источника.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class AreaEffectComponent : Component
{
    [IncludeDataField]
    public AreaEffectTargeting Targeting = new();

    [DataField(required: true)]
    public EntityEffect[] Effects = [];

    [DataField]
    public bool Enabled = true;

    [DataField]
    public bool Automatic = true;

    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(2);

    [DataField]
    public TimeSpan InitialDelay;

    [DataField]
    public bool RequireAnchored;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextPulse;

    public bool Pulsing;
    public readonly HashSet<EntityUid> Targets = new();
}
