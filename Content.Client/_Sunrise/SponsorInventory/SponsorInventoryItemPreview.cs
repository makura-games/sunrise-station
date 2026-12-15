using System.Numerics;
using Content.Client.Stylesheets;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Sunrise.SponsorInventory;

/// <summary>
/// Изображение предмета каталога: сущность, отметка на кукле, слои спрайтов или подпись, когда показать нечего.
/// </summary>
public sealed class SponsorInventoryItemPreview : Control
{
    /// <param name="placeholder">Подпись для предмета без изображения, например голоса.</param>
    /// <param name="entityScale">Масштаб сущности; на слои спрайтов не действует, они вписываются в квадрат.</param>
    public SponsorInventoryItemPreview(
        SponsorInventoryItemVisual visual,
        string placeholder,
        float size,
        float entityScale)
    {
        SetSize = new Vector2(size, size);
        HorizontalAlignment = HAlignment.Center;
        VerticalAlignment = VAlignment.Center;
        MouseFilter = MouseFilterMode.Ignore;

        if (visual.EntityPrototype != null)
        {
            var view = new EntityPrototypeView
            {
                SetSize = new Vector2(size, size),
                Scale = new Vector2(entityScale, entityScale),
                OverrideDirection = Direction.South,
                HorizontalAlignment = HAlignment.Center,
                VerticalAlignment = VAlignment.Center,
                MouseFilter = MouseFilterMode.Ignore,
            };
            view.SetPrototype(visual.EntityPrototype);
            AddChild(view);
            return;
        }

        if (visual.Sprites.Count > 0)
        {
            var layers = CreateSpriteLayers(visual, size);

            // Голые слои отметки без тела часто ничего не говорят, поэтому показываем её на кукле.
            AddChild(visual.Marking != null
                ? new SponsorInventoryMarkingPreview(visual.Marking, size, entityScale, layers)
                : layers);
            return;
        }

        AddChild(new Label
        {
            Text = placeholder,
            Align = Label.AlignMode.Center,
            VAlign = Label.VAlignMode.Center,
            ClipText = true,
            MaxWidth = size,
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            StyleClasses = { StyleClass.LabelSubText },
        });
    }

    private static Control CreateSpriteLayers(SponsorInventoryItemVisual visual, float size)
    {
        var sprite = IoCManager.Resolve<IEntityManager>().System<SpriteSystem>();
        var layers = new Control
        {
            SetSize = new Vector2(size, size),
            MouseFilter = MouseFilterMode.Ignore,
        };

        foreach (var specifier in visual.Sprites)
        {
            layers.AddChild(new TextureRect
            {
                SetSize = new Vector2(size, size),
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
                Texture = sprite.Frame0(specifier),
                ModulateSelfOverride = visual.Color,
                MouseFilter = MouseFilterMode.Ignore,
            });
        }

        return layers;
    }
}
