using System.Numerics;
using Content.Shared._Sunrise.Xenobiology;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Xenobiology;

public sealed partial class SlimeAnimationSystem : EntitySystem
{
    private static readonly ProtoId<Robust.Client.Graphics.ShaderPrototype> SelectionOutlineShader = "SelectionOutlineInrange";

    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SlimeRedGelCoatedComponent, ComponentStartup>(OnCoated);
        SubscribeLocalEvent<SlimeRedGelCoatedComponent, ComponentShutdown>(OnUncoated);
        SubscribeLocalEvent<SlimeFeedingComponent, ComponentShutdown>(OnDetached);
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

    public override void FrameUpdate(float frameTime)
    {
        var query = EntityQueryEnumerator<SlimeFeedingComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var feeding, out var sprite, out var transform))
        {
            if (!TryComp(feeding.Target, out TransformComponent? target) || target.MapID != transform.MapID)
                continue;

            var delta = _transform.GetWorldPosition(target) - _transform.GetWorldPosition(transform);
            if (delta.LengthSquared() > SlimeSystem.EatRange * SlimeSystem.EatRange)
                continue;

            var visual = EnsureComp<SlimeFeedingVisualComponent>(uid);
            if (visual.OriginalOffset == null)
                visual.OriginalOffset = sprite.Offset;

            visual.Progress = MathF.Min(1f, visual.Progress + frameTime / SlimeFeedingComponent.AttachSeconds);
            _sprites.SetOffset((uid, sprite), visual.OriginalOffset.Value + delta * (0.8f * visual.Progress));
        }
    }

    private void OnDetached(Entity<SlimeFeedingComponent> ent, ref ComponentShutdown args)
    {
        if (!TryComp<SlimeFeedingVisualComponent>(ent.Owner, out var visual))
            return;

        if (visual.OriginalOffset is { } offset && TryComp<SpriteComponent>(ent.Owner, out var sprite))
            _sprites.SetOffset((ent.Owner, sprite), offset);
        RemComp<SlimeFeedingVisualComponent>(ent.Owner);
    }
}

[RegisterComponent]
public sealed partial class SlimeFeedingVisualComponent : Component
{
    public Vector2? OriginalOffset;
    public float Progress;
}
