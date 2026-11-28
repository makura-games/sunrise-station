using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Server.Audio;
using Robust.Shared.Audio;

namespace Content.Server._Sunrise.ClockworkCult.Structures;

/// <summary>
/// Clockwork Slab.
/// </summary>
public sealed partial class ClockworkStructureSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private DisguiseSystem _disguise = default!;

    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<ClockworkStructureComponent> _structureQuery = default!;
    [Dependency] private EntityQuery<EnchantableItemComponent> _enchantableQuery = default!;
    [Dependency] private EntityQuery<ActiveItemEnchantComponent> _activeEnchantQuery = default!;
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<ClockworkSlabComponent> _slabQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkStructureComponent, InteractUsingEvent>(OnInteractUsing);
    }

    private void OnInteractUsing(Entity<ClockworkStructureComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryAnchorWithSlab(ent, args.Used, args.User))
            args.Handled = true;
    }

    public bool TryAnchorWithSlab(Entity<ClockworkStructureComponent> ent, EntityUid used, EntityUid user)
    {
        if (!CanAnchorWithSlab(ent, used, user))
            return false;

        return DoAnchorWithSlab(ent, used, user);
    }

    public bool CanAnchorWithSlab(Entity<ClockworkStructureComponent> ent, EntityUid used, EntityUid user, bool quiet = false)
    {
        if (!ent.Comp.CanAnchorWithSlab)
            return false;

        if (!_slabQuery.HasComponent(used))
            return false;

        if (!_cultistQuery.HasComponent(user))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-slab-not-cultist"), ent.Owner, user);
            return false;
        }

        if (_activeEnchantQuery.HasComponent(used) ||
            (_enchantableQuery.TryGetComponent(used, out var enchantable) && enchantable.AppliedEnchant != null))
        {
            return false;
        }

        if (_disguise.IsDisguised(ent.Owner))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-structure-disguised"), ent.Owner, user);
            return false;
        }

        return true;
    }

    public bool DoAnchorWithSlab(Entity<ClockworkStructureComponent> ent, EntityUid used, EntityUid user)
    {
        var xform = _xformQuery.GetComponent(ent.Owner);
        if (xform.Anchored)
        {
            _transform.Unanchor(ent.Owner, xform);
            _audio.PlayPvs(new SoundPathSpecifier("/Audio/Items/deconstruct.ogg"), ent.Owner);
            _popup.PopupEntity(Loc.GetString("clockwork-structure-unanchored", ("structure", ent.Owner)), ent.Owner, user);
        }
        else
        {
            if (_transform.AnchorEntity((ent.Owner, xform)))
            {
                _audio.PlayPvs(new SoundPathSpecifier("/Audio/Items/deconstruct.ogg"), ent.Owner);
                _popup.PopupEntity(Loc.GetString("clockwork-structure-anchored", ("structure", ent.Owner)), ent.Owner, user);
            }
            else
            {
                _popup.PopupEntity(Loc.GetString("clockwork-structure-anchor-failed", ("structure", ent.Owner)), ent.Owner, user, PopupType.SmallCaution);
                return false;
            }
        }
        return true;
    }
}
