using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Robust.Server.Audio;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult.Items;

/// <summary>
/// Server system managing brassmaker structures and periodic brass sheet generation.
/// </summary>
public sealed partial class ClockworkBrassmakerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkBrassmakerComponent, UseInHandEvent>(OnUseInHand);
    }

    private void OnUseInHand(Entity<ClockworkBrassmakerComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (TryProduceBrass(ent, args.User))
            args.Handled = true;
    }

    public bool TryProduceBrass(Entity<ClockworkBrassmakerComponent> brassmaker, EntityUid user)
    {
        if (!CanProduceBrass(brassmaker, user))
            return false;

        DoProduceBrass(brassmaker, user);
        return true;
    }

    public bool CanProduceBrass(Entity<ClockworkBrassmakerComponent> brassmaker, EntityUid user, bool quiet = false)
    {
        if (!_cultistQuery.HasComp(user))
        {
            if (!quiet)
                _popup.PopupClient(Loc.GetString("clockwork-brassmaker-not-cultist"), brassmaker.Owner, user, PopupType.SmallCaution);
            return false;
        }

        var curTime = _timing.CurTime;
        if (curTime < brassmaker.Comp.NextUse)
        {
            if (!quiet)
            {
                var remaining = (int) Math.Ceiling((brassmaker.Comp.NextUse - curTime).TotalSeconds);
                _popup.PopupClient(Loc.GetString("clockwork-brassmaker-cooldown", ("seconds", remaining)), brassmaker.Owner, user, PopupType.Medium);
            }
            return false;
        }

        return true;
    }

    private void DoProduceBrass(Entity<ClockworkBrassmakerComponent> brassmaker, EntityUid user)
    {
        brassmaker.Comp.NextUse = _timing.CurTime + TimeSpan.FromSeconds(brassmaker.Comp.Cooldown);

        var coords = _xformQuery.GetComponent(user).Coordinates;
        var brass = Spawn(brassmaker.Comp.BrassPrototype, coords);

        if (!_hands.TryPickupAnyHand(user, brass))
        {
        }

        if (brassmaker.Comp.ProduceSound != null)
            _audio.PlayPvs(brassmaker.Comp.ProduceSound, user);

        _popup.PopupEntity(Loc.GetString("clockwork-brassmaker-produced"), user, user);
    }
}
