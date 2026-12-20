using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Shared._Sunrise.Messenger;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Messenger;

/// <summary>
/// RichText tag for displaying messenger emojis.
/// Only allows emojis from prototypes to prevent arbitrary texture usage.
/// </summary>
public sealed partial class EmojiTag : IMarkupTagHandler
{
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IEntitySystemManager _entitySystemManager = default!;

    private static SpriteSystem? _spriteSystem;

    public string Name => "emoji";

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        control = null;

        if (!node.Attributes.TryGetValue("id", out var rawId) || !rawId.TryGetString(out var emojiId))
            return false;

        if (!_prototypeManager.TryIndex<EmojiPrototype>(emojiId, out var emoji))
            return false;

        try
        {
            var spriteSpec = new SpriteSpecifier.Rsi(new ResPath(emoji.SpritePath), emoji.SpriteState);

            _spriteSystem ??= _entitySystemManager.GetEntitySystem<SpriteSystem>();
            var state = _spriteSystem.RsiStateLike(spriteSpec);

            Vector2 layoutSize;
            Vector2 visualSize;

            if (node.Attributes.TryGetValue("size", out var sizeParameter) &&
                sizeParameter.LongValue is { } explicitSize &&
                explicitSize > 0)
            {
                var clamped = (int) Math.Clamp(explicitSize, 12, 128);
                layoutSize = new Vector2(clamped, clamped);
                visualSize = layoutSize;
            }
            else
            {
                layoutSize = emoji.LayoutSize;
                visualSize = emoji.VisualSize ?? emoji.LayoutSize;
            }

            Control visual;
            if (state.IsAnimated)
            {
                var animatedRect = new AnimatedTextureRect
                {
                    MinSize = visualSize,
                    MaxSize = visualSize,
                    HorizontalAlignment = Control.HAlignment.Stretch,
                    VerticalAlignment = Control.VAlignment.Stretch,
                };
                animatedRect.SetFromSpriteSpecifier(spriteSpec);
                animatedRect.DisplayRect.HorizontalExpand = true;
                animatedRect.DisplayRect.VerticalExpand = true;
                animatedRect.DisplayRect.Stretch = TextureRect.StretchMode.KeepAspectCentered;
                visual = animatedRect;
            }
            else
            {
                var texture = _spriteSystem.Frame0(spriteSpec);
                visual = new TextureRect
                {
                    Texture = texture,
                    MinSize = visualSize,
                    MaxSize = visualSize,
                    Stretch = TextureRect.StretchMode.KeepAspectCentered,
                };
            }

            control = layoutSize == visualSize
                ? visual
                : new InlineEmojiControl(visual, layoutSize, visualSize);

            return true;
        }
        catch
        {
            return false;
        }
    }

    private sealed class InlineEmojiControl : Control
    {
        private readonly Control _visual;
        private readonly Vector2 _layoutSize;
        private readonly Vector2 _visualSize;

        public InlineEmojiControl(Control visual, Vector2 layoutSize, Vector2 visualSize)
        {
            _visual = visual;
            _layoutSize = layoutSize;
            _visualSize = visualSize;
            RectClipContent = false;
            MinSize = layoutSize;
            MaxSize = layoutSize;
            AddChild(visual);
        }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            _visual.Measure(_visualSize);
            return _layoutSize;
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            var offset = (finalSize - _visualSize) * 0.5f;
            _visual.Arrange(UIBox2.FromDimensions(offset, _visualSize));
            return finalSize;
        }
    }
}
