using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Salvage.Fulton;

namespace Content.Shared._Sunrise.Salvage.Fulton;

/// <summary>
/// Не даёт прицепить медицинский фултон к тому, кто в сознании: иначе им похищали бы людей и сбегали сами.
/// </summary>
public sealed partial class MedevacFultonSystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MedevacFultonComponent, AfterInteractEvent>(
            OnAfterInteract,
            before: [typeof(SharedFultonSystem)]);
    }

    private void OnAfterInteract(Entity<MedevacFultonComponent> ent, ref AfterInteractEvent args)
    {
        // Клик по маяку привязывает фултон, это дело общей системы.
        if (args.Handled || !args.CanReach || args.Target is not { } target || HasComp<FultonBeaconComponent>(target))
            return;

        LocId refusal;
        if (!_mobState.IsIncapacitated(target))
            refusal = "sunrise-medevac-fulton-conscious";
        else if (HasComp<FultonedComponent>(target))
            refusal = "sunrise-medevac-fulton-attached";
        else
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString(refusal), target, args.User);
    }
}
