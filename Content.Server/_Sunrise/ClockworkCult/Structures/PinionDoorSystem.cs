using Content.Server.Doors.Systems;
using Content.Server.Power.EntitySystems;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors;
using Content.Shared.Interaction;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.ClockworkCult.Structures;

public sealed partial class PinionDoorSystem : EntitySystem
{
    [Dependency] private DoorSystem _doorSystem = default!;
    [Dependency] private PowerReceiverSystem _powerReceiver = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private NpcFactionSystem _faction = default!;

    private static readonly ProtoId<NpcFactionPrototype> ClockworkFaction = "ClockworkCult";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PinionDoorComponent, BeforeDoorOpenedEvent>(OnBeforeDoorOpened);
        SubscribeLocalEvent<PinionDoorComponent, BeforeDoorClosedEvent>(OnBeforeDoorClosed);
        SubscribeLocalEvent<PinionDoorComponent, InteractHandEvent>(OnInteractHand);
    }

    private void OnBeforeDoorOpened(Entity<PinionDoorComponent> ent, ref BeforeDoorOpenedEvent args)
    {
        if (!args.User.HasValue)
            return;

        if (!Process(ent, args.User.Value))
        {
            args.Cancel();
        }
    }

    private void OnBeforeDoorClosed(Entity<PinionDoorComponent> ent, ref BeforeDoorClosedEvent args)
    {
        if (!args.User.HasValue)
            return;

        if (!Process(ent, args.User.Value))
        {
            args.Cancel();
        }
    }

    private void OnInteractHand(Entity<PinionDoorComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        if (!Process(ent, args.User))
        {
            args.Handled = true;
        }
    }

    public bool IsClockworkMember(EntityUid user)
    {
        return HasComp<ClockworkCultistComponent>(user) ||
               HasComp<CogscarabComponent>(user) ||
               _faction.IsMember(user, ClockworkFaction);
    }

    public bool Process(Entity<PinionDoorComponent> ent, EntityUid user)
    {
        if (IsClockworkMember(user))
            return true;

        if (!_powerReceiver.IsPowered(ent.Owner))
            return false;

        _doorSystem.Deny(ent.Owner);

        _damageable.TryChangeDamage(user, ent.Comp.ShockDamage, origin: ent.Owner);
        _stun.TryAddParalyzeDuration(user, TimeSpan.FromSeconds(ent.Comp.ParalyzeTime));

        if (ent.Comp.ShockSound != null)
            _audio.PlayPvs(ent.Comp.ShockSound, ent.Owner);

        _popup.PopupEntity(Loc.GetString("clockwork-pinion-door-shocked"), ent.Owner, user, PopupType.MediumCaution);

        return false;
    }
}
