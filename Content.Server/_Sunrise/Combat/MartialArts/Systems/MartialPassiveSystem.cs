using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared._Sunrise.Combat.MartialArts.Systems;
using Content.Shared.EntityConditions;
using Content.Shared.EntityEffects;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Combat.MartialArts.Systems;

/// <summary>Применяет реакции школы атакующего и защищающегося один раз на соответствующее попадание.</summary>
public sealed partial class MartialPassiveSystem : EntitySystem
{
    [Dependency] private SharedMartialPrototypeSystem _styles = default!;
    [Dependency] private SharedEntityConditionsSystem _conditions = default!;
    [Dependency] private SharedEntityEffectsSystem _effects = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TransformComponent, SunriseBeforeMeleeDamageEvent>(OnBefore);
        SubscribeLocalEvent<MartialKnowledgeComponent, SunriseSecondaryHitEvent>(OnSecondaryHit);
        SubscribeLocalEvent<MetaDataComponent, SunriseCombatResolvedEvent>(OnResolved, before: [typeof(MartialInputSystem)]);
    }

    private void OnBefore(Entity<TransformComponent> ent, ref SunriseBeforeMeleeDamageEvent args)
    {
        if (ent.Owner != args.User || args.User == args.Target)
            return;

        if (args.Primary)
            TryReact(args.User, args.Target, args.User == args.Weapon ? MartialTrigger.UnarmedHit : MartialTrigger.WeaponHit,
                MartialPhase.Before);
        TryReact(args.Target, args.User, MartialTrigger.IncomingAttack, MartialPhase.Before);
    }

    private void OnSecondaryHit(Entity<MartialKnowledgeComponent> ent, ref SunriseSecondaryHitEvent args)
    {
        TryReact(ent.Owner, args.User, MartialTrigger.IncomingAttack, MartialPhase.After);
    }

    private void OnResolved(Entity<MetaDataComponent> ent, ref SunriseCombatResolvedEvent args)
    {
        if (ent.Owner != args.User || args.Internal)
            return;

        if (args.Action == SunriseCombatAction.Miss)
            TryReact(args.User, args.User, MartialTrigger.Miss, MartialPhase.After);
        else if (args.Action is SunriseCombatAction.UnarmedHit or SunriseCombatAction.WeaponHit
                 && args.Target is { } target && target != args.User)
        {
            TryReact(args.User, target, args.Action == SunriseCombatAction.UnarmedHit
                ? MartialTrigger.UnarmedHit : MartialTrigger.WeaponHit, MartialPhase.After);
            TryReact(target, args.User, MartialTrigger.IncomingAttack, MartialPhase.After);
        }
    }

    private void TryReact(EntityUid user, EntityUid target, MartialTrigger trigger, MartialPhase phase)
    {
        if (!TryComp<MartialKnowledgeComponent>(user, out var knowledge) || knowledge.Active is not { } style
            || !_styles.TryGetArt(style, out var art) || art.Passives.Length == 0 || !_mobs.IsAlive(user))
            return;

        var runtime = EnsureComp<MartialRuntimeComponent>(user);
        if (runtime.Executing)
            return;

        foreach (var id in art.Passives)
        {
            if (knowledge.Active != style || TerminatingOrDeleted(target) || TerminatingOrDeleted(user))
                break;

            var passive = _styles.Catalog.Passives[id];
            if (CanReact(user, target, runtime, passive, trigger, phase))
                React(user, target, runtime, passive);
        }
    }

    private bool CanReact(EntityUid user, EntityUid target, MartialRuntimeComponent runtime,
        MartialPassivePrototype passive, MartialTrigger trigger, MartialPhase phase)
        => passive.Phase == phase && Array.IndexOf(passive.Trigger, trigger) >= 0
            && _styles.CanUsePassive(user, passive.ID) && (passive.AllowDead || !_mobs.IsDead(target))
            && runtime.PassiveCooldowns.GetValueOrDefault(passive.ID) <= _timing.CurTime
            && _conditions.TryConditions(target, passive.Conditions, user) && _random.Prob(passive.Chance);

    private void React(EntityUid user, EntityUid target, MartialRuntimeComponent runtime, MartialPassivePrototype passive)
    {
        runtime.Executing = true;
        try
        {
            if (_effects.TryApplyEffects(target, passive.Effects, user: user) && passive.Cooldown > 0)
                runtime.PassiveCooldowns[passive.ID] = _timing.CurTime + TimeSpan.FromSeconds(passive.Cooldown);
        }
        finally
        {
            runtime.Executing = false;
        }
    }
}
