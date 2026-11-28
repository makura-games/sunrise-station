using Content.Server.Chat.Managers;
using Content.Shared._Sunrise.Xenobiology;
using Content.Shared._Sunrise.Xenobiology.MiscItems;
using Content.Shared.Chat;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.Xenobiology.MiscItems;

public sealed class SlimeScannerSystem : EntitySystem
{
    [Dependency] private readonly IChatManager _chatManager = default!;
    [Dependency] private readonly EntityManager _entityManager = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SlimeScannerComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<XenobiologyConsoleComponent, ConsoleMsgToScannerEvent>(OnConsoleMsgToScanner);
    }
    
    private void OnAfterInteract(Entity<SlimeScannerComponent> entity, ref AfterInteractEvent args)
    {
        if (!_entityManager.TryGetComponent<ActorComponent>(args.User, out var actor)) return;
        if (!_entityManager.TryGetComponent<SlimeComponent>(args.Target, out var slime)) return;
        var metaData = MetaData(args.Target.Value);
        SendInformation(actor, slime, metaData);
        RaiseNetworkEvent(new SlimeScannerSoundMessage()
        {
            Owner = GetNetEntity(entity.Owner, MetaData(entity.Owner)),
            User = GetNetEntity(args.User, MetaData(args.User)),
        });
    }

    private void OnConsoleMsgToScanner(Entity<XenobiologyConsoleComponent> entity, ref ConsoleMsgToScannerEvent args)
    {
        if (!_entityManager.TryGetComponent<ActorComponent>(args.User, out var actor)) return;
        if (!_entityManager.TryGetComponent<SlimeComponent>(args.Target, out var slime)) return;
        var metaData = MetaData(args.Target);
        SendInformation(actor, slime, metaData);

        args.Handled = true;
    }

    private void SendInformation(ActorComponent actor, SlimeComponent slime, MetaDataComponent metaData)
    {
        var channel = actor.PlayerSession.Channel;
        var name = metaData.EntityName;
        var nutrition = FixedPoint2.New(slime.CurrentNutrition);
        var message = $"Name:\t[Bold]{name}[/Bold]\nNutrition:\t[Bold]{nutrition}[/Bold]\nMutation Chance:\t[Bold]{slime.MutationChance * 100F}%[/Bold]";
        _chatManager.ChatMessageToOne(ChatChannel.Local, message, message, EntityUid.Invalid, false, channel);
    }
}
