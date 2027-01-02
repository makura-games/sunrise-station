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
public sealed partial class HealthAnalyzerUpgradeSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private HealthAnalyzerSystem _healthAnalyzer = default!;
    [Dependency] private MedTekCartridgeSystem _medTekSystem = default!;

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

        if (TryUpgrade(ent, target, args.User))
            args.Handled = true;
    }

    /// <summary>
    /// Проверяет, совместима ли цель с модулем улучшения и доступно ли для неё улучшение.
    /// </summary>
    /// <param name="target">Целевая сущность (анализатор, картридж или КПК).</param>
    /// <param name="isCompatible">True, если цель является поддерживаемым типом устройства.</param>
    /// <param name="alreadyInstalled">True, если улучшение уже установлено на цели.</param>
    /// <returns>True, если цель можно улучшить.</returns>
    public bool CanUpgrade(EntityUid target, out bool isCompatible, out bool alreadyInstalled)
    {
        isCompatible = false;
        alreadyInstalled = false;

        if (_medTekSystem.CanUpgradeMedTek(target, out var foundCartridge))
        {
            isCompatible = true;
            return true;
        }

        if (foundCartridge)
        {
            isCompatible = true;
            alreadyInstalled = true;
            return false;
        }

        if (TryComp<HealthAnalyzerComponent>(target, out var analyzer))
        {
            isCompatible = true;
            alreadyInstalled = analyzer.ShowReagents;
            return !analyzer.ShowReagents;
        }

        return false;
    }

    /// <summary>
    /// Пытается применить модуль улучшения на целевое устройство с выводом уведомлений игроку.
    /// </summary>
    /// <param name="upgrade">Сущность модуля улучшения.</param>
    /// <param name="target">Целевая сущность (анализатор, картридж или КПК).</param>
    /// <param name="user">Сущность игрока, выполняющего действие.</param>
    /// <returns>True, если цель совместима с модулем (в том числе если улучшение уже было установлено).</returns>
    public bool TryUpgrade(Entity<HealthAnalyzerUpgradeComponent> upgrade, EntityUid target, EntityUid user)
    {
        if (!CanUpgrade(target, out var isCompatible, out var alreadyInstalled))
        {
            if (isCompatible && alreadyInstalled)
            {
                _popup.PopupEntity(Loc.GetString("health-analyzer-upgrade-already-installed"), target, user);
                return true;
            }

            return false;
        }

        DoUpgrade(upgrade, target, user);
        return true;
    }

    /// <summary>
    /// Выполняет установку модуля улучшения на устройство, проигрывает звук, выводит попап и удаляет использованный чип.
    /// </summary>
    /// <param name="upgrade">Сущность модуля улучшения.</param>
    /// <param name="target">Целевая сущность (анализатор, картридж или КПК).</param>
    /// <param name="user">Сущность игрока, выполняющего действие.</param>
    public void DoUpgrade(Entity<HealthAnalyzerUpgradeComponent> upgrade, EntityUid target, EntityUid user)
    {
        var feedbackTarget = target;

        if (_medTekSystem.CanUpgradeMedTek(target, out _))
        {
            feedbackTarget = _medTekSystem.DoUpgradeMedTek(target, user);
        }
        else if (TryComp<HealthAnalyzerComponent>(target, out var analyzer))
        {
            _healthAnalyzer.SetShowReagents(target, true, analyzer);
        }

        _audio.PlayPvs(upgrade.Comp.UpgradeSound, feedbackTarget);
        _popup.PopupEntity(Loc.GetString("health-analyzer-upgrade-success"), feedbackTarget, user);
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
