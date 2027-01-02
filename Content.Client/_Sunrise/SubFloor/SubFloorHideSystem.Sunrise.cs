using Content.Shared.Atmos.Components;
using Content.Shared.SubFloor;
using Robust.Client.GameObjects;
using Depth = Content.Shared.DrawDepth.DrawDepth;

// ReSharper disable once CheckNamespace
namespace Content.Client.SubFloor;

public sealed partial class SubFloorHideSystem
{
    private readonly HashSet<EntityUid> _ventPipes = new();
    private bool _showVentPipe;

    /// <summary>В режиме вентиляции показывать только связанную сеть пассажира.</summary>
    [ViewVariables]
    public bool ShowVentPipe
    {
        get => _showVentPipe;
        set
        {
            if (_showVentPipe == value)
                return;
            _showVentPipe = value;
            _ventPipes.Clear();
            UpdateAll();
        }
    }

    /// <summary>Обновляет спрайты только при подключении трубы к сети или отсоединении от неё.</summary>
    internal void UpdateVentPipes(HashSet<EntityUid> network)
    {
        if (_ventPipes.SetEquals(network))
            return;

        _ventPipes.SymmetricExceptWith(network);
        foreach (var uid in _ventPipes)
        {
            if (TryComp<AppearanceComponent>(uid, out var appearance))
                _appearance.QueueUpdate(uid, appearance);
        }

        _ventPipes.Clear();
        _ventPipes.UnionWith(network);
    }

    [SubscribeLocalEvent]
    private void OnPipeAnchorChanged(Entity<PipeAppearanceComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (ShowVentPipe && TryComp<AppearanceComponent>(ent, out var appearance))
            _appearance.QueueUpdate(ent, appearance);
    }

    private bool IsRevealed(EntityUid uid, bool covered, bool scannerRevealed, out bool showVentPipe)
    {
        var filter = ShowVentPipe && HasComp<PipeAppearanceComponent>(uid) && Transform(uid).Anchored;
        showVentPipe = filter && _ventPipes.Contains(uid);
        return ShowAll || scannerRevealed || (filter ? showVentPipe : !covered);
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
