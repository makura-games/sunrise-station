using Content.Server._Sunrise.Pets;
using Content.Server.NPC.HTN;
using Content.Shared._Sunrise.Pets;
using Content.Shared._Sunrise.Radials;
using Content.Shared.Foldable;
using Content.Shared.Verbs;
using Robust.Shared.Utility;

namespace Content.Server._Sunrise.HoverBed;

public sealed partial class HoverBedFollowSystem : EntitySystem
{
    [Dependency] private PettingSystem _pets = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private FoldableSystem _foldable = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<HoverBedFollowComponent, GetRadialsEvent<InteractionRadial>>(OnGetRadials);
        SubscribeLocalEvent<HoverBedFollowComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<HoverBedFollowComponent, FoldedEvent>(OnFolded);
    }

    private void OnGetVerbs(EntityUid uid, HoverBedFollowComponent component, GetVerbsEvent<Verb> args)
    {
        if (!TryGetFollowingState(uid, args.CanAccess, args.CanInteract, out var following))
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString(following ? "hoverbed-stop-following-verb" : "hoverbed-follow-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath(following
                ? "/Textures/Interface/Actions/actions_rat_king.rsi/followOff.png"
                : "/Textures/Interface/Actions/actions_rat_king.rsi/follow.png")),
            Act = () => TrySetFollowing((uid, component), following ? null : user),
        });
    }

    private void OnGetRadials(EntityUid uid, HoverBedFollowComponent component, GetRadialsEvent<InteractionRadial> args)
    {
        var ent = (uid, component);
        if (!TryGetFollowingState(uid, args.CanAccess, args.CanInteract, out var following))
            return;

        var user = args.User;
        args.Radials.Add(new InteractionRadial
        {
            Text = Loc.GetString(following ? "hoverbed-stop-following-verb" : "hoverbed-follow-verb"),
            Icon = following
                ? "/Textures/Interface/Actions/actions_rat_king.rsi/followOff.png"
                : "/Textures/Interface/Actions/actions_rat_king.rsi/follow.png",
            DoContactInteraction = false,
            Act = () => TrySetFollowing(ent, following ? null : user),
        });
    }

    private bool TryGetFollowingState(EntityUid uid, bool canAccess, bool canInteract, out bool following)
    {
        following = false;
        if (!canAccess || !canInteract || _foldable.IsFolded(uid) ||
            !TryComp<PettableOnInteractComponent>(uid, out var pet))
            return false;

        following = pet.Master != null;
        return true;
    }

    private void OnFolded(Entity<HoverBedFollowComponent> ent, ref FoldedEvent args)
    {
        if (args.IsFolded)
            TrySetFollowing(ent, null);
    }

    public bool TrySetFollowing(Entity<HoverBedFollowComponent> ent, EntityUid? target)
    {
        if (!TryComp<HTNComponent>(ent, out var htn) ||
            !TryComp<PettableOnInteractComponent>(ent, out var pet))
            return false;

        if (target != null && (_foldable.IsFolded(ent) ||
            TerminatingOrDeleted(target.Value) ||
            !TryComp<PetOnInteractComponent>(target, out _)))
            return false;

        _htn.SetHTNEnabled((ent, htn), false);
        if (pet.Master is { } oldMaster && TryComp<PetOnInteractComponent>(oldMaster, out var oldMasterComp))
            _pets.RemoveMaster((ent, pet), (oldMaster, oldMasterComp));

        if (target == null)
            return true;

        if (!TryComp<PetOnInteractComponent>(target, out var master) ||
            !_pets.TrySetMaster((ent, pet), (target.Value, master)))
            return false;

        _pets.UpdatePetOrder((ent, pet), PetOrderType.Follow);
        _htn.SetHTNEnabled((ent, htn), true);
        return true;
    }
}
