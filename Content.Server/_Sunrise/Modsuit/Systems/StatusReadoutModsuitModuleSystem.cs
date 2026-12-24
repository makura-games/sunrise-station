using Content.Server._Sunrise.Modsuit.Components;
using Content.Server.Medical;
using Content.Shared._Sunrise.Modsuit.Components;
using Content.Shared._Sunrise.Modsuit.Systems;
using Content.Shared.MedicalScanner;
using Robust.Server.GameObjects;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Modsuit.Systems;

/// <summary>
/// Обновляет показания о здоровье владельца костюма, пока открыто окно модуля.
/// </summary>
public sealed partial class StatusReadoutModsuitModuleSystem : EntitySystem
{
    [Dependency] private HealthAnalyzerSystem _healthAnalyzer = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedModsuitSystem _modsuit = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StatusReadoutModsuitModuleComponent, BoundUIOpenedEvent>(OnUiOpened);
    }

    private void OnUiOpened(Entity<StatusReadoutModsuitModuleComponent> ent, ref BoundUIOpenedEvent args)
    {
        // Показания, отправленные в одном тике с открытием, клиент получит раньше самого окна и потеряет.
        ent.Comp.NextUpdate = _timing.CurTime + _timing.TickPeriod;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<StatusReadoutModsuitModuleComponent, ModsuitModuleComponent>();
        while (query.MoveNext(out var uid, out var readout, out var module))
        {
            if (_timing.CurTime < readout.NextUpdate || !_ui.IsUiOpen(uid, HealthAnalyzerUiKey.Key))
                continue;

            readout.NextUpdate = _timing.CurTime + readout.UpdateInterval;

            if (_modsuit.TryGetModsuit((uid, module), out var modsuit) && modsuit.Value.Comp.Wearer is { } wearer)
                _healthAnalyzer.UpdateScannedUser(uid, wearer, true);
        }
    }
}
