using Content.Server.GameTicking;
using Content.Server.Mind;
using Content.Server.Store.Systems;
using Content.Shared._Sunrise.StatsBoard;
using Content.Shared.Bed.Sleep;
using Content.Shared.Construction;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Systems;
using Content.Shared.Electrocution;
using Content.Shared.Fluids;
using Content.Shared.Ghost.Components;
using Content.Shared.Humanoid;
using Content.Shared.Interaction.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Slippery;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Tag;
using Robust.Shared.Localization;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.StatsBoard;

public sealed partial class StatsBoardSystem : EntitySystem
{
    [Dependency] private TagSystem _tagSystem = default!;
    [Dependency] private MindSystem _mindSystem = default!;
    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private ISharedPlayerManager _player = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private EntityQuery<HumanoidProfileComponent> _humanoidQuery = default!;
    [Dependency] private EntityQuery<CuffableComponent> _cuffableQuery = default!;
    [Dependency] private EntityQuery<SleepingComponent> _sleepingQuery = default!;

    private static readonly ProtoId<TagPrototype> HamsterTag = "Hamster";
    private static readonly ProtoId<TagPrototype> MouseTag = "Mouse";
    private static readonly EntProtoId<StatusEffectComponent> ClumsyClownStatusEffect = "StatusEffectClumsyClown";
    private static readonly EntProtoId BluntProto = "Blunt";
    private static readonly EntProtoId JointProto = "Joint";
    private static readonly EntProtoId CaptainIdCardProto = "CaptainIDCard";

    private const string TelecrystalCurrency = "Telecrystal";

