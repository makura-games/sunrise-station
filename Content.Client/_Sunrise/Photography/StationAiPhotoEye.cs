using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client._Sunrise.Photography;

/// <summary>Прицел принадлежит самому глазу. В видоискателе он не должен закрывать центр кадра.</summary>
internal sealed class StationAiPhotoEye : Robust.Shared.Graphics.Eye
{
    public EntityUid Target;

    public void Render(IClydeViewport viewport, IEntityManager entities)
    {
        if (!entities.TryGetComponent<SpriteComponent>(Target, out var sprite))
        {
            viewport.Render();
            return;
        }

        var sprites = entities.System<SpriteSystem>();
        var color = sprite.Color;
        try
        {
            sprites.SetColor((Target, sprite), Color.Transparent);
            viewport.Render();
        }
        finally
        {
            sprites.SetColor((Target, sprite), color);
        }
    }
}
