using Content.Server.Chat.Managers;
using Content.Shared._Sunrise.Xenobiology;
using Content.Shared._Sunrise.Xenobiology.MiscItems;
using Content.Shared.Chat;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.Xenobiology.MiscItems;

public sealed partial class SlimeScannerSystem : EntitySystem
{
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private EntityManager _entityManager = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SlimeScannerComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<XenobiologyConsoleComponent, ConsoleMsgToScannerEvent>(OnConsoleMsgToScanner);
    }
    
    private void OnAfterInteract(Entity<SlimeScannerComponent> entity, ref AfterInteractEvent args)
    {
        if (!args.Target.HasValue || !args.CanReach)
            return;

        args.Handled = TryScan(args.User, args.Target.Value);
        if (!args.Handled)
            return;

        RaiseNetworkEvent(new SlimeScannerSoundMessage()
        {
            Owner = GetNetEntity(entity.Owner, MetaData(entity.Owner)),
            User = GetNetEntity(args.User, MetaData(args.User)),
        });
    }

    private void OnConsoleMsgToScanner(Entity<XenobiologyConsoleComponent> entity, ref ConsoleMsgToScannerEvent args)
    {
        args.Handled = TryScan(args.User, args.Target);
    }

    public bool TryScan(EntityUid user, EntityUid target)
    {
        if (!CanScan(user, target, out var actor, out var slime))
            return false;

        Scan(actor, slime, MetaData(target));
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

    private void Scan(ActorComponent actor, SlimeComponent slime, MetaDataComponent metaData) =>
        SendInformation(actor, slime, metaData);

    private void SendInformation(ActorComponent actor, SlimeComponent slime, MetaDataComponent metaData)
    {
        var channel = actor.PlayerSession.Channel;
        var name = metaData.EntityName;
        var nutrition = FixedPoint2.New(slime.CurrentNutrition);
        var message = Loc.GetString("slime-scanner-report",
            ("name", name),
            ("nutrition", nutrition),
            ("mutation-chance", slime.ActualMutationChance.Float() * 100F));
        _chatManager.ChatMessageToOne(ChatChannel.Local, message, message, EntityUid.Invalid, false, channel);
    }
}