    private (EntityUid? killer, EntityUid? victim, TimeSpan time) _firstMurder = (null, null, TimeSpan.Zero);
    private EntityUid? _hamsterKiller;
    private int _jointCreated;
    private (EntityUid? clown, TimeSpan? time) _clownCuffed = (null, null);
    private readonly Dictionary<EntityUid, StatisticEntry> _statisticEntries = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ActorComponent, DamageDealtEvent>(OnDamageDealt);
        SubscribeLocalEvent<ActorComponent, SlippedEvent>(OnSlippedEvent);
        SubscribeLocalEvent<ActorComponent, CreamedEvent>(OnCreamedEvent);
        SubscribeLocalEvent<ActorComponent, InteractionAttemptEvent>(OnInteractionAttempt);
        SubscribeLocalEvent<ActorComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<ActorComponent, DoorEmaggedEvent>(OnDoorEmagged);
        SubscribeLocalEvent<ActorComponent, ElectrocutedEvent>(OnElectrocuted);
        SubscribeLocalEvent<ActorComponent, SubtractCashEvent>(OnItemPurchasedEvent);
        SubscribeLocalEvent<ActorComponent, TargetHandcuffedEvent>(OnTargetHandcuffed);
        SubscribeLocalEvent<ActorComponent, ItemConstructionCreated>(OnCraftedEvent);
        SubscribeLocalEvent<ActorComponent, AbsorberPudleEvent>(OnAbsorbedPuddleEvent);
        SubscribeLocalEvent<ActorComponent, MindAddedMessage>(OnMindAdded);
    }

    private void OnMindAdded(EntityUid uid, ActorComponent comp, MindAddedMessage ev)
    {
        if (ev.Mind.Comp.UserId is not { } userId || HasComp<GhostComponent>(uid))
            return;

        _statisticEntries.TryAdd(uid, new StatisticEntry(MetaData(uid).EntityName, userId));
    }

    public void CleanEntries()
    {
        _firstMurder = (null, null, TimeSpan.Zero);
        _hamsterKiller = null;
        _jointCreated = 0;
        _clownCuffed = (null, null);
        _statisticEntries.Clear();
    }

    private void OnAbsorbedPuddleEvent(EntityUid uid, ActorComponent comp, ref AbsorberPudleEvent ev)
    {
        if (_statisticEntries.TryGetValue(uid, out var value))
            value.AbsorbedPuddleCount++;
    }

    private void OnCraftedEvent(EntityUid uid, ActorComponent comp, ref ItemConstructionCreated ev)
    {
        if (!_statisticEntries.ContainsKey(uid))
            return;

        var prototype = Prototype(ev.Item);
        if (prototype == null || (prototype.ID != BluntProto.Id && prototype.ID != JointProto.Id))
            return;

        _jointCreated++;
    }

    private void OnTargetHandcuffed(EntityUid uid, ActorComponent comp, ref TargetHandcuffedEvent ev)
    {
        if (!_statisticEntries.TryGetValue(uid, out var value))
            return;

        value.CuffedCount++;
        if (_clownCuffed.clown != null)
            return;
        if (!_statusEffects.HasStatusEffect(uid, ClumsyClownStatusEffect))
            return;
        _clownCuffed = (uid, GetRoundElapsed());
    }

    private void OnItemPurchasedEvent(EntityUid uid, ActorComponent comp, ref SubtractCashEvent ev)
    {
        if (ev.Currency is not TelecrystalCurrency)
            return;

        if (!_statisticEntries.TryGetValue(uid, out var value))
            return;

        value.SpentTk = (value.SpentTk ?? 0) + ev.Cost.Int();
    }

    private void OnElectrocuted(EntityUid uid, ActorComponent comp, ElectrocutedEvent ev)
    {
        if (_statisticEntries.TryGetValue(uid, out var value))
            value.ElectrocutedCount++;
    }

    private void OnDoorEmagged(EntityUid uid, ActorComponent comp, ref DoorEmaggedEvent ev)
    {
        if (_statisticEntries.TryGetValue(uid, out var value))
            value.DoorEmagedCount++;
    }

    private void OnInteractionAttempt(EntityUid uid, ActorComponent comp, ref InteractionAttemptEvent args)
    {
        if (!_statisticEntries.TryGetValue(uid, out var value) || value.IsInteractedCaptainCard)
            return;

        if (args.Target is not { } target || !HasComp<ItemComponent>(target))
            return;

        if (MetaData(target).EntityPrototype?.ID != CaptainIdCardProto.Id)
            return;

        value.IsInteractedCaptainCard = true;
    }

    private void OnCreamedEvent(EntityUid uid, ActorComponent comp, ref CreamedEvent ev)
    {
        if (_statisticEntries.TryGetValue(uid, out var value))
            value.CreamedCount++;
    }

    private void OnMobStateChanged(EntityUid uid, ActorComponent comp, MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        if (!_statisticEntries.TryGetValue(uid, out var value))
            return;

        value.DeadCount++;

        var isHumanoid = _humanoidQuery.HasComp(uid);

        if (_firstMurder.victim == null && isHumanoid)
            _firstMurder = (args.Origin, uid, GetRoundElapsed());

        if (args.Origin is not { } origin)
            return;

        if (_hamsterKiller == null && _tagSystem.HasTag(uid, HamsterTag))
            _hamsterKiller = origin;

        if (!_statisticEntries.TryGetValue(origin, out var originEntry))
            return;

        if (_tagSystem.HasTag(uid, MouseTag))
            originEntry.KilledMouseCount++;

        if (isHumanoid)
            originEntry.HumanoidKillCount++;
    }

    private void OnDamageDealt(EntityUid uid, ActorComponent comp, ref DamageDealtEvent ev)
    {
        _statisticEntries.TryGetValue(uid, out var victim);

        StatisticEntry? attacker = null;
        if (ev.Origin is { } origin)
            _statisticEntries.TryGetValue(origin, out attacker);

        if (victim == null && attacker == null)
            return;

        var total = ev.Damage.GetTotal().Int();

        if (victim != null)
            AddTakenDamage(victim, total);

        if (attacker != null)
            AddInflictedDamage(attacker, total);
    }

    private void OnSlippedEvent(EntityUid uid, ActorComponent comp, ref SlippedEvent ev)
    {
        if (_statisticEntries.TryGetValue(uid, out var value) && _humanoidQuery.HasComp(uid))
            value.SlippedCount++;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_statisticEntries.Count == 0)
            return;

        var delta = TimeSpan.FromSeconds(frameTime);
        var query = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (query.MoveNext(out var ent, out _, out var xform))
        {
            if (!_statisticEntries.TryGetValue(ent, out var value))
                continue;

            if (xform.GridUid == null && _humanoidQuery.HasComp(ent))
                value.SpaceTime += delta;

            if (_cuffableQuery.TryComp(ent, out var cuffable) && !cuffable.CanStillInteract)
                value.CuffedTime += delta;

            if (_sleepingQuery.HasComp(ent))
                value.SleepTime += delta;
        }
    }

    /// <summary>
    /// Передача клиенту.
    /// </summary>
    public SharedStatisticEntry[] GetSharedStatisticEntries()
    {
        if (_statisticEntries.Count == 0)
            return [];

        var entries = new SharedStatisticEntry[_statisticEntries.Count];
        var index = 0;
        foreach (var entry in _statisticEntries.Values)
        {
            entries[index++] = ConvertToSharedStatisticEntry(entry);
        }

        return entries;
    }

    private TimeSpan GetRoundElapsed()
    {
        return _gameTiming.CurTime.Subtract(_gameTicker.RoundStartTimeSpan);
    }

    private static SharedStatisticEntry ConvertToSharedStatisticEntry(StatisticEntry entry)
    {
        return new SharedStatisticEntry(entry.Name, entry.FirstActor)
        {
            TotalTakeDamage = entry.TotalTakeDamage,
            TotalTakeHeal = entry.TotalTakeHeal,
            TotalInflictedDamage = entry.TotalInflictedDamage,
            TotalInflictedHeal = entry.TotalInflictedHeal,
            SlippedCount = entry.SlippedCount,
            CreamedCount = entry.CreamedCount,
            DoorEmagedCount = entry.DoorEmagedCount,
            ElectrocutedCount = entry.ElectrocutedCount,
            CuffedCount = entry.CuffedCount,
            AbsorbedPuddleCount = entry.AbsorbedPuddleCount,
            SpentTk = entry.SpentTk,
            DeadCount = entry.DeadCount,
            HumanoidKillCount = entry.HumanoidKillCount,
            KilledMouseCount = entry.KilledMouseCount,
            CuffedTime = entry.CuffedTime,
            SpaceTime = entry.SpaceTime,
            SleepTime = entry.SleepTime,
            IsInteractedCaptainCard = entry.IsInteractedCaptainCard,
        };
    }

    private static void AddTakenDamage(StatisticEntry value, int total)
    {
        if (total > 0)
            value.TotalTakeDamage += total;
        else if (total < 0)
            value.TotalTakeHeal -= total;
    }

    private static void AddInflictedDamage(StatisticEntry value, int total)
    {
        if (total > 0)
            value.TotalInflictedDamage += total;
        else if (total < 0)
            value.TotalInflictedHeal -= total;
    }

    private string? TryGetUsername(EntityUid uid)
    {
        if (_mindSystem.TryGetMind(uid, out _, out var mind) &&
            _player.TryGetSessionById(mind.UserId, out var session))
        {
            return session.Name;
        }

        return null;
    }

    private string TryGetName(EntityUid uid)
    {
        if (_statisticEntries.TryGetValue(uid, out var value))
            return value.Name;

        if (TryComp(uid, out MetaDataComponent? metaDataComponent))
            return metaDataComponent.EntityName;

        return Loc.GetString("statsentry-unknown-character");
    }
}
