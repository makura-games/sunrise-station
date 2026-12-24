using Content.Client._Sunrise.Modsuit.Overlays;
using Content.Shared._Sunrise.Modsuit;
using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Robust.Client.Graphics;

namespace Content.Client._Sunrise.Modsuit.Systems;

/// <summary>
/// Показывает владельцу костюма отметки, которые прислал сонар.
/// </summary>
public sealed partial class SonarModsuitModuleSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlay = default!;

    private ModsuitSonarOverlay _sonarOverlay = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<ModsuitSonarPingEvent>(OnSonarPing);

        _sonarOverlay = new ModsuitSonarOverlay();
        _overlay.AddOverlay(_sonarOverlay);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _overlay.RemoveOverlay(_sonarOverlay);
    }

    private void OnSonarPing(ModsuitSonarPingEvent args)
    {
        if (!TryComp<SonarModsuitModuleComponent>(GetEntity(args.Module), out var sonar))
            return;

        foreach (var target in args.Targets)
        {
            _sonarOverlay.AddMark(GetCoordinates(target), sonar.Color, sonar.MarkRadius, sonar.Duration);
        }
    }
}
