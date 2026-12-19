using Content.Shared._Sunrise.Popups;
using Content.Shared.Damage.Prototypes;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.HealthAnalyzer.UI;

public sealed partial class HealthAnalyzerControl
{
    private const int DamageIconColumnWidth = 30;
    private const int DamageTypeIconSize = 16;

    private SunriseFloatingPopupStyleSystem? _popupStyles;

    private BoxContainer CreateDamageTypeRow(ProtoId<DamageTypePrototype> type, string text)
    {
        _popupStyles ??= _entityManager.System<SunriseFloatingPopupStyleSystem>();
        var style = _popupStyles.GetDamageStyle(type);
        Control icon = style.Icon == null
            ? new Label
            {
                Text = "·",
                Align = Label.AlignMode.Center,
            }
            : new TextureRect
            {
                SetHeight = DamageTypeIconSize,
                Texture = _spriteSystem.Frame0(style.Icon),
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
            };

        icon.SetWidth = DamageIconColumnWidth;
        icon.VerticalAlignment = VAlignment.Center;
        return new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            Children =
            {
                icon,
                CreateDiagnosticItemLabel(text),
            },
        };
    }
}
