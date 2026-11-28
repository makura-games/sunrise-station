using Content.Shared.Bible.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.DoAfter;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Bible;

/// <summary>
/// DoAfter event raised when a chaplain completes a prayer over a target using a Bible.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class SunriseBiblePrayerDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Universal server-side event raised on the prayer target when a chaplain completes a Bible prayer.
/// Cult modes (ClockworkCult, BloodCult, etc.) subscribe to this event to handle deconversion without exposing hidden cultists.
/// </summary>
[ByRefEvent]
public record struct SunriseBiblePrayerCompletedEvent(
    EntityUid User,
    EntityUid Target,
    EntityUid Bible,
    bool Handled = false);

/// <summary>
/// Provides a universal Bible prayer AlternativeVerb available on any living humanoid so chaplains can
/// perform deconversion prayers without being able to probe hidden cultists on click.
/// </summary>
public sealed partial class SunriseBiblePrayerSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HumanoidProfileComponent, GetVerbsEvent<AlternativeVerb>>(OnGetAlternativeVerbs);
        SubscribeLocalEvent<BibleComponent, SunriseBiblePrayerDoAfterEvent>(OnPrayerDoAfter);
    }

    private void OnGetAlternativeVerbs(Entity<HumanoidProfileComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Using == null)
            return;

        if (!TryComp<BibleComponent>(args.Using.Value, out var bible))
            return;

        if (!CanStartPrayer((args.Using.Value, bible), args.User, ent.Owner, quiet: true))
            return;

        var user = args.User;
        var target = ent.Owner;
        var bibleEnt = (args.Using.Value, bible);

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("sunrise-bible-prayer-verb"),
            Priority = 1,
            Act = () => TryStartPrayer(bibleEnt, user, target),
        });
    }

    public bool CanStartPrayer(Entity<BibleComponent?> bible, EntityUid user, EntityUid target, bool quiet = false)
    {
        if (!Resolve(bible, ref bible.Comp, false) || TerminatingOrDeleted(bible)
            || EntityManager.IsQueuedForDeletion(bible) || TerminatingOrDeleted(user) || TerminatingOrDeleted(target))
            return false;

        if (user == target || !_mobState.IsAlive(user) || !_hands.IsHolding(user, bible.Owner)
            || !_blocker.CanInteract(user, target) || !_interaction.InRangeUnobstructed(user, target, popup: !quiet))
            return false;

        if (!HasComp<BibleUserComponent>(user))
            return false;

        if (!HasComp<HumanoidProfileComponent>(target) || !_mobState.IsAlive(target))
            return false;

        return true;
    }

    public bool TryStartPrayer(Entity<BibleComponent?> bible, EntityUid user, EntityUid target, TimeSpan? durationOverride = null, bool quiet = false)
    {
        if (!CanStartPrayer(bible, user, target, quiet) || !Resolve(bible, ref bible.Comp, false))
            return false;

        // Одинаковый DoAfter и нейтральный текст для всех людей исключают мета-проверку скрытых культистов.
        var doAfterArgs = new DoAfterArgs(
            EntityManager,
            user,
            durationOverride ?? bible.Comp!.PrayerDuration,
            new SunriseBiblePrayerDoAfterEvent(),
            bible.Owner,
            target: target,
            used: bible.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        if (!_doAfter.TryStartDoAfter(doAfterArgs))
            return false;

        if (!quiet)
            _popup.PopupEntity(Loc.GetString("sunrise-bible-prayer-start"), target, user);
        return true;
    }

    private void OnPrayerDoAfter(Entity<BibleComponent> ent, ref SunriseBiblePrayerDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target == null)
            return;

        args.Handled = true;

        if (_net.IsClient || !CanStartPrayer(ent.AsNullable(), args.User, args.Target.Value, quiet: true))
            return;

        var ev = new SunriseBiblePrayerCompletedEvent(args.User, args.Target.Value, ent.Owner);
        RaiseLocalEvent(args.Target.Value, ref ev);

        if (!ev.Handled)
            _popup.PopupEntity(Loc.GetString("sunrise-bible-prayer-finished"), args.Target.Value, args.User);
    }
}
