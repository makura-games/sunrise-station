using Content.Server._Sunrise.Medical.Components; // Sunrise edit - компонент улучшения картриджа
using Content.Server.Medical; // Sunrise edit - система анализатора здоровья
using Content.Server.Medical.Components;
using Content.Shared.CartridgeLoader;

namespace Content.Server.CartridgeLoader.Cartridges;

public sealed partial class MedTekCartridgeSystem : EntitySystem
{
    [Dependency] private CartridgeLoaderSystem _cartridgeLoaderSystem = default!;
    [Dependency] private HealthAnalyzerSystem _healthAnalyzer = default!; // Sunrise edit - зависимость для настройки анализатора

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MedTekCartridgeComponent, CartridgeAddedEvent>(OnCartridgeAdded);
        SubscribeLocalEvent<MedTekCartridgeComponent, CartridgeRemovedEvent>(OnCartridgeRemoved);
    }

    private void OnCartridgeAdded(Entity<MedTekCartridgeComponent> ent, ref CartridgeAddedEvent args)
    {
        var analyzer = EnsureComp<HealthAnalyzerComponent>(args.Loader); // Sunrise edit - получить компонент анализатора
        var hasUpgrade = HasComp<BloodstreamCartridgeUpgradeComponent>(ent); // Sunrise edit - проверить наличие улучшения на картридже
        _healthAnalyzer.SetShowReagents(args.Loader, hasUpgrade, analyzer); // Sunrise edit - включить или выключить анализ реагентов
    }

    private void OnCartridgeRemoved(Entity<MedTekCartridgeComponent> ent, ref CartridgeRemovedEvent args)
    {
        // only remove when the program itself is removed
        if (!_cartridgeLoaderSystem.HasProgram<MedTekCartridgeComponent>(args.Loader.AsNullable()))
        {
            RemComp<HealthAnalyzerComponent>(args.Loader);
        }
    }
}
