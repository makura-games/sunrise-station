using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Mood;
using Content.Shared.Interaction.Components;
using Content.Shared.Interaction.Events;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Interaction;

/// <summary>Связывает успешные объятия и поглаживания с настроением и боевым вводом.</summary>
public sealed partial class SunriseInteractionSystem : EntitySystem
{
    [Dependency] private SharedCombatActionSystem _combatActions = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<InteractionPopupComponent, InteractionSuccessEvent>(OnInteractionSuccess);
    }

    private void OnInteractionSuccess(Entity<InteractionPopupComponent> target, ref InteractionSuccessEvent args)
    {
        if (target.Comp.CountsAsHug ?? IsHugByDefault(target))
        {
            ResolveHug(args.User, target);
            return;
        }

        if (target.Comp.InteractSuccessString?.Contains("petting-success-") == true)
            RaiseLocalEvent(args.User, new MoodEffectEvent("PetAnimal"));
    }

    private void ResolveHug(EntityUid user, EntityUid target)
    {
        if (_net.IsServer)
            _combatActions.ResolveAction(new(_combatActions.NextId(), user, target, SunriseCombatAction.Hug));

        RaiseLocalEvent(target, new MoodEffectEvent("BeingHugged"));
    }

    private bool IsHugByDefault(EntityUid target)
    {
        if (Prototype(target) is not { } prototype)
            return false;

        // BaseSpeciesMob абстрактный, поэтому учитываем и абстрактных родителей.
        foreach (var (id, _) in _prototypes.EnumerateAllParents<EntityPrototype>(prototype.ID, includeSelf: true))
        {
            if (id is "BaseSpeciesMob" or "MobSkeletonPerson" or "MobHugBot")
                return true;
        }

        return false;
    }
}
