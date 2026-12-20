using Content.Shared.Atmos.Components;
using Content.Shared.SubFloor;
using Robust.Client.GameObjects;
using Depth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client.SubFloor;

public sealed partial class SubFloorHideSystem
{
    private bool _showVentPipe;

    [ViewVariables(VVAccess.ReadWrite)]
    public bool ShowVentPipe
    {
        get => _showVentPipe;
        set
        {
            if (_showVentPipe == value)
                return;
            _showVentPipe = value;
            UpdateAll();
        }
    }

    private bool IsVentPipeRevealed(EntityUid uid)
    {
        return ShowVentPipe && HasComp<PipeAppearanceComponent>(uid);
    }

    private void UpdateRevealedDrawDepth(Entity<SubFloorHideComponent> ent, SpriteComponent sprite,
        bool showVentPipe, bool scannerRevealed)
    {
        if (ShowAll || showVentPipe || scannerRevealed)
        {
            ent.Comp.OriginalDrawDepth ??= sprite.DrawDepth;
            var top = ShowAll || showVentPipe ? Depth.Overdoors : Depth.Puddles;
            _sprite.SetDrawDepth((ent.Owner, sprite), ent.Comp.OriginalDrawDepth.Value - (Depth.ThickPipe - (top + 1)));
        }
        else if (ent.Comp.OriginalDrawDepth is { } original)
        {
            _sprite.SetDrawDepth((ent.Owner, sprite), original);
            ent.Comp.OriginalDrawDepth = null;
        }
    }
}
