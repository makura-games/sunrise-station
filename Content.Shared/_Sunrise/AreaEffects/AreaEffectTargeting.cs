using Content.Shared.EntityConditions;
using Content.Shared.Whitelist;

namespace Content.Shared._Sunrise.AreaEffects;

public enum AreaEffectLineOfSightMode : byte
{
    Interaction,
    Examine,
}

public enum AreaEffectShape : byte
{
    Circle,
    GridSquare,
}

/// <summary>Радиус, списки допуска, условия и проверка видимости для выбора целей в области.</summary>
[DataDefinition]
public sealed partial class AreaEffectTargeting
{
    [DataField]
    public float Radius = 5;

    [DataField]
    public AreaEffectShape Shape;

    /// <summary>Отступ внутрь границы квадрата, исключающий простое касание соседнего тайла.</summary>
    [DataField]
    public float BoundaryInset = 0.02f;

    [DataField]
    public EntityWhitelist? Whitelist;

    [DataField]
    public EntityWhitelist? Blacklist;

    [DataField]
    public EntityCondition[]? Conditions;

    [DataField]
    public bool IncludeSource = true;

    [DataField]
    public bool RequireLineOfSight;

    /// <summary>Проверять препятствия взаимодействия либо визуальные перекрытия поля зрения.</summary>
    [DataField]
    public AreaEffectLineOfSightMode LineOfSightMode;
}
