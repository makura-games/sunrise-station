using Content.Client.Actions.UI;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Shared.Utility;

namespace Content.Client.UserInterface.Systems.Alerts.Controls;

public sealed partial class AlertControl
{
    private SpriteSpecifier? _sunriseIconOverride;
    private string? _sunriseNameOverride;
    private string? _sunriseDescOverride;

    /// <summary>
    /// Устанавливает временную подмену иконки, названия и описания алерта на клиенте.
    /// Передайте null для сброса к стандартным значениям прототипа.
    /// </summary>
    public void SetSunriseAlertOverride(SpriteSpecifier? iconOverride, string? nameOverride = null, string? descOverride = null)
    {
        _sunriseIconOverride = iconOverride;
        _sunriseNameOverride = nameOverride;
        _sunriseDescOverride = descOverride;

        // Сбрасываем кэш тултипа у контрола
        TooltipSupplier = null;
        TooltipSupplier = SupplyTooltip;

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
        if (_sunriseIconOverride == null && _sunriseNameOverride == null && _sunriseDescOverride == null)
            return null;

        var title = _sunriseNameOverride ?? Loc.GetString(Alert.Name);
        var desc = _sunriseDescOverride ?? Loc.GetString(Alert.Description);

        return new ActionAlertTooltip(
            FormattedMessage.FromMarkupPermissive(title),
            FormattedMessage.FromMarkupPermissive(desc))
        {
            Cooldown = Cooldown
        };
    }
}
