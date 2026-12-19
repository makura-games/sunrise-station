using System.Numerics;
using Content.Shared._Sunrise.Structures.Flip;
using Robust.Client.GameObjects;

namespace Content.Client._Sunrise.Structures.Flip;

public sealed partial class CrushedAppearanceVisualSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private static readonly Vector2 ScaleFactor = new(1.4f, 0.4f);
    private static readonly Vector2 Offset = new(0f, -0.25f);
    private readonly Dictionary<EntityUid, VisualState> _states = new();

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(AnimationPlayerSystem));
        SubscribeLocalEvent<CrushedAppearanceComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnShutdown(Entity<CrushedAppearanceComponent> ent, ref ComponentShutdown args)
    {
        if (!_states.Remove(ent.Owner, out var state) || !TryComp<SpriteComponent>(ent, out var sprite))
            return;

        if (sprite.Scale == state.AppliedScale)
            _sprite.SetScale((ent.Owner, sprite), state.OriginalScale);
        if (sprite.Offset == state.AppliedOffset)
            _sprite.SetOffset((ent.Owner, sprite), state.OriginalOffset);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var query = EntityQueryEnumerator<CrushedAppearanceComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out _, out var sprite))
        {
            if (!_states.TryGetValue(uid, out var state))
            {
                state = new VisualState(sprite.Scale, sprite.Offset);
                _states.Add(uid, state);
            }
            else
            {
                if (sprite.Scale != state.AppliedScale)
                    state.OriginalScale = sprite.Scale;
                if (sprite.Offset != state.AppliedOffset)
                    state.OriginalOffset = sprite.Offset;
            }

            state.AppliedScale = state.OriginalScale * ScaleFactor;
            state.AppliedOffset = state.OriginalOffset + Offset;
            if (sprite.Scale != state.AppliedScale)
                _sprite.SetScale((uid, sprite), state.AppliedScale);
            if (sprite.Offset != state.AppliedOffset)
                _sprite.SetOffset((uid, sprite), state.AppliedOffset);
        }
    }

    private sealed class VisualState(Vector2 scale, Vector2 offset)
    {
        public Vector2 OriginalScale = scale;
        public Vector2 OriginalOffset = offset;
        public Vector2 AppliedScale = scale;
        public Vector2 AppliedOffset = offset;
    }
}
