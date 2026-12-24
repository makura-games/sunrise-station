using Content.Server.Chat.Managers;
using Content.Shared._Sunrise.Xenobiology;
using Content.Shared._Sunrise.Xenobiology.MiscItems;
using Content.Shared.Chat;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using System.Globalization;

namespace Content.Server._Sunrise.Xenobiology.MiscItems;

public sealed partial class SlimeScannerSystem : EntitySystem
{
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EntityManager _entityManager = default!;
    [Dependency] private MobThresholdSystem _mobThresholds = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly TimeSpan UiUpdateInterval = TimeSpan.FromSeconds(1);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SlimeScannerComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<SlimeScannerComponent, BoundUIClosedEvent>(OnBoundUiClosed);
        SubscribeLocalEvent<XenobiologyConsoleComponent, ConsoleMsgToScannerEvent>(OnConsoleMsgToScanner);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<SlimeScannerComponent>();
        while (query.MoveNext(out var uid, out var scanner))
        {
            if (scanner.ScannedSlime is not { } target || scanner.User is not { } user ||
                scanner.NextUpdate > _timing.CurTime)
                continue;

            scanner.NextUpdate = _timing.CurTime + UiUpdateInterval;

            if (TerminatingOrDeleted(target) || !TryComp<SlimeComponent>(target, out var slime))
            {
                scanner.ScannedSlime = null;
                scanner.User = null;
                _ui.ServerSendUiMessage((uid, null), SlimeScannerUiKey.Key, new SlimeScannerScannedUserMessage(null), user);
                continue;
            }

            SendScannerState(uid, user, target, slime);
        }
    }

    private void OnAfterInteract(Entity<SlimeScannerComponent> entity, ref AfterInteractEvent args)
    {
        if (!args.Target.HasValue || !args.CanReach || !TryScan(entity, args.User, args.Target.Value))
            return;

        args.Handled = true;
        RaiseNetworkEvent(new SlimeScannerSoundMessage
        {
            Owner = GetNetEntity(entity.Owner, MetaData(entity.Owner)),
            User = GetNetEntity(args.User, MetaData(args.User)),
        });
    }

    private void OnBoundUiClosed(Entity<SlimeScannerComponent> entity, ref BoundUIClosedEvent args)
    {
        if (!Equals(args.UiKey, SlimeScannerUiKey.Key) || entity.Comp.User != args.Actor)
            return;

        entity.Comp.ScannedSlime = null;
        entity.Comp.User = null;
    }

    private void OnConsoleMsgToScanner(Entity<XenobiologyConsoleComponent> entity, ref ConsoleMsgToScannerEvent args)
    {
        args.Handled = TryScan(args.User, args.Target);
    }

    public bool TryScan(EntityUid user, EntityUid target)
    {
        if (!CanScan(user, target, out var actor, out var slime))
            return false;

        SendConsoleReport(actor, target, slime);
        return true;
    }

    private bool TryScan(Entity<SlimeScannerComponent> scanner, EntityUid user, EntityUid target)
    {
        if (!CanScan(user, target, out _, out var slime))
            return false;

        scanner.Comp.ScannedSlime = target;
        scanner.Comp.User = user;
        scanner.Comp.NextUpdate = _timing.CurTime;
        _ui.OpenUi(scanner.Owner, SlimeScannerUiKey.Key, user);
        SendScannerState(scanner.Owner, user, target, slime);
        return true;
    }

    private bool CanScan(EntityUid user, EntityUid target, out ActorComponent actor, out SlimeComponent slime)
    {
        if (!_entityManager.TryGetComponent<ActorComponent>(user, out actor!) ||
            !_entityManager.TryGetComponent<SlimeComponent>(target, out slime!))
        {
            actor = default!;
            slime = default!;
            return false;
        }

        return true;
    }

    private void SendScannerState(EntityUid scanner, EntityUid user, EntityUid target, SlimeComponent slime)
    {
        var state = new SlimeScannerUiState
        {
            Target = GetNetEntity(target),
            Name = MetaData(target).EntityName,
            Kind = Prototype(target)?.Name ?? MetaData(target).EntityName,
            Color = slime.Color.ToHex(),
            Extract = GetPrototypeName(slime.Extract),
            HealthPercent = GetHealthPercent(target),
            Nutrition = slime.CurrentNutrition,
            MaxNutrition = slime.MaxNutrition,
            BaseMutationChance = slime.MutationChance.Float() * 100f,
            MutationModifier = slime.SlimeMutationChanceModifier.Float() * 100f,
            MutationChance = slime.ActualMutationChance.Float() * 100f,
            SplitRemainingSeconds = GetSplitRemainingSeconds(slime),
            Tier = slime.Tier,
            ExtractCount = slime.SlimeSteroidAmount,
            CanSplit = slime.CanSplit,
            PossibleMutations = GetPossibleMutations(slime),
        };

        _ui.ServerSendUiMessage((scanner, null), SlimeScannerUiKey.Key,
            new SlimeScannerScannedUserMessage(state), user);
    }

    private float GetHealthPercent(EntityUid target)
    {
        if (!_mobThresholds.TryGetDeadThreshold(target, out var deadThreshold) || deadThreshold is null)
            return float.NaN;

        return Math.Clamp(
            (1f - (_damageable.GetTotalDamage(target) / deadThreshold.Value).Float()) * 100f,
            0f,
            100f);
    }

    private float GetSplitRemainingSeconds(SlimeComponent slime)
    {
        if (!slime.CanSplit || slime.SplitReadyAt is not { } splitReadyAt)
            return -1f;

        return Math.Max(0f, (float)(splitReadyAt - _timing.CurTime).TotalSeconds);
    }

    private List<SlimeScannerMutationData> GetPossibleMutations(SlimeComponent slime)
    {
        var mutations = new List<SlimeScannerMutationData>(slime.SplitIntoMutation.Count + 1);
        AddMutation(slime.SplitInto, true, mutations);

        foreach (var mutation in slime.SplitIntoMutation)
            AddMutation(mutation, false, mutations);

        return mutations;
    }

    private void AddMutation(EntProtoId prototypeId, bool isDefault, List<SlimeScannerMutationData> mutations)
    {
        var name = GetPrototypeName(prototypeId);
        var entry = new SlimeScannerMutationData
        {
            Name = isDefault ? Loc.GetString("slime-scanner-split-default", ("name", name)) : name,
            IsDefault = isDefault,
        };

        if (ProtoMan.TryIndex<EntityPrototype>(prototypeId, out var prototype) &&
            prototype.Components.TryGetValue(Factory.GetComponentName<SlimeComponent>(), out var slimeEntry) &&
            slimeEntry.Component is SlimeComponent mutationSlime)
        {
            entry.Color = mutationSlime.Color.ToHex();
            entry.Tier = mutationSlime.Tier;
        }

        mutations.Add(entry);
    }

    private string GetPrototypeName(EntProtoId prototypeId)
    {
        return ProtoMan.TryIndex<EntityPrototype>(prototypeId, out var prototype)
            ? prototype.Name
            : prototypeId;
    }

    private void SendConsoleReport(ActorComponent actor, EntityUid target, SlimeComponent slime)
    {
        var healthPercent = GetHealthPercent(target);
        var health = float.IsNaN(healthPercent)
            ? Loc.GetString("slime-scanner-health-unknown")
            : $"{healthPercent.ToString("F1", CultureInfo.CurrentCulture)}%";
        var mutations = new List<string>(slime.SplitIntoMutation.Count + 1)
        {
            Loc.GetString("slime-scanner-split-default", ("name", GetPrototypeName(slime.SplitInto)))
        };
        foreach (var mutation in slime.SplitIntoMutation)
            mutations.Add(GetPrototypeName(mutation));

        var report = Loc.GetString("slime-scanner-report",
            ("name", MetaData(target).EntityName),
            ("kind", Prototype(target)?.Name ?? MetaData(target).EntityName),
            ("tier", slime.Tier),
            ("health", health),
            ("nutrition", FixedPoint2.New(slime.CurrentNutrition)),
            ("max-nutrition", FixedPoint2.New(slime.MaxNutrition)),
            ("mutation-chance", $"{(slime.ActualMutationChance.Float() * 100f).ToString("F1", CultureInfo.CurrentCulture)}%"),
            ("mutations", string.Join(", ", mutations)));
        _chatManager.ChatMessageToOne(ChatChannel.Local, report, report, EntityUid.Invalid, false,
            actor.PlayerSession.Channel);
    }
}
