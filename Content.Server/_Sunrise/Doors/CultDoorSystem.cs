using Content.Server.Doors.Systems;
using Content.Server.Electrocution;
using Content.Shared._Sunrise.Doors;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Electrocution;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.GameTicking;
using Robust.Shared.Player;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Doors;

/// <summary>Применяет урон, оглушение, отбрасывание и обратную связь при отказе двери пользователю в доступе.</summary>
public sealed partial class CultDoorSystem : SharedCultDoorSystem
{
    [Dependency] private DoorSystem _doors = default!;
    [Dependency] private ElectrocutionSystem _electrocution = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityQuery<DoorComponent> _doorQuery = default!;
    [Dependency] private EntityQuery<ElectrifiedComponent> _electrifiedQuery = default!;

    private readonly Dictionary<EntityUid, TimeSpan> _nextBumpReactions = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CultDoorComponent, DoorOperationDeniedEvent>(OnOperationDenied);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRestart);
    }

    private void OnRestart(RoundRestartCleanupEvent args) => _nextBumpReactions.Clear();

    private void OnOperationDenied(Entity<CultDoorComponent> ent, ref DoorOperationDeniedEvent args)
    {
        TryReact((ent.Owner, ent.Comp), args.User, args.IsBump);
    }

    public bool CanReact(Entity<CultDoorComponent?> ent, EntityUid user, bool quiet = false, bool isBump = false)
    {
        if (!Resolve(ent, ref ent.Comp) || Paused(ent) || IsAllowed(ent, user) ||
            _timing.CurTime < ent.Comp.NextReactionTime ||
            !_doorQuery.TryComp(ent, out var door) || door.State == DoorState.Welded)
            return false;
        if (isBump && _nextBumpReactions.TryGetValue(user, out var nextBump) && _timing.CurTime < nextBump)
            return false;
        if (!ent.Comp.Electrocute && ent.Comp.Damage == null && ent.Comp.ParalyzeTime <= 0f &&
            ent.Comp.ThrowSpeed <= 0f && ent.Comp.DenyPopup == null && ent.Comp.DenySound == null)
            return false;
        if (ent.Comp.Electrocute && (!_electrifiedQuery.TryComp(ent, out var electrified) ||
            electrified.NextShock > _timing.CurTime))
            return false;
        return true;
    }

    public bool TryReact(Entity<CultDoorComponent?> ent, EntityUid user, bool isBump = false)
    {
        if (!CanReact(ent, user, isBump: isBump) || !Resolve(ent, ref ent.Comp))
            return false;

        if (ent.Comp.Electrocute)
        {
            // Целые провода сбрасывают Enabled при смене питания. Все автоматические триггеры в YAML отключены.
            var electrified = _electrifiedQuery.Comp(ent);
            if (!electrified.Enabled)
                _electrocution.SetElectrified((ent.Owner, electrified), true);
            if (!_electrocution.TryDoElectrifiedAct(ent, user))
                return false;
        }

        ent.Comp.NextReactionTime = _timing.CurTime + ent.Comp.Cooldown;
        if (isBump && ent.Comp.BumpCooldown > TimeSpan.Zero)
            _nextBumpReactions[user] = _timing.CurTime + ent.Comp.BumpCooldown;
        _doors.Deny(ent);
        if (ent.Comp.ThrowSpeed > 0f && (!ent.Comp.SkipAirborneThrow || !HasComp<ThrownItemComponent>(user)))
        {
            var source = _transform.GetMapCoordinates(ent);
            var target = _transform.GetMapCoordinates(user);
            var direction = target.Position - source.Position;
            if (source.MapId == target.MapId && direction.LengthSquared() > 0f)
            {
                if (ent.Comp.ThrowRange > 0f)
                    direction = direction.Normalized() * ent.Comp.ThrowRange;
                _throwing.TryThrow(user, direction, ent.Comp.ThrowSpeed, ent, ent.Comp.PushbackRatio,
                    compensateFriction: ent.Comp.ThrowRange > 0f, recoil: false);
            }
        }
        if (ent.Comp.Damage is { } damage)
            _damage.TryChangeDamage(user, damage, origin: ent);
        if (ent.Comp.ParalyzeTime > 0f)
        {
            var duration = TimeSpan.FromSeconds(ent.Comp.ParalyzeTime);
            if (ent.Comp.RefreshParalyze)
                _stun.TryUpdateParalyzeDuration(user, duration);
            else
                _stun.TryAddParalyzeDuration(user, duration);
        }
        if (ent.Comp.DenyPopup is { } popup)
            _popup.PopupEntity(Loc.GetString(popup), ent, user, ent.Comp.PopupType);
        if (ent.Comp.DenySound is { } sound)
        {
            if (ent.Comp.PrivateDenySound)
                _audio.PlayGlobal(sound, Filter.Entities(user), false);
            else
                _audio.PlayPvs(sound, ent);
        }
        return true;
    }
}
