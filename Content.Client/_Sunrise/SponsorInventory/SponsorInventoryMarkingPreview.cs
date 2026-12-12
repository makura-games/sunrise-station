using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.SponsorInventory;

/// <summary>
/// Отметка на кукле подходящей расы, которая поворачивается, как в редакторе персонажа.
/// </summary>
public sealed partial class SponsorInventoryMarkingPreview : Control
{
    [Dependency] private IEntityManager _entity = default!;

    private readonly string _marking;
    private readonly SpriteView _view;
    private readonly Control? _fallback;
    private EntityUid? _dummy;
    private bool _pending;
    private float _time;

    /// <param name="fallback">Что показать, если ни одна кукла не принимает отметку.</param>
    public SponsorInventoryMarkingPreview(string marking, float size, float scale, Control? fallback)
    {
        IoCManager.InjectDependencies(this);

        _marking = marking;
        _fallback = fallback;
        SetSize = new Vector2(size, size);
        MouseFilter = MouseFilterMode.Ignore;

        _view = new SpriteView
        {
            SetSize = new Vector2(size, size),
            Scale = new Vector2(scale, scale),
            OverrideDirection = Direction.South,
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Ignore,
            Visible = false,
        };
        AddChild(_view);

        if (fallback == null)
            return;

        fallback.Visible = false;
        AddChild(fallback);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();

        // Куклу берём только в дереве интерфейса, чтобы ExitedTree гарантированно её отпустил.
        _pending = true;
        TryTakeDummy();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();

        _view.SetEntity(null);
        if (_dummy is { } dummy)
            _entity.System<SponsorInventoryMarkingDummySystem>().Release(_marking, dummy);

        _dummy = null;
        _pending = false;
        _time = 0f;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_pending)
            TryTakeDummy();

        if (_dummy == null)
            return;

        _time += args.DeltaSeconds;
        _view.OverrideDirection = SponsorInventoryMarkingDummySystem.GetDirection(_time);
    }

    private void TryTakeDummy()
    {
        var dummies = _entity.System<SponsorInventoryMarkingDummySystem>();
        if (dummies.TryAcquire(_marking, out var dummy, out var retryLater))
        {
            _dummy = dummy;
            _view.SetEntity(dummy);
        }
        else if (retryLater)
        {
            return;
        }

        _pending = false;
        _view.Visible = _dummy != null;
        _fallback?.Visible = _dummy == null;
    }
}
