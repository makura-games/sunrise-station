using Content.Client._Sunrise.Modsuit.Systems;
using Content.Client.Stylesheets.Palette;
using Content.Client.UserInterface.Controls;
using Content.Shared._Sunrise.Modsuit;
using Content.Shared._Sunrise.Modsuit.Components;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._Sunrise.Modsuit.UI;

/// <summary>
/// Круговое меню, из которого владелец костюма включает и применяет модули.
/// </summary>
[UsedImplicitly]
public sealed class ModsuitQuickMenuBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private static readonly Color EnabledBackground = Palettes.Green.Element.WithAlpha(0.5f);
    private static readonly Color EnabledHoverBackground = Palettes.Green.HoveredElement.WithAlpha(0.5f);

    private SimpleRadialMenu? _menu;

    protected override void Open()
    {
        base.Open();

        _menu = this.CreateWindow<SimpleRadialMenu>();
        Update();
        _menu.OpenOverMouseScreenPosition();
    }

    public override void Update()
    {
        base.Update();

        if (_menu != null && EntMan.TryGetComponent<ModsuitComponent>(Owner, out var modsuit))
            _menu.SetButtons(GetOptions((Owner, modsuit)));
    }

    private List<RadialMenuOptionBase> GetOptions(Entity<ModsuitComponent> ent)
    {
        var options = new List<RadialMenuOptionBase>();

        foreach (var module in EntMan.System<ModsuitSystem>().GetModules(ent))
        {
            if (module.Comp.ModuleType == ModsuitModuleType.Passive)
                continue;

            options.Add(new RadialMenuActionOption<EntityUid>(ActivateModule, module)
            {
                Order = options.Count,
                IconSpecifier = RadialMenuIconSpecifier.With(module.Owner),
                ToolTip = Loc.GetString("modsuit-ui-module-name", ("module", module.Owner)),
                BackgroundColor = module.Comp.Enabled ? EnabledBackground : null,
                HoverBackgroundColor = module.Comp.Enabled ? EnabledHoverBackground : null,
            });
        }

        return options;
    }

    private void ActivateModule(EntityUid module)
    {
        SendPredictedMessage(new ModsuitActivateModuleMessage(EntMan.GetNetEntity(module)));
    }
}
