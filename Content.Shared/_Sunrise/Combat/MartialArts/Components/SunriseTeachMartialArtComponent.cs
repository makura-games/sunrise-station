using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Robust.Shared.Audio;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Combat.MartialArts.Components;

public enum MartialUpgradePolicy : byte { Reject, UpgradeRestricted }
public enum MartialProgressScope : byte { ReaderAndBook, Book, Reader }

[RegisterComponent]
public sealed partial class SunriseTeachMartialArtComponent : Component
{
    [DataField(required: true)] public ProtoId<MartialArtPrototype> Style;
    [DataField] public int Uses = 1;
    [DataField] public int LearningSteps = 1;
    [DataField] public int StepDelayMin;
    [DataField] public int StepDelayMax;
    [DataField] public float DoAfter = 2f;
    [DataField] public bool InterruptOnMove = true;
    [DataField] public bool InterruptOnDamage = true;
    [DataField] public bool ConsumeOnSuccess = true;
    [DataField] public EntProtoId? Remains;
    [DataField] public SoundSpecifier? SuccessSound;
    [DataField] public LocId? Popup = "sunrise-martial-learned";
    [DataField] public MartialProgressScope ProgressScope = MartialProgressScope.ReaderAndBook;
    [DataField] public string? ProgressGroup;
    [DataField] public MartialLearnCondition[] Conditions = [];
    [DataField] public bool Restricted;
    [DataField] public MartialUpgradePolicy UpgradePolicy = MartialUpgradePolicy.UpgradeRestricted;

    public MartialProgress SharedProgress;
    public readonly Dictionary<EntityUid, MartialProgress> Readers = [];
}

public readonly record struct MartialProgress(int Steps, TimeSpan ReadyAt);
