using Content.Shared._Sunrise.Jump;
using Content.Shared.Chat;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Xenobiology;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class SlimeSocialComponent : Component
{
    [AutoPausedField]
    public TimeSpan NextAction;
}

public sealed partial class SlimeSocialSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedJumpSystem _jump = default!;
    [Dependency] private SharedChatSystem _chat = default!;

    private TimeSpan _nextCheck;

    public override void Update(float frameTime)
    {
        if (_timing.CurTime < _nextCheck)
            return;

        _nextCheck = _timing.CurTime + TimeSpan.FromSeconds(1);
        var query = EntityQueryEnumerator<SlimeSocialComponent>();
        while (query.MoveNext(out var uid, out var social))
        {
            if (_timing.CurTime < social.NextAction)
                continue;

            var first = social.NextAction == TimeSpan.Zero;
            social.NextAction = _timing.CurTime + TimeSpan.FromSeconds(_random.Next(30, 91));
            if (first || !CanPlay(uid))
                continue;

            switch (_random.Next(4))
            {
                case 0:
                    _jump.TryJump(uid);
                    break;
                case 1:
                    _chat.TrySendInGameICMessage(uid, Loc.GetString($"slime-bubble-{_random.Next(1, 5)}"), InGameICChatType.Speak, false);
                    break;
                case 2:
                    TryHug(uid);
                    break;
                default:
                    _chat.TrySendInGameICMessage(uid, Loc.GetString($"slime-emote-{_random.Next(1, 7)}"), InGameICChatType.Emote, false);
                    break;
            }
        }
    }

    private bool CanPlay(EntityUid uid) => !HasComp<ActorComponent>(uid) &&
        _mobs.IsAlive(uid) && !_containers.IsEntityOrParentInContainer(uid);

    private void TryHug(EntityUid uid)
    {
        foreach (var other in _lookup.GetEntitiesInRange<SlimeSocialComponent>(Transform(uid).Coordinates, 1.5f))
        {
            if (other.Owner == uid || !CanPlay(other.Owner) ||
                !_interaction.InRangeUnobstructed(uid, other.Owner, range: 1.5f))
                continue;

            _chat.TrySendInGameICMessage(uid, Loc.GetString("slime-hug", ("target", other.Owner)), InGameICChatType.Emote, false);
            _jump.TryJump(other.Owner);
            _jump.TryJump(uid);
            return;
        }
    }
}
