using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared._Sunrise.Combat.MartialArts.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Combat.MartialArts.Systems;

/// <summary>Регистрирует только итог исходного действия на сервере.</summary>
public sealed partial class MartialInputSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedMartialPrototypeSystem _styles = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private static readonly ProtoId<MartialRulesPrototype> DefaultRules = "SunriseBaseRules";

    // Вложенные действия могут завершиться раньше исходного. Все они синхронны в пределах тика.
    private readonly HashSet<long> _registered = new();
    private GameTick _tick;
    private long _completed;
    private long _highest;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TransformComponent, SunriseCombatResolvedEvent>(OnResolved);
        SubscribeLocalEvent<MartialInputComponent, MartialKnowledgeChangedEvent>(OnKnowledgeChanged);
    }

    private void OnResolved(Entity<TransformComponent> ent, ref SunriseCombatResolvedEvent args)
    {
        if (ent.Owner == args.User)
            TryRegister(args);
    }

    private void OnKnowledgeChanged(Entity<MartialInputComponent> ent, ref MartialKnowledgeChangedEvent args)
    {
        ent.Comp.History.Clear();
    }

    private void TryRegister(in SunriseCombatResolvedEvent result)
    {
        if (!CanRegister(result) || result.Snapshot is not { } snapshot)
            return;

        var (kind, trigger) = result.Action switch
        {
            SunriseCombatAction.UnarmedHit => (MartialInput.Harm, MartialTrigger.UnarmedHit),
            SunriseCombatAction.WeaponHit => (MartialInput.WeaponHit, MartialTrigger.WeaponHit),
            SunriseCombatAction.Disarm => (MartialInput.Disarm, MartialTrigger.Disarm),
            SunriseCombatAction.SelfDisarm => (MartialInput.SelfDisarm, MartialTrigger.SelfDisarm),
            SunriseCombatAction.Grab => (MartialInput.Grab, MartialTrigger.Grab),
            SunriseCombatAction.GrabRepeat => (MartialInput.GrabRepeat, MartialTrigger.GrabRepeat),
            SunriseCombatAction.Hug => (MartialInput.Hug, MartialTrigger.Hug),
            SunriseCombatAction.Miss => (MartialInput.Miss, MartialTrigger.Miss),
            _ => throw new ArgumentOutOfRangeException(nameof(result)),
        };

        var context = new MartialActionContext(result.ActionId, _timing.CurTime, result.User, result.Target,
            result.Weapon ?? result.User, kind, trigger, snapshot.User, snapshot.Target,
            result.Stage == null ? snapshot.Stage : result.PreviousStage, result.Stage ?? snapshot.Stage,
            result.Wide, result.DealtDamage);
        Register(context);
    }

    private bool CanRegister(in SunriseCombatResolvedEvent result)
        => !result.Internal && result.Action != SunriseCombatAction.Finisher
            && result.ActionId > (_tick == _timing.CurTick ? _completed : _highest)
            && !_registered.Contains(result.ActionId);

    private void Register(in MartialActionContext context)
    {
        if (_tick != _timing.CurTick)
        {
            _tick = _timing.CurTick;
            _completed = _highest;
            _registered.Clear();
        }

        _highest = Math.Max(_highest, context.ActionId);
        _registered.Add(context.ActionId);

        var limit = TryComp<MartialKnowledgeComponent>(context.User, out var knowledge) && knowledge.Active is { } style
            ? _styles.ResolveSettings(style).HistorySize
            : _prototypes.Index(DefaultRules).HistorySize;
        var history = EnsureComp<MartialInputComponent>(context.User).History;
        history.Enqueue(context);
        while (history.Count > limit)
            history.Dequeue();

        var ev = new MartialInputEvent(context);
        RaiseLocalEvent(context.User, ref ev);
    }
}
