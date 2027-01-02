using Content.Shared.Whitelist;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Network;

namespace Content.Shared._Sunrise.EntityEffects;

/// <summary>Выбирает допустимые цели штатного EntityEffectMelee с учётом хвата и лимита целей.</summary>
public sealed partial class MeleeEffectSettingsSystem : EntitySystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MeleeEffectSettingsComponent, MeleeEffectTargetsEvent>(OnSelectTargets);
    }

    private void OnSelectTargets(Entity<MeleeEffectSettingsComponent> ent, ref MeleeEffectTargetsEvent args)
    {
        if (args.Cancelled)
            return;

        if (!args.IsHit || (ent.Comp.ServerOnly && _net.IsClient) ||
            ((ent.Comp.RequiresWielding || HasComp<MeleeEffectWieldingComponent>(ent)) &&
             (!TryComp<WieldableComponent>(ent, out var wieldable) || !wieldable.Wielded)))
        {
            args.Cancelled = true;
            return;
        }

        if (args.Targets.Count == 0)
            return;

        var targets = new List<EntityUid>();
        foreach (var target in args.Targets)
        {
            if (TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target) ||
                _whitelist.IsWhitelistFail(ent.Comp.TargetWhitelist, target) ||
                _whitelist.IsWhitelistPass(ent.Comp.TargetBlacklist, target))
                continue;

            targets.Add(target);
            if (ent.Comp.MaxTargets > 0 && targets.Count >= ent.Comp.MaxTargets)
                break;
        }

        args.Targets = targets;
    }
}
