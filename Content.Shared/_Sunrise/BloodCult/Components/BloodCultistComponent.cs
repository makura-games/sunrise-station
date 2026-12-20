using Content.Shared._Sunrise.Effects;
using System.Threading;
using Content.Shared.FixedPoint;
using Content.Shared.StatusIcon;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.BloodCult.Components;

/// <summary>
/// This is used for tagging a mob as a cultist.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class BloodCultistComponent : Component
{
    /// <summary>Радиус внешнего ЭМИ ритуала.</summary>
    [DataField]
    public float OuterEmpRange = 5f;

    /// <summary>Энергия внешнего ЭМИ ритуала.</summary>
    [DataField]
    public float OuterEmpEnergy = 10000f;

    /// <summary>Длительность внешнего ЭМИ.</summary>
    [DataField]
    public TimeSpan OuterEmpDuration = TimeSpan.FromSeconds(5);

    /// <summary>Радиус внутреннего ЭМИ ритуала.</summary>
    [DataField]
    public float InnerEmpRange = 2f;

    /// <summary>Энергия внутреннего ЭМИ ритуала.</summary>
    [DataField]
    public float InnerEmpEnergy = 100000f;

    /// <summary>Длительность внутреннего ЭМИ.</summary>
    [DataField]
    public TimeSpan InnerEmpDuration = TimeSpan.FromSeconds(10);

    /// <summary>Вид внешнего импульса.</summary>
    [DataField]
    public SunriseEmpVisualProfile OuterEmpVisual = new() { TrailWidth = 1.6f, Speed = 20f, Opacity = 0.78f };

    /// <summary>Вид внутреннего импульса.</summary>
    [DataField]
    public SunriseEmpVisualProfile InnerEmpVisual = new() { TrailWidth = 1.2f, Speed = 15f, Opacity = 0.90f };

    public static string SummonCultDaggerAction = "InstantActionSummonCultDagger";

    //public static string BloodRitesAction = "InstantActionBloodRites";

    public static string CultTwistedConstructionAction = "ActionCultTwistedConstruction";

    public static string CultTeleportAction = "ActionCultTeleport";

    public static string CultSummonCombatEquipmentAction = "ActionCultSummonCombatEquipment";

    public static string CultStunAction = "ActionCultStun";

    public static string EmpPulseAction = "InstantActionEmpPulse";

    public static string ShadowShacklesAction = "ActionShadowShackles";

    public static string BloodRitualAction = "InstantActionBloodRitual";

    public static string BloodMagicAction = "InstantActionBloodMagic";

    public static List<string> CultistActions = new()
    {
        SummonCultDaggerAction, CultTwistedConstructionAction, CultTeleportAction,
        CultSummonCombatEquipmentAction, CultStunAction, EmpPulseAction, ShadowShacklesAction,
        BloodRitualAction, // BloodRitesAction
    };

    [ViewVariables(VVAccess.ReadWrite), DataField("bloodCharges")]
    public FixedPoint2 BloodCharges = 0;

    [ViewVariables(VVAccess.ReadWrite), DataField("holyConvertChance")]
    public int HolyConvertChance = 33;

    [ViewVariables(VVAccess.ReadWrite), DataField("holyConvertTime")]
    public float HolyConvertTime = 60f;

    public EntityUid? BloodMagicEntity;

    public CancellationTokenSource? HolyConvertToken;

    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public ProtoId<FactionIconPrototype> StatusIcon { get; set; } = "BloodCultFaction";

    [DataField, AutoNetworkedField]
    public BloodCultType? CultType;
}
