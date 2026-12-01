using Content.Server.Popups;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._Sunrise.Xenobiology.Potions;
using Content.Shared.Clothing.Components;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Interaction;

namespace Content.Server._Sunrise.Xenobiology.Potions;

public sealed partial class SlimeFireproofPotionSystem : EntitySystem
{
    [Dependency] private EntityManager _entityManager = default!;
    [Dependency] private TemperatureSystem _temperatureSystem = default!;
    [Dependency] private FireProtectionSystem _fireProtectionSystem = default!;
    [Dependency] private PopupSystem _popupSystem = default!;
    
    
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SlimeFireproofPotionComponent, AfterInteractEvent>(OnAfterInteract);
    }

    private void OnAfterInteract(Entity<SlimeFireproofPotionComponent> ent, ref AfterInteractEvent args)
    {
        if (!args.Target.HasValue || !args.CanReach) return;
        args.Handled = true;
        if (TryDo(ent, args.Target.Value, args.User, args.Used))
            return;
    }

    private bool TryDo(Entity<SlimeFireproofPotionComponent> potion, EntityUid target, EntityUid user, EntityUid used)
    {
        if (!CanDo(target))
        {
            _popupSystem.PopupEntity(Loc.GetString("slime-fireproof-potion-already-max"), user, user);
            return false;
        }

        var temperatureProtectionComponent = _entityManager.EnsureComponent<TemperatureProtectionComponent>(target);
        if (temperatureProtectionComponent.Coefficient > 0.0F)
            _temperatureSystem.SetHeatProtection(temperatureProtectionComponent, 0.0F);

        var fireProtectionComponent = _entityManager.EnsureComponent<FireProtectionComponent>(target);
        if (fireProtectionComponent.Reduction < 1.0F)
            _fireProtectionSystem.SetFireProtection(fireProtectionComponent, 1.0F);
        potion.Comp.RemainingUses--;
        Dirty(potion);
        _popupSystem.PopupEntity(Loc.GetString("slime-fireproof-potion-applied", ("uses", potion.Comp.RemainingUses)), user, user);
        if (potion.Comp.RemainingUses <= 0)
            PredictedQueueDel(used);
        return true;
    }

    private bool CanDo(EntityUid target) =>
        (!TryComp<TemperatureProtectionComponent>(target, out var temperature) || temperature.Coefficient > 0.0F) ||
        (!TryComp<FireProtectionComponent>(target, out var fire) || fire.Reduction < 1.0F);
}
