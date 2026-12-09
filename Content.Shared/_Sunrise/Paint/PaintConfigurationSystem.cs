namespace Content.Shared._Sunrise.Paint;

public sealed partial class PaintConfigurationSystem : EntitySystem
{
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
