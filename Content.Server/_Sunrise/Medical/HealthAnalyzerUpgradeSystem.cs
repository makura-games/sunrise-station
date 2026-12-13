using Content.Server._Sunrise.Medical.Components;
using Content.Server.CartridgeLoader.Cartridges;
using Content.Server.Medical;
using Content.Server.Medical.Components;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;

namespace Content.Server._Sunrise.Medical;

/// <summary>
/// Система установки модуля химического анализа крови на ручные анализаторы здоровья и картриджи MedTek.
/// </summary>
public sealed class HealthAnalyzerUpgradeSystem : EntitySystem
{
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly HealthAnalyzerSystem _healthAnalyzer = default!;
    [Dependency] private readonly MedTekCartridgeSystem _medTekSystem = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HealthAnalyzerUpgradeComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<HealthAnalyzerComponent, ExaminedEvent>(OnAnalyzerExamined);
        SubscribeLocalEvent<BloodstreamCartridgeUpgradeComponent, ExaminedEvent>(OnCartridgeExamined);
    }

    /// <summary>
    /// Обрабатывает применение модуля улучшения на ручной анализатор здоровья, картридж MedTek или КПК с картриджем.
    /// </summary>
    private void OnAfterInteract(Entity<HealthAnalyzerUpgradeComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        // Вариант 1 и 2: картридж MedTek или КПК с установленным картриджем MedTek
        _medTekSystem.TryUpgradeMedTek(target, out var foundCartridge, out var upgradedCartridge);
        if (foundCartridge)
        {
            args.Handled = true;
            if (!upgradedCartridge)
            {
                _popup.PopupEntity(Loc.GetString("health-analyzer-upgrade-already-installed"), target, args.User);
                return;
            }

            CompleteUpgrade(ent, target, args.User);
            return;
        }

        // Вариант 3: ручной анализатор здоровья (HandheldHealthAnalyzer)
        if (TryComp<HealthAnalyzerComponent>(target, out var analyzer))
        {
            args.Handled = true;
            if (analyzer.ShowReagents)
            {
                _popup.PopupEntity(Loc.GetString("health-analyzer-upgrade-already-installed"), target, args.User);
                return;
            }

            _healthAnalyzer.SetShowReagents(target, true, analyzer);
            CompleteUpgrade(ent, target, args.User);
        }
    }

    /// <summary>
    /// Завершает улучшение устройства: проигрывает звук, показывает уведомление и удаляет использованный модуль.
    /// </summary>
    private void CompleteUpgrade(Entity<HealthAnalyzerUpgradeComponent> upgrade, EntityUid target, EntityUid user)
    {
        _audio.PlayPvs(upgrade.Comp.UpgradeSound, target);
        _popup.PopupEntity(Loc.GetString("health-analyzer-upgrade-success"), target, user);
        QueueDel(upgrade.Owner);
    }

    /// <summary>
    /// Отображает при осмотре анализатора здоровья или КПК наличие установленного модуля химического анализа.
    /// </summary>
    private void OnAnalyzerExamined(Entity<HealthAnalyzerComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.ShowReagents)
            args.PushMarkup(Loc.GetString("health-analyzer-upgrade-examined"));
    }

    /// <summary>
    /// Отображает при осмотре улучшенного картриджа MedTek наличие функции химического анализа крови.
    /// </summary>
    private void OnCartridgeExamined(Entity<BloodstreamCartridgeUpgradeComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("health-analyzer-upgrade-examined"));
    }
}
