using Robust.Client.GameObjects;
using Robust.Client.UserInterface.Controls;

// ReSharper disable once CheckNamespace
namespace Content.Client.UserInterface.Controls;

public abstract partial class SlotControl
{
    [Dependency] private IEntitySystemManager _entitySystems = default!;
    private SpriteSystem? _spriteSystem;
    private bool _fadePrototype;
    private EntityUid? _prototypeColorEntity;
    private Color _prototypeBaseColor;

    private void ApplyPrototypeFade()
    {
        if (ProtoView.Entity is not { } ent)
            return;

        if (_prototypeColorEntity != ent.Owner)
        {
            _prototypeColorEntity = ent.Owner;
            _prototypeBaseColor = ent.Comp1.Color;
        }

        _spriteSystem ??= _entitySystems.GetEntitySystem<SpriteSystem>();
        _spriteSystem.SetColor((ent.Owner, ent.Comp1), _fadePrototype ? Color.DarkGray.WithAlpha(0.65f) : _prototypeBaseColor);
    }

    private sealed class SlotPrototypeView : EntityPrototypeView
    {
        public event Action? PrototypeUpdated;

        protected override void EnteredTree()
        {
            base.EnteredTree();
            PrototypeUpdated?.Invoke();
        }
    }
}
