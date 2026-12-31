using Content.Server.Salvage.Magnet;
using Content.Shared.Salvage.Expeditions;
using Content.Shared.Salvage.Magnet;

// ReSharper disable once CheckNamespace
namespace Content.Server.Salvage;

public sealed partial class SalvageSystem
{
    // Обновление станционных данных консолей после присоединения купленного шаттла к станции.

    [SubscribeLocalEvent]
    private void OnStationExpeditionUiOpened(Entity<SalvageExpeditionConsoleComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (args.UiKey is not SalvageConsoleUiKey.Expedition)
            return;

        UpdateConsole(ent);
    }

    [SubscribeLocalEvent]
    private void OnStationMagnetUiOpened(Entity<SalvageMagnetComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (args.UiKey is not SalvageMagnetUiKey.Key || IsLocalMagnet(ent.Owner))
            return;

        UpdateMagnetUI(ent, Transform(ent));
    }
}
