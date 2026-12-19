using System.Numerics;
using Content.Shared._Sunrise.AreaEffects;
using Content.Shared._Sunrise.WorldConversion;
using Content.Shared.EntityEffects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>Движение Ратвара, расписание импульсов и настроенные правила воздействия на окружение.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class RatvarJusticiarComponent : Component
{
    /// <summary>Минимальный уровень сингулярности, способной поглотить Ратвара.</summary>
    [DataField]
    public int ConsumptionLevel = 6;

    /// <summary>Настроенные реплики Ратвара; соседние реплики не повторяются, если вариантов несколько.</summary>
    [DataField]
    public List<LocId> SpeechLines = new()
    {
        "clockwork-ratvar-speech-1",
        "clockwork-ratvar-speech-2",
        "clockwork-ratvar-speech-3",
        "clockwork-ratvar-speech-4",
        "clockwork-ratvar-speech-5",
        "clockwork-ratvar-speech-6",
    };

    [DataField] public TimeSpan FirstSpeechDelay = TimeSpan.FromSeconds(30);
    [DataField] public TimeSpan SpeechMinInterval = TimeSpan.FromSeconds(15);
    [DataField] public TimeSpan SpeechMaxInterval = TimeSpan.FromSeconds(30);
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? NextSpeechTime;
    [DataField] public int LastSpeechIndex = -1;
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? AwakeningAnnouncementTime;
    public bool AwakeningRequiresRule;

    [DataField] public bool Enabled = true;
    public EntityUid? NavigationGrid;
    public Vector2 NavigationCenter;
    public RatvarNavigationState NavigationState;
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextNavigationSearch;

    /// <summary>Интервал повторного поиска опорного грида.</summary>
    [DataField]
    public TimeSpan NavigationSearchInterval = TimeSpan.FromSeconds(3);

    [DataField] public float CenterArrivalRadius = 3;
    [DataField] public float WanderRadius = 35;
    [DataField] public float ReturnArrivalRadius = 5;
    [DataField] public float DirectionIntervalMinMultiplier = 0.85f;
    [DataField] public float DirectionIntervalMaxMultiplier = 1.3f;
    [DataField] public float DirectionBlendRate = 0.9f;
    [DataField] public float MaxRandomTurn = 1.13f;
    [DataField] public float MoveSpeed = 0.42f;
    [DataField] public TimeSpan DirectionChangeInterval = TimeSpan.FromSeconds(7);
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextDirectionChange;
    [DataField] public Vector2 CurrentDirection = Vector2.UnitX;
    [DataField] public Vector2 DesiredDirection = Vector2.UnitX;

    [DataField] public TimeSpan ConversionInterval = TimeSpan.FromSeconds(1.5);
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextConversion;
    [DataField] public float ConversionRadius = 8;
    [DataField] public ProtoId<WorldConversionMapPrototype> ConversionMap = "ClockworkWorldConversion";

    [DataField] public AreaEffectTargeting MesmerizeTargets = new() { Radius = 8, IncludeSource = false };
    [DataField] public EntityEffect[] MesmerizeEffects = [];
    [DataField] public TimeSpan MesmerizeInterval = TimeSpan.FromSeconds(3);
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextMesmerize;

    [DataField] public AreaEffectTargeting ConsumeTargets = new() { Radius = 5, IncludeSource = false };
    [DataField] public EntityEffect[] ConsumeEffects = [];
    [DataField] public TimeSpan ConsumeInterval = TimeSpan.FromSeconds(1);
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextConsume;
}

public enum RatvarNavigationState : byte
{
    ApproachingCenter,
    Wandering,
    Returning,
}
