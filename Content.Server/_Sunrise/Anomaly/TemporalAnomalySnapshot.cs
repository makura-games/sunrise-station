using System.Numerics;
using Content.Shared._Sunrise;
using Content.Shared._Sunrise.Humanoid;
using Content.Shared.Atmos;
using Content.Shared.Body;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Doors.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Materials;
using Content.Shared.Mobs;
using Content.Shared.Storage;
using Content.Shared.Store;
using Content.Shared._Sunrise.TTS;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Anomaly;

/// <summary>Первое состояние цели в пределах одного расширения и сжатия временной волны.</summary>
internal sealed class TemporalAnomalySnapshot
{
    public required EntityCoordinates Coordinates;
    public Angle LocalRotation;
    public bool Anchored;
    public EntityUid? BuckledTo;
    public bool CapturedInContainer;
    public bool RespawnEligible;
    public EntProtoId? Prototype;
    public string? EntityName;
    public string? EntityDescription;
    public MobState? MobState;
    public bool Damageable;
    public DamageSpecifier? Damage;
    public float? Temperature;
    public float? BloodLevel;
    public float? Bleeding;
    public float? Hunger;
    public float? Thirst;
    public bool? FlammableOnFire;
    public float? FlammableFireStacks;
    public int? StackCount;
    public float? BatteryCharge;
    public bool? CartridgeSpent;
    public bool? Welded;
    public bool? EntityStorageOpen;
    public bool? WiresPanelOpen;
    public bool[]? WireCutStates;
    public DoorState? DoorState;
    public bool? DoorBoltsDown;
    public GasMixture? GasTankAir;
    public bool? GasTankValveOpen;
    public float? GasTankReleasePressure;
    public Dictionary<ProtoId<MaterialPrototype>, int>? Materials;
    public List<(string Name, Solution Data)>? Solutions;
    public TemporalStoreSnapshot? Store;
    public TemporalBallisticSnapshot? Ballistic;
    public TemporalRevolverSnapshot? Revolver;
    public List<(string SlotName, EntityUid Item)>? InventorySlots;
    public List<(string HandId, EntityUid Item)>? HandItems;
    public List<(EntityUid Item, ItemStorageLocation Location)>? StorageItems;
    public List<(string SlotId, EntityUid Item)>? ItemSlots;
    public List<EntityUid>? EntityStorageItems;
    public List<EntityUid>? CuffItems;
    public TemporalBodySnapshot? Body;
    public Dictionary<EntProtoId, TemporalStatusSnapshot>? Statuses;
    public Dictionary<string, TemporalLegacyStatusSnapshot>? LegacyStatuses;
}

internal readonly record struct TemporalStatusSnapshot(
    TimeSpan Duration,
    TimeSpan Delay,
    Vector2? Movement = null,
    Vector2? Friction = null);

internal readonly record struct TemporalLegacyStatusSnapshot(TimeSpan Duration, bool Refresh, string? Component);

internal sealed class TemporalStoreSnapshot
{
    public required EntityUid StoreUid;
    public required Dictionary<ProtoId<CurrencyPrototype>, FixedPoint2> Balance;
    public required Dictionary<ProtoId<CurrencyPrototype>, FixedPoint2> BalanceSpent;
    public Dictionary<string, int>? ListingPurchases;
}

internal sealed class TemporalBallisticSnapshot
{
    public int UnspawnedCount;
    public bool? BoltClosed;
    public required List<(EntityUid Uid, EntProtoId? Prototype, bool Spent)> Entities;
}

internal sealed class TemporalRevolverSnapshot
{
    public int CurrentIndex;
    public required bool?[] Chambers;
    public required List<(EntityUid? Uid, EntProtoId? Prototype, bool Spent)> AmmoSlots;
}

internal sealed class TemporalBodySnapshot
{
    public EntityUid? MindId;
    public List<(EntityUid Uid, EntProtoId? Prototype, ProtoId<OrganCategoryPrototype>? Category)>? Organs;
    public List<TemporalImplantSnapshot>? Implants;
    public List<TemporalStoreSnapshot>? OwnedStores;
    public TemporalHumanoidSnapshot? Humanoid;
}

internal readonly record struct TemporalImplantSnapshot(
    EntityUid Uid,
    EntProtoId Prototype,
    TemporalStoreSnapshot? Store);

internal sealed class TemporalHumanoidSnapshot
{
    public ProtoId<SpeciesPrototype> Species;
    public Sex Sex;
    public Gender Gender;
    public int Age;
    public ProtoId<EmoteSoundsPrototype> Voice;
    public ProtoId<TTSVoicePrototype>? TtsVoice;
    public ProtoId<BodyTypePrototype>? BodyType;
    public float Width;
    public float Height;
    public HashSet<HumanoidVisualLayers>? PermanentlyHiddenLayers;
    public Dictionary<HumanoidVisualLayers, CustomBaseLayerInfo>? CustomBaseLayers;
    public Dictionary<ProtoId<OrganCategoryPrototype>, OrganProfileData>? OrganProfiles;
    public Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>? OrganMarkings;
}
