using System.Numerics;
using Content.Shared._Sunrise.Animations;
using Content.Shared._Sunrise.TimeDilation;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Shared.Animations;
using Robust.Shared.GameStates;

namespace Content.Client._Sunrise.Animations;

public sealed partial class EmoteAnimationSystem : EntitySystem
{
    [Dependency] private AnimationPlayerSystem _animationSystem = default!;
    [Dependency] private SharedTimeDilationSystem _timeDilation = default!;

    private readonly Dictionary<string, Action<EntityUid>> _emoteList = new();

    public const string AnimationKey = "emoteAnimationKeyId";
    private const string AnimationKeyTurn = "emoteAnimationKeyId_rotate";
    private const string StaminaAnimationKey = "stamina";

    public override void Initialize()
    {
        SubscribeLocalEvent<EmoteAnimationComponent, ComponentHandleState>(OnHandleState);

        _emoteList.Add("Flip", uid =>
        {
            if (_animationSystem.HasRunningAnimation(uid, AnimationKey))
                return;

            var baseAngle = Angle.Zero;
            if (TryComp(uid, out SpriteComponent? sprite))
            {
                baseAngle = sprite.Rotation;
            }

            var animation = new Animation
            {
                Length = TimeSpan.FromMilliseconds(500),
                AnimationTracks =
                {
                    new AnimationTrackComponentProperty
                    {
                        ComponentType = typeof(SpriteComponent),
                        Property = nameof(SpriteComponent.Rotation),
                        InterpolationMode = AnimationInterpolationMode.Linear,
                        KeyFrames =
                        {
                            new AnimationTrackProperty.KeyFrame(Angle.FromDegrees(baseAngle.Degrees - 10), 0f),
                            new AnimationTrackProperty.KeyFrame(Angle.FromDegrees(baseAngle.Degrees + 180), 0.25f),
                            new AnimationTrackProperty.KeyFrame(Angle.FromDegrees(baseAngle.Degrees + 360), 0.25f),
                            new AnimationTrackProperty.KeyFrame(Angle.FromDegrees(baseAngle.Degrees), 0f),
                        }
                    }
                }
            };

            PlayEmote(uid, animation, AnimationKey);
        });

        // Анимация прыжка использует слот FatigueAnimation (StaminaAnimationKey),
        // перехватывая его у периодической анимации из StunSystem, которая тоже имеет offset
        // Это решает конфликт KeyFrame при одновременном наложении двух анимаций
        _emoteList.Add("Jump", uid =>
        {
            if (_animationSystem.HasRunningAnimation(uid, StaminaAnimationKey))
                _animationSystem.Stop(uid, StaminaAnimationKey);

            var animation = new Animation
            {
                Length = TimeSpan.FromMilliseconds(500),
                AnimationTracks =
                {
                    new AnimationTrackComponentProperty
                    {
                        ComponentType = typeof(SpriteComponent),
                        Property = nameof(SpriteComponent.Offset),
                        InterpolationMode = AnimationInterpolationMode.Cubic,
                        KeyFrames =
                        {
                            new AnimationTrackProperty.KeyFrame(Vector2.Zero, 0f),
                            new AnimationTrackProperty.KeyFrame(new Vector2(0, 0.3f), 0.125f),
                            new AnimationTrackProperty.KeyFrame(new Vector2(0, 0.7f), 0.125f),
                            new AnimationTrackProperty.KeyFrame(new Vector2(0, 0.3f), 0.125f),
                            new AnimationTrackProperty.KeyFrame(Vector2.Zero, 0.125f)
                        }
                    }
                }
            };

            PlayEmote(uid, animation, StaminaAnimationKey);
        });

        _emoteList.Add("Dance", uid =>
        {
            if (_animationSystem.HasRunningAnimation(uid, AnimationKeyTurn))
                return;

            var animation = new Animation
            {
                Length = TimeSpan.FromMilliseconds(900),
                AnimationTracks =
                {
                    new AnimationTrackComponentProperty
                    {
                        ComponentType = typeof(TransformComponent),
                        Property = nameof(TransformComponent.LocalRotation),
                        InterpolationMode = AnimationInterpolationMode.Linear,
                        KeyFrames =
                        {
                            new AnimationTrackProperty.KeyFrame(Angle.FromDegrees(0), 0f),
                            new AnimationTrackProperty.KeyFrame(Angle.FromDegrees(90), 0.075f),
                            new AnimationTrackProperty.KeyFrame(Angle.FromDegrees(180), 0.075f),
                            new AnimationTrackProperty.KeyFrame(Angle.FromDegrees(270), 0.075f),
                            new AnimationTrackProperty.KeyFrame(Angle.Zero, 0.075f),
                            new AnimationTrackProperty.KeyFrame(Angle.FromDegrees(90), 0.075f),
                            new AnimationTrackProperty.KeyFrame(Angle.FromDegrees(180), 0.075f),
                            new AnimationTrackProperty.KeyFrame(Angle.FromDegrees(270), 0.075f),
                            new AnimationTrackProperty.KeyFrame(Angle.Zero, 0.075f),
                        }
                    }
                }
            };

            PlayEmote(uid, animation, AnimationKeyTurn);
        });
    }

    private void PlayEmote(EntityUid uid, Animation animation, string key)
    {
        var tracks = animation.AnimationTracks;
        for (var i = 0; i < tracks.Count; i++)
            tracks[i] = new EmoteTrack(tracks[i], _timeDilation, i == 0 ? animation : null);

        _animationSystem.Play(uid, animation, key);
    }

    private sealed class EmoteTrack(
        AnimationTrack track,
        SharedTimeDilationSystem timeDilation,
        Animation? clock) : AnimationTrack
    {
        public override (int KeyFrameIndex, float FramePlayingTime) InitPlayback() => track.InitPlayback();

        public override (int KeyFrameIndex, float FramePlayingTime) AdvancePlayback(
            object context, int prevKeyFrameIndex, float prevPlayingTime, float frameTime)
        {
            var step = frameTime * timeDilation.GetTimerSpeed((EntityUid) context);

            // AnimationPlayer отсчитывает полное время кадра. Только первая дорожка
            // продлевает общую анимацию на пропущенную часть этого кадра.
            if (clock != null && step < frameTime)
                clock.Length += TimeSpan.FromSeconds(frameTime - step);

            return step == 0f
                ? (prevKeyFrameIndex, prevPlayingTime)
                : track.AdvancePlayback(context, prevKeyFrameIndex, prevPlayingTime, step);
        }
    }

    private void OnHandleState(EntityUid uid, EmoteAnimationComponent component, ref ComponentHandleState args)
    {
        if (args.Current is not EmoteAnimationComponent.EmoteAnimationComponentState state)
            return;

        component.AnimationId = state.AnimationId;
        if (_emoteList.TryGetValue(component.AnimationId, out var value))
        {
            value.Invoke(uid);
        }
    }
}
