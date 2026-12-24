using Content.Shared._Sunrise.CloudEmote;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client._Sunrise.CloudEmotes;

public sealed partial class CloudEmoteSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IEyeManager _eye = default!;

    private const float GapSize = 0.3f;

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = EntityQueryEnumerator<CloudEmoteActiveComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var active, out var sprite))
        {
            if (!Exists(active.Emote))
                continue;

            // Смещение вдоль оси камеры держит облачко над головой при любом повороте экрана.
            var height = _sprite.GetLocalBounds((uid, sprite)).Height;
            var offset = (-_eye.CurrentEye.Rotation).ToWorldVec() * -(height / 2 + GapSize);
            var (position, rotation) = _transform.GetWorldPositionRotation(uid);
            _transform.SetWorldPositionRotation(active.Emote.Value, position + offset, rotation);
        }
    }
}
