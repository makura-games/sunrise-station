using Content.Client.Items;
using Content.Shared._Sunrise.Photography;

namespace Content.Client._Sunrise.Photography;

/// <summary>
/// Подключает панель статуса оставшихся кадров для полароида.
/// </summary>
public sealed class SunriseInstantCameraSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        Subs.ItemStatus<SunriseInstantCameraComponent>(entity => new SunriseInstantCameraStatusControl(entity));
    }
}
