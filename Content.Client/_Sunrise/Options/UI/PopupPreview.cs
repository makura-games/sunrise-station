using System.Linq;
using System.Numerics;
using Content.Client._Sunrise.Popups;
using Content.Client.Popups;
using Content.Client.Chat.UI;
using Content.Shared.Chat;
using Content.Shared._Sunrise.Popups;
using Content.Shared.FixedPoint;
using Content.Shared.Popups;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Map;
using Robust.Shared.Utility;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Options.UI;

internal sealed class PopupPreview : Control
{
    private readonly Samples _samples;
    private readonly LayoutContainer _bubbles = new();
    internal SettingsWorldPreview Scene { get; }
    internal bool ShowsDamageOn(EntityUid target) => _samples.Damage.Any(item => item.Target == target);

    public PopupPreview(SettingsWorldPreview scene)
    {
        RectClipContent = true;
        MinHeight = SettingsWorldPreview.DisplayHeight;
        Scene = scene;
        AddChild(scene);
        AddChild(_samples = new Samples(scene));
        AddChild(_bubbles);
    }

    public void PlayDamage(SunrisePopupSettings settings, bool self, bool structures)
    {
        _bubbles.RemoveAllChildren();
        _samples.PlayDamage(settings, self, structures);
    }

    public void PlayText(SunrisePopupSettings settings)
    {
        _bubbles.RemoveAllChildren();
        var subject = Scene.Subject;
        var name = IoCManager.Resolve<IEntityManager>().GetComponent<MetaDataComponent>(subject).EntityName;
        var action = Loc.GetString("chat-emote-msg-cough", ("entity", subject));
        var wrapped = Loc.GetString("chat-manager-entity-me-wrap-message",
            ("entityName", FormattedMessage.EscapeText(name)), ("entity", subject), ("message", action));
        if (!settings.EnhancedEmotes)
        {
            var message = new ChatMessage(ChatChannel.Emotes, action, wrapped, NetEntity.Invalid, null);
            var bubble = SpeechBubble.CreateSpeechBubble(SpeechBubble.SpeechType.Emote, message, subject);
            bubble.PreviewProjection = Scene.WorldToPreview;
            bubble.OnDied += (_, expired) => expired.Orphan();
            _bubbles.AddChild(bubble);
        }

        _samples.PlayText(settings, FormattedMessage.RemoveMarkupPermissive(wrapped));
    }

    // Отдельный проход поверх манекена не затрагивает очередь сообщений и занятые области игровой камеры.
    private sealed class Renderer(IResourceCache resources) : SunrisePopupRenderer(resources)
    {
        internal SunrisePopupSettings Draft = default!;
        internal override SunrisePopupSettings Settings => Draft;
    }

    private sealed class Samples(SettingsWorldPreview scene) : Control
    {
        private readonly SunriseFloatingPopupSystem _system = IoCManager.Resolve<IEntityManager>().System<SunriseFloatingPopupSystem>();
        private readonly Renderer _renderer = new(IoCManager.Resolve<IResourceCache>());
        private readonly PopupSystem.WorldPopupLabel _message = new(new EntityCoordinates(scene.Neighbor, Vector2.Zero))
        {
            Source = scene.Neighbor,
            Text = Loc.GetString("comp-storage-insufficient-capacity"),
        };
        private readonly PopupSystem.WorldPopupLabel _emote = new(new EntityCoordinates(scene.Subject, Vector2.Zero))
        {
            Source = scene.Subject,
        };
        internal sealed record DamageSample(EntityUid Target, SunriseFloatingPopupSystem.PopupGroup? Group,
            PopupSystem.WorldPopupLabel? Hit, PopupSystem.WorldPopupLabel? Heal);

        internal readonly List<DamageSample> Damage = new(3);
        private float _elapsed = float.PositiveInfinity;

        public void PlayText(SunrisePopupSettings settings, string action)
        {
            _emote.Text = action;
            _elapsed = 0;
            Damage.Clear();
            _renderer.Draft = settings;
        }

