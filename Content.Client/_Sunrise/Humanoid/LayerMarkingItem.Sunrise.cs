using Content.Client._Sunrise.UserInterface.Controls;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Utility;

// ReSharper disable once CheckNamespace
namespace Content.Client.Humanoid;

public sealed partial class LayerMarkingItem
{
    private List<MarkingEffectSelectorSliders>? _sunriseEffectSliders;
    private bool _updatingSunriseEffectFromUi;
    
    /// <summary>
    /// Пытается сформировать текстуры превью маркировки с разворотом в профиль для хвостов.
    /// </summary>
    /// <param name="textures">Список результирующих текстур для отображения в UI.</param>
    /// <returns>Возвращает true, если для текущей маркировки применено кастомное превью.</returns>
    public bool TryGetSunriseMarkingTextures(out List<Texture> textures)
    {
        textures = [];

        if (_layer != HumanoidVisualLayers.Tail)
            return false;

        foreach (var layer in _markingPrototype.Sprites)
        {
            if (layer is SpriteSpecifier.Rsi rsiSpecifier)
            {
                var rsi = _sprite.RsiStateLike(rsiSpecifier);
                var direction = rsi.RsiDirections != RsiDirectionType.Dir1
                    ? RsiDirection.East
                    : RsiDirection.South;
                textures.Add(rsi.GetFrame(direction, 0));
            }
            else
            {
                textures.Add(_sprite.Frame0(layer));
            }
        }

        return true;
    }

    public void UpdateSunriseColorSelectors(Marking marking)
    {
        if (_updatingSunriseEffectFromUi)
            return;

        if (!ColorsContainer.Visible)
            return;

        if (_sunriseEffectSliders is not { } sliders)
            return;

        for (var i = 0; i < sliders.Count && i < marking.MarkingColors.Count; i++)
        {
            sliders[i].SetEffect(marking.GetMarkingEffectOrDefault(i));
        }
    }

    public bool TryCreateSunriseColorSelectors(Marking marking)
    {
        if (_sunriseEffectSliders is not null)
        {
            UpdateSunriseColorSelectors(marking);
            return true;
        }

        _sunriseEffectSliders = [];

        for (var i = 0; i < _markingPrototype.Sprites.Count; i++)
        {
            var container = new BoxContainer
            {
                Orientation = LayoutOrientation.Vertical,
                HorizontalExpand = true,
            };

            var selector = new MarkingEffectSelectorSliders(marking.GetMarkingEffectOrDefault(i))
            {
                HorizontalExpand = true,
            };

            var label = _markingPrototype.Sprites[i] switch
            {
                SpriteSpecifier.Rsi rsi => Loc.GetString($"marking-{_markingPrototype.ID}-{rsi.RsiState}"),
                SpriteSpecifier.Texture texture => Loc.GetString($"marking-{_markingPrototype.ID}-{texture.TexturePath.Filename}"),
                _ => throw new InvalidOperationException("SpriteSpecifier not of known type"),
            };

            container.AddChild(new Label { Text = label });
            container.AddChild(selector);
            ColorsContainer.AddChild(container);
            _sunriseEffectSliders.Add(selector);

            var colorIndex = i;
            selector.OnColorChanged += effect =>
            {
                _updatingSunriseEffectFromUi = true;
                try
                {
                    _markingsModel.TrySetMarkingEffect(_organ, _layer, _markingPrototype.ID, colorIndex, effect);
                }
                finally
                {
                    _updatingSunriseEffectFromUi = false;
                }
            };
        }

        return true;
    }
}
