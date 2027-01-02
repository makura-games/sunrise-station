using Content.Client.Gameplay;
using Content.Client.Stylesheets.Palette;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Combat.MartialArts;

public sealed partial class MartialComboUIController : UIController, IOnStateEntered<GameplayState>, IOnStateExited<GameplayState>
{
    // Сервер передаёт только длину серии и срок. Между действиями полоска убывает локально.
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;
    [UISystemDependency] private readonly SharedMartialPrototypeSystem? _styles = default;
    [UISystemDependency] private readonly MetaDataSystem? _meta = default;

    private ComboBar? _bar;

    public void OnStateEntered(GameplayState state)
    {
        _bar = new ComboBar();
        UIManager.PopupRoot.AddChild(_bar);
        LayoutContainer.SetAnchorPreset(_bar, LayoutContainer.LayoutPreset.CenterTop);
        LayoutContainer.SetMarginLeft(_bar, -140);
        LayoutContainer.SetMarginRight(_bar, 140);
        LayoutContainer.SetMarginTop(_bar, 54);
        LayoutContainer.SetMarginBottom(_bar, 84);
    }

    public void OnStateExited(GameplayState state)
    {
        _bar?.Orphan();
        _bar = null;
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        if (_bar == null)
            return;

        if (_styles == null || _meta == null || _player.LocalEntity is not { } user
            || !EntityManager.TryGetComponent<MartialKnowledgeComponent>(user, out var knowledge)
            || knowledge.ComboSteps == 0 || knowledge.Active is not { } style || !_styles.TryGetArt(style, out _))
        {
            _bar.Visible = false;
            return;
        }

        var left = (knowledge.ComboEnds - _timing.CurTime + _meta.GetPauseTime(user)).TotalSeconds;
        _bar.Visible = left > 0;
        if (_bar.Visible)
            _bar.SetProgress(knowledge.ComboSteps, (float) left / _styles.ResolveSettings(style).ComboWindow);
    }

    private sealed class ComboBar : Control
    {
        private readonly Label _counter;
        private int _steps;
        private float _remaining;

        public ComboBar()
        {
            Visible = false;
            MouseFilter = MouseFilterMode.Ignore;
            _counter = new Label
            {
                MouseFilter = MouseFilterMode.Ignore,
                HorizontalAlignment = HAlignment.Left,
                VerticalAlignment = VAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0),
                FontColorOverride = Palettes.Amber.Text,
            };
            AddChild(_counter);
        }

        public void SetProgress(int steps, float remaining)
        {
            _remaining = Math.Clamp(remaining, 0f, 1f);
            if (_steps == steps)
                return;

            _steps = steps;
            _counter.Text = Loc.GetString("sunrise-martial-combo-meter", ("count", steps));
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            var accent = Palettes.Status.GetStatusColor(_remaining);
            void Rect(float x, float y, float width, float height, Color color)
            {
                handle.DrawRect(UIBox2.FromDimensions(x * UIScale, y * UIScale, width * UIScale, height * UIScale), color);
            }

            // Ступенчатый контур, контрастный счётчик и двадцать делений шкалы.
            Rect(4, 0, 272, 30, Palettes.Neutral.BackgroundDark);
            Rect(0, 4, 280, 22, Palettes.Neutral.BackgroundDark);
            Rect(4, 2, 88, 26, Palettes.Red.BackgroundDark);
            Rect(4, 2, 88, 2, Palettes.Red.Element);
            Rect(4, 26, 88, 2, Palettes.Amber.Base);
            for (var i = 0; i < 20; i++)
            {
                var x = 96 + i * 9;
                var fill = Math.Clamp(_remaining * 20 - i, 0, 1) * 8;
                Rect(x, 6, 8, 18, Palettes.Slate.Background);
                if (fill <= 0)
                    continue;

                Rect(x, 6, fill, 18, accent);
                Rect(x, 7, fill, 3, Color.White.WithAlpha(0.45f));
                Rect(x, 20, fill, 4, Color.Black.WithAlpha(0.3f));
            }
        }
    }
}
