using Content.Shared._Sunrise.Xenobiology;
using Content.Shared.Blocking.Components;
using Content.Shared.Clothing;
using Content.Shared.Clothing.Components;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Popups;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;

namespace Content.Server._Sunrise.Xenobiology;

public sealed partial class SlimeRedGelSystem : EntitySystem
{
    [Dependency] private ClothingSpeedModifierSystem _clothingSpeed = default!;
    [Dependency] private HeldSpeedModifierSystem _heldSpeed = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SlimeRedGelComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<SlimeRedGelCoatedComponent, ExaminedEvent>(OnExamined);
    }

    private void OnAfterInteract(Entity<SlimeRedGelComponent> gel, ref AfterInteractEvent args)
    {
        if (args.Handled || args.Target is not { } target || !args.CanReach)
            return;

        args.Handled = true;
        if (TryApply(target, args.User))
            PredictedQueueDel(args.Used);
    }

    private bool TryApply(EntityUid target, EntityUid user)
    {
        if (HasComp<GunComponent>(target) || HasComp<MeleeWeaponComponent>(target))
        {
            _popup.PopupEntity(Loc.GetString("slime-red-gel-not-equipment"), target, user);
            return false;
        }

        if (!HasComp<ClothingComponent>(target) && !HasComp<BlockingComponent>(target))
        {
            _popup.PopupEntity(Loc.GetString("slime-red-gel-not-equipment"), target, user);
            return false;
        }

        if (HasComp<SlimeRedGelCoatedComponent>(target))
        {
            _popup.PopupEntity(Loc.GetString("slime-red-gel-already-coated"), target, user);
            return false;
        }

        if (TryComp<ClothingSpeedModifierComponent>(target, out var clothingSpeed))
        {
            _clothingSpeed.SetModifiers(
                (target, clothingSpeed),
                MathF.Max(1f, clothingSpeed.WalkModifier),
                MathF.Max(1f, clothingSpeed.SprintModifier));
        }

        if (TryComp<HeldSpeedModifierComponent>(target, out var heldSpeed))
        {
            _heldSpeed.SetModifiers(
                (target, heldSpeed),
                MathF.Max(1f, heldSpeed.WalkModifier),
                MathF.Max(1f, heldSpeed.SprintModifier));
        }

        EnsureComp<SlimeRedGelCoatedComponent>(target);
        _popup.PopupEntity(Loc.GetString("slime-red-gel-applied"), target, user);
        return true;
    }

    private void OnExamined(Entity<SlimeRedGelCoatedComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString("slime-red-gel-coated"));
    }
}
