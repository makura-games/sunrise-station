using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.WorldConversion;

/// <summary>
/// Профиль, радиус, режим обращения окружения и расписание импульсов источника.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WorldConversionPulseComponent : Component
{
    [DataField]
    public bool Enabled;

    /// <summary>Запускать импульсы автоматически при достижении NextPulse.</summary>
    [DataField]
    public bool Automatic = true;

    [DataField(required: true)]
    public ProtoId<WorldConversionMapPrototype> ConversionMap;

    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(2);

    /// <summary>Радиус в тайлах: не более восьми для отдельных полов или 32 для всей области.</summary>
    [DataField]
    public float Radius = 5;

    [DataField]
    public bool RequireAnchored = true;

    /// <summary>Обращать полы и сущности всей области; при false обращаются только отдельные полы.</summary>
    [DataField]
    public bool ConvertArea;

    /// <summary>От одного до восьми успешных обращений пола за импульс; не используется в режиме области.</summary>
    [DataField]
    public int FloorConversions = 1;

    [DataField]
    public bool PlayEffect = true;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextPulse;
}
