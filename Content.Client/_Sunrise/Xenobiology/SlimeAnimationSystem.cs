using System.Numerics;
using Content.Shared._Sunrise.Xenobiology;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Xenobiology;

public sealed partial class SlimeAnimationSystem : EntitySystem
{
    private static readonly ProtoId<Robust.Client.Graphics.ShaderPrototype> SelectionOutlineShader = "SelectionOutlineInrange";

    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private AnimationPlayerSystem _animation = default!;
    
    private const string SlimeEatAnimationKey = "slime-eat";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SlimeRedGelCoatedComponent, ComponentStartup>(OnCoated);
        SubscribeLocalEvent<SlimeRedGelCoatedComponent, ComponentShutdown>(OnUncoated);
        SubscribeNetworkEvent<SlimeBiteAnimationMessage>(OnSlimeBiteAnimation);
    }

    private void OnCoated(Entity<SlimeRedGelCoatedComponent> ent, ref ComponentStartup args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var shader = ProtoMan.Index<Robust.Client.Graphics.ShaderPrototype>(SelectionOutlineShader).InstanceUnique();
        shader.SetParameter("outline_color", Color.Red);
        shader.SetParameter("outline_width", 1f);
        _sprites.SetPostShader((ent.Owner, sprite), new SpriteComponent.PostShaderArgs("SunriseRedGel", shader));
    }

    private void OnUncoated(Entity<SlimeRedGelCoatedComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<SpriteComponent>(ent, out var sprite))
            _sprites.RemovePostShader((ent.Owner, sprite), "SunriseRedGel");
    }

    private void OnSlimeBiteAnimation(SlimeBiteAnimationMessage args)
    {
        var entityUid = GetEntity(args.Entity);
        if (!HasComp<SpriteComponent>(entityUid))
            return;

        if (_animation.HasRunningAnimation(entityUid, SlimeEatAnimationKey)) 
            _animation.Stop(entityUid, SlimeEatAnimationKey);
        _animation.Play(entityUid, GetSlimeEatAnimation(args.Angle), SlimeEatAnimationKey);
    }

    private Animation GetSlimeEatAnimation(Angle rot)
    {
        const float Distance = 0.15f;
        const float Length = 0.15f;
        var startOffset = rot.RotateVec(new Vector2(0f, 0f));
        var endOffset = rot.RotateVec(new Vector2(0f, -Distance));

        return new Animation()
        {
            Length = TimeSpan.FromSeconds(Length),
            AnimationTracks =
            {
                new AnimationTrackComponentProperty()
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Offset),
                    KeyFrames =
                    {
                        new AnimationTrackProperty.KeyFrame(startOffset, 0F),
                        new AnimationTrackProperty.KeyFrame(endOffset, 0.05F),
                        new AnimationTrackProperty.KeyFrame(startOffset, Length),
                    }
                },
            }
        };
    }
}
