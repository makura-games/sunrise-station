using System.Numerics;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Xenobiology;

/// <summary>
/// This component describes the current state of the slime.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SlimeComponent : Component
{
    /// <summary>
    /// Задержка перед делением после убийства добычи.
    /// </summary>
    public static readonly TimeSpan SplitDelay = TimeSpan.FromSeconds(90);

    /// <summary>
    /// The amount of damage dealt to the target entity wheb the slime eats.
    /// </summary>
    [DataField("damageOnEat", required: true), AutoNetworkedField]
    public DamageSpecifier DamageOnEat;
    
    /// <summary>
    /// The amount of nutrition the slime gains on each eat.
    /// </summary>
    [DataField("nutritionOnHit", required: true), AutoNetworkedField]
    public FixedPoint2 NutritionOnHit;
    
    /// <summary>
    /// What this slime splits into if not mutating.
    /// </summary>
    [DataField("splitInto", required: true), AutoNetworkedField]
    public EntProtoId SplitInto;

    [DataField("canSplit"), AutoNetworkedField]
    public bool CanSplit = true;
    
    /// <summary>
    /// The extract this slime provides when processed in the Slime Processor.
    /// </summary>
    [DataField("extract", required: true), AutoNetworkedField]
    public EntProtoId Extract;

    /// <summary>
    /// Базовый шанс мутации до применения стабилизатора или дестабилизатора.
    /// </summary>
    [DataField("mutationChance", required: true), AutoNetworkedField]
    public FixedPoint2 MutationChance;

    /// <summary>
    /// Тир слайма для анализатора.
    /// </summary>
    [DataField]
    public int Tier;

    /// <summary>
    /// Цвет слайма для анализатора.
    /// </summary>
    [DataField]
    public Color Color = Color.White;

    /// <summary>
    /// Итоговый шанс мутации с учётом модификатора реагентов.
    /// </summary>
    public FixedPoint2 ActualMutationChance => FixedPoint2.Clamp(
        MutationChance + SlimeMutationChanceModifier,
        FixedPoint2.Zero,
        FixedPoint2.New(1));

    /// <summary>
    /// Переопределённое количество потомков при делении слайма.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public int? SplitAmountOverride;
    
    /// <summary>
    /// If mutating, the list of possible slimes to become.
    /// If blank, will not mutate at all.
    /// </summary>
    [DataField("splitIntoMutation"), AutoNetworkedField]
    public List<EntProtoId> SplitIntoMutation = new();

    /// <summary>
    /// What to turn into if mutation chance hits 100%
    /// If blank, will use normal mutation functionality
    /// </summary>
    [DataField("mutationOnMaxSplit"), AutoNetworkedField]
    public EntProtoId? MutationOnMaxSplit = null;

    /// <summary>
    /// The amount of slime steroid potions that have been applied to this slime.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public int SlimeSteroidAmount = 0;

    /// <summary>
    /// Доля дозы стероида, накопленная до следующей целой единицы выхода экстракта.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public FixedPoint2 SlimeSteroidDoseRemainder = FixedPoint2.Zero;

    /// <summary>
    /// Суммарное изменение шанса мутации от стабилизатора и дестабилизатора.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public FixedPoint2 SlimeMutationChanceModifier = FixedPoint2.Zero;

    [DataField, AutoNetworkedField]
    public float CurrentNutrition;

    [DataField]
    public float MaxNutrition = 100f;

    /// <summary>
    /// Время, когда слайм сможет разделиться после убийства добычи.
    /// </summary>
    [AutoNetworkedField]
    public TimeSpan? SplitReadyAt;
}

/// <summary>
/// Состояние слайма, который пытается зацепиться за цель и кормиться.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class SlimeFeedingComponent : Component
{
    public const float AttachSeconds = 5f;
    public const float DamageTickSeconds = 0.25f;
    public const int DamageTicksPerBite = 4;
    public static readonly Vector2 AttachmentOffset = Vector2.Zero;

    [AutoNetworkedField]
    public EntityUid Target;

    [AutoPausedField]
    public TimeSpan NextBite;

    public bool Attached;
    public int DamageTicks;
}

/// <summary>
/// Цель, за которую уже зацепился или цепляется слайм.
/// </summary>
[RegisterComponent]
public sealed partial class SlimeFedOnComponent : Component
{
    public EntityUid Slime;
}
