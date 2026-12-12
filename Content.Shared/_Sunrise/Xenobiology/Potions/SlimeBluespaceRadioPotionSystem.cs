using Content.Shared.Speech;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Radio.Components;

namespace Content.Shared._Sunrise.Xenobiology.Potions;

public sealed partial class SlimeBluespaceRadioPotionSystem : EntitySystem
{
    [Dependency] private EntityManager _entityManager = default!;
    [Dependency] private SharedPopupSystem _sharedPopupSystem = default!;
    
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SlimeBluespaceRadioPotionComponent, AfterInteractEvent>(OnAfterInteract);
    }

    private void OnAfterInteract(Entity<SlimeBluespaceRadioPotionComponent> ent, ref AfterInteractEvent args)
    {
        if (!args.Target.HasValue || !args.CanReach)
            return;

        args.Handled = true;
        if (TryDo(ent, args.Target.Value))
            PredictedQueueDel(args.Used);
    }

    private bool TryDo(Entity<SlimeBluespaceRadioPotionComponent> potion, EntityUid target)
    {
        if (!CanDo(target))
            return false;

        Do(potion, target);
        return true;
    }

    private bool CanDo(EntityUid target) => _entityManager.HasComponent<SpeechComponent>(target);

    private void Do(Entity<SlimeBluespaceRadioPotionComponent> potion, EntityUid target)
    {
        var activeRadioComponent = _entityManager.EnsureComponent<ActiveRadioComponent>(target);
        var intrinsicRadioTransmitterComponent = _entityManager.EnsureComponent<IntrinsicRadioTransmitterComponent>(target);
        foreach (var channel in potion.Comp.Channels)
        {
            activeRadioComponent.Channels.Add(channel);
            intrinsicRadioTransmitterComponent.Channels.Add(channel);
        }
        _entityManager.EnsureComponent<IntrinsicRadioReceiverComponent>(target);
        _sharedPopupSystem.PopupPredicted(Loc.GetString("slime-bluespace-radio-potion-applied", ("name", MetaData(target).EntityName)), target, target);
    }
}
