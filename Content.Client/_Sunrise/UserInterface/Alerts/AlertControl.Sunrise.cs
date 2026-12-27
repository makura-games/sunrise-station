using Content.Client.Actions.UI;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Shared.Utility;

namespace Content.Client.UserInterface.Systems.Alerts.Controls;

public sealed partial class AlertControl
{
    /// <summary>
    /// Возвращает true, если на алерт уже установлена подмена.
    /// </summary>
    public bool HasSunriseOverride => _sunriseIconOverride != null;
    private SpriteSpecifier? _sunriseIconOverride;
    private string? _sunriseNameOverride;
    private string? _sunriseDescOverride;

    /// <summary>
    /// Устанавливает временную подмену иконки, названия и описания алерта на клиенте.
    /// Передайте null для сброса к стандартным значениям прототипа.
    /// </summary>
    public void SetSunriseAlertOverride(SpriteSpecifier? iconOverride, string? nameOverride = null, string? descOverride = null)
    {
        var changed = _sunriseIconOverride != iconOverride ||
                      _sunriseNameOverride != nameOverride ||
                      _sunriseDescOverride != descOverride;

        _sunriseIconOverride = iconOverride;
        _sunriseNameOverride = nameOverride;
        _sunriseDescOverride = descOverride;

        if (changed)
            SuppliedTooltip?.Orphan();

        if (!_entityManager.TryGetComponent<SpriteComponent>(_spriteViewEntity, out var sprite))
            return;

        if (_sprite.LayerMapTryGet((_spriteViewEntity, sprite), AlertVisualLayers.Base, out var layer, false))
            _sprite.LayerSetSprite((_spriteViewEntity, sprite), layer, GetSunriseAlertIcon());
    }

    private SpriteSpecifier GetSunriseAlertIcon()
    {
        return _sunriseIconOverride ?? Alert.GetIcon(_severity);
    }

    private Control? TrySupplySunriseTooltip()
    {
        var loc = IoCManager.Resolve<ILocalizationManager>();
        var hasSeverityName = loc.TryGetString($"{Alert.Name}-{_severity}", out var severityName);
        var hasSeverityDesc = loc.TryGetString($"{Alert.Description}-{_severity}", out var severityDesc);

        if (_sunriseIconOverride == null &&
            _sunriseNameOverride == null &&
            _sunriseDescOverride == null &&
            !hasSeverityName &&
            !hasSeverityDesc)
        {
            return null;
        }

        var title = _sunriseNameOverride ?? (hasSeverityName && severityName != null ? severityName : loc.GetString(Alert.Name));
        var desc = _sunriseDescOverride ?? (hasSeverityDesc && severityDesc != null ? severityDesc : loc.GetString(Alert.Description));

        return new ActionAlertTooltip(
            FormattedMessage.FromMarkupPermissive(title),
            FormattedMessage.FromMarkupPermissive(desc))
        {
            Cooldown = Cooldown
        };
    }
}
