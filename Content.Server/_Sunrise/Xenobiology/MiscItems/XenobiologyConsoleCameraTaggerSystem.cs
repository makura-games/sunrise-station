using Content.Server.Chat.Managers;
using Content.Server.Silicons.StationAi;
using Content.Shared._Sunrise.Xenobiology.MiscItems;
using Content.Shared.Chat;
using Content.Shared.Interaction;
using Content.Shared.StationAi;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.Xenobiology.MiscItems;

public sealed partial class XenobiologyConsoleCameraTaggerSystem : EntitySystem
{
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private EntityManager _entityManager = default!;
    [Dependency] private StationAiSystem _stationAiSystem = default!;
    
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<XenobiologyConsoleCameraTaggerComponent, AfterInteractEvent>(OnAfterInteract);
    }

    private void OnAfterInteract(Entity<XenobiologyConsoleCameraTaggerComponent> entity,
        ref AfterInteractEvent args)
    {
        if (!args.Target.HasValue || !args.CanReach)
            return;

        args.Handled = TryConnectCamera(args.Target.Value, args.User);
    }

    public bool TryConnectCamera(EntityUid target, EntityUid user)
    {
        if (!CanConnectCamera(target, user, out var vision))
            return false;

        if (!_stationAiSystem.AddTag(vision, "xenobiology"))
            return false;

        Dirty(target, vision);
        DoConnectCamera(user);
        return true;
    }

    private bool CanConnectCamera(EntityUid target, EntityUid user, out StationAiVisionComponent vision)
    {
        if (!_entityManager.TryGetComponent<StationAiVisionComponent>(target, out vision!) ||
            !_entityManager.HasComponent<ActorComponent>(user))
        {
            vision = default!;
            return false;
        }

        return true;
    }

    private void DoConnectCamera(EntityUid user)
    {
        if (!_entityManager.TryGetComponent<ActorComponent>(user, out var actorComponent))
            return;

        var channel = actorComponent.PlayerSession.Channel;
        var message = Loc.GetString("slime-camera-tagger-connected");
        _chatManager.ChatMessageToOne(ChatChannel.Local, message, message, EntityUid.Invalid, false, channel);
    }
}
