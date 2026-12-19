using Content.Shared.Interaction.Events;
using Content.Shared.UserInterface;

namespace Content.Shared._Sunrise.Photography;

/// <summary>
/// Отключает применение UseDelay при открытии интерфейса полароида из руки, чтобы не блокировать вспышку.
/// </summary>
public sealed class SharedSunriseInstantCameraSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SunriseInstantCameraComponent, UseInHandEvent>(OnUseInHand, after: [typeof(ActivatableUISystem)]);
    }

    private void OnUseInHand(Entity<SunriseInstantCameraComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            args.ApplyDelay = false;
    }
}
