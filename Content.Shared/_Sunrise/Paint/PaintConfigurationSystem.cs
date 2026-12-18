using Content.Shared.Interaction.Events;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;

namespace Content.Shared._Sunrise.Paint;

public sealed partial class PaintConfigurationSystem : EntitySystem
{
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    [SubscribeLocalEvent(after: [typeof(OpenableSystem)])]
    private void OnUseInHand(Entity<PaintComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !TryComp<OpenableComponent>(ent.Owner, out var openable) || !openable.Opened)
            return;

        args.Handled = _ui.TryToggleUi(ent.Owner, PaintUiKey.Key, args.User);
    }

    [SubscribeLocalEvent]
    private void OnSetColor(EntityUid uid, PaintComponent comp, PaintSetColorMessage args)
    {
        if (!args.UiKey.Equals(PaintUiKey.Key))
            return;

        TrySetColor(uid, comp, args.Color);
    }

    public bool TrySetColor(EntityUid uid, PaintComponent comp, Color color)
    {
        if (!CanSetColor(color))
            return false;

        color = color.WithAlpha(1f);
        if (comp.Color == color)
            return true;

        comp.Color = color;
        Dirty(uid, comp);
        return true;
    }

    public static bool CanSetColor(Color color)
    {
        return color.R is >= 0f and <= 1f
            && color.G is >= 0f and <= 1f
            && color.B is >= 0f and <= 1f;
    }
}