        public void PlayDamage(SunrisePopupSettings settings, bool self, bool structures)
        {
            _elapsed = 0;
            _renderer.Draft = settings;
            Damage.Clear();
            if (self)
                AddTarget(scene.Subject, -12.4f);
            AddTarget(scene.Neighbor, -8.7f);
            if (structures)
                AddTarget(scene.Structure, -25.3f);

            void AddTarget(EntityUid target, float amount)
            {
                var structure = target == scene.Structure;
                var heal = settings.Healing && !structure;
                if (!settings.EnhancedDamage)
                {
                    Damage.Add(new DamageSample(target, null,
                        Legacy(amount, structure ? PopupType.SmallFloating : PopupType.MediumCautionFloating),
                        heal ? Legacy(5.2f, PopupType.LargeGreen) : null));
                    return;
                }

                var hit = new SunriseFloatingPopupEntry("SunriseFloatingPopupDamageBlunt", FixedPoint2.New(amount));
                var rows = _system.BuildRows(heal
                    ? [hit, new SunriseFloatingPopupEntry("SunriseFloatingPopupHealing", FixedPoint2.New(5.2f))]
                    : [hit], settings);
                var group = new SunriseFloatingPopupSystem.PopupGroup(target, rows.ToArray())
                {
                    Animate = settings.DamageAnimations,
                };
                _renderer.Measure(group, UIScale * settings.NumberScale);
                Damage.Add(new DamageSample(target, group, null, null));

                PopupSystem.WorldPopupLabel Legacy(float value, PopupType type) =>
                    new(new EntityCoordinates(target, Vector2.Zero))
                    {
                        Type = type,
                        Text = SunriseLegacyDamagePopupEvent.Format(FixedPoint2.New(settings.Fractions
                            ? value : MathF.Round(value, MidpointRounding.AwayFromZero))),
                    };
            }
        }

        protected override void FrameUpdate(FrameEventArgs args)
        {
            base.FrameUpdate(args);
            _elapsed += args.DeltaSeconds;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            if (_elapsed > 2 * (SunriseFloatingPopupSystem.ActionLifetime + 0.5f))
                return;

            var settings = _renderer.Settings;
            var screen = UIBox2.FromDimensions(0, 0, PixelWidth, PixelHeight);
            _renderer.Placement.Clear();
            _renderer.Placement.AvoidOverlap = Damage.Count > 0 ? settings.DamageAvoidOverlap : settings.AvoidOverlap;
            if (Damage.Count == 0)
            {
                _message.TotalTime = _elapsed / (settings.EnhancedText ? settings.Duration : 1f);
                if (settings.EnhancedText)
                    DrawText(_message, scene.Neighbor, false);
                else
                    DrawLegacy(_message, scene.Neighbor, _elapsed);

                if (settings.EnhancedEmotes)
                {
                    _emote.TotalTime = _elapsed / settings.Duration;
                    DrawText(_emote, scene.Subject, true);
                }
                return;
            }

            var time = _elapsed / settings.DamageDuration;
            foreach (var sample in Damage)
            {
                if (sample.Group is not { } group)
                {
                    DrawLegacy(sample.Hit!, sample.Target, _elapsed);
                    if (sample.Heal != null)
                        DrawLegacy(sample.Heal, sample.Target, _elapsed - 0.5f);
                    continue;
                }

                if (time >= SunriseFloatingPopupSystem.Lifetime)
                    return;
                group.Age = time;
                var anchor = Anchor(sample.Target, out var below);
                _renderer.DrawGroup(handle, group, anchor, UIScale * settings.NumberScale, screen, below);
            }

            Vector2 Anchor(EntityUid target, out float below)
            {
                var position = scene.PositionOf(target);
                var anchor = _system.GetSpriteAnchor(target, position, scene.Projection);
                below = 2 * scene.WorldToPreview(position).Y - anchor.Y;
                return anchor;
            }

            void DrawText(PopupSystem.WorldPopupLabel label, EntityUid target, bool action)
            {
                var anchor = Anchor(target, out var below);
                _renderer.DrawLabel(handle, label, anchor, screen, UIScale * settings.TextScale, below: below, action: action);
            }

            void DrawLegacy(PopupSystem.WorldPopupLabel label, EntityUid target, float age)
            {
                if (age < 0 || age >= PopupSystem.GetPopupLifetime(label))
                    return;

                label.TotalTime = age;
                UserInterfaceManager.GetUIController<PopupUIController>().DrawPopup(label, handle,
                    scene.WorldToPreview(scene.PositionOf(target)), UIScale, target == scene.Neighbor ? -1f : 1f);
            }
        }
    }
}
