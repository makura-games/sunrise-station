using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Humanoid;
using Content.Shared._Sunrise.TTS;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Robust.Server.Audio;
using Robust.Server.Player;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.ClockworkCult.Mobs;

/// <summary>
/// Управляет назначением владельца нового тела заводного голема.
/// </summary>
public sealed partial class ClockworkGolemSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private GhostRoleSystem _ghostRole = default!;
    [Dependency] private SunriseHumanoidProfileSystem _profile = default!;
    [Dependency] private EntityQuery<TTSComponent> _ttsQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkGolemCreatedEvent>(OnGolemCreated);
        SubscribeLocalEvent<ClockworkGolemComponent, MindAddedMessage>(OnMindAdded);
    }

    private void OnMindAdded(EntityUid uid, ClockworkGolemComponent component, MindAddedMessage args)
    {
        if (TryComp<ActorComponent>(uid, out var actor) && TryComp<ClockworkCultistComponent>(uid, out var cultist))
            _audio.PlayGlobal(cultist.GreetingSound, actor.PlayerSession);
    }

    private void OnGolemCreated(ClockworkGolemCreatedEvent args)
    {
        if (TerminatingOrDeleted(args.Golem) || EntityManager.IsQueuedForDeletion(args.Golem) ||
            !TryComp<ClockworkGolemComponent>(args.Golem, out var golem) ||
            _mind.TryGetMind(args.Golem, out _, out _) || HasComp<ActorComponent>(args.Golem))
            return;

        if (_ttsQuery.TryComp(args.SourceBody, out var tts) && tts.VoicePrototypeId is { } voice &&
            !string.IsNullOrWhiteSpace(voice.Id) && ProtoMan.HasIndex(voice))
        {
            _profile.SetTTSVoice(args.Golem, voice);
        }

        if (args.Mind is { } mindUid && TryComp<MindComponent>(mindUid, out var mind) &&
            mind.UserId is { } userId && _player.TryGetSessionById(userId, out _))
        {
            _mind.TransferTo(mindUid, args.Golem, ghostCheckOverride: true);
            args.Success = mind.OwnedEntity == args.Golem &&
                           _mind.TryGetMind(args.Golem, out var assigned, out _) && assigned == mindUid;
            return;
        }

        EnsureComp<GhostTakeoverAvailableComponent>(args.Golem);
        var role = EnsureComp<GhostRoleComponent>(args.Golem);
        role.RoleName = golem.GhostRoleName;
        role.RoleDescription = golem.GhostRoleDescription;
        role.RoleRules = golem.GhostRoleRules;
        role.MindRoles = [golem.GhostMindRole, Comp<ClockworkCultistComponent>(args.Golem).MindRoleCultistPrototypeId];
        _ghostRole.RegisterGhostRole((args.Golem, role));
        foreach (var registered in _ghostRole.GhostRoles)
        {
            if (registered.Owner == args.Golem)
            {
                args.Success = !role.Taken && HasComp<GhostTakeoverAvailableComponent>(args.Golem) &&
                               !_mind.TryGetMind(args.Golem, out _, out _) && !HasComp<ActorComponent>(args.Golem);
                break;
            }
        }
    }
}
