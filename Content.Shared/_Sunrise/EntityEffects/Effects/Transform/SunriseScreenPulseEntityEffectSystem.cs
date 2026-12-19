using Content.Shared._Sunrise.Effects;
using Content.Shared.EntityEffects;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Shared._Sunrise.EntityEffects.Effects.Transform;

/// <summary>Запускает экранный импульс и дрожь камеры управляющего целью игрока.</summary>
public sealed partial class SunriseScreenPulse : EntityEffectBase<SunriseScreenPulse>
{
    [DataField] public string? Shader;
    [DataField] public float Duration = 0.7f;
    [DataField] public Dictionary<string, float> Parameters = new();
    [DataField] public float ShakeAmplitude;
    [DataField] public float ShakeDuration = 0.9f;
}

public sealed partial class SunriseScreenPulseEntityEffectSystem : EntityEffectSystem<ActorComponent, SunriseScreenPulse>
{
    [Dependency] private INetManager _net = default!;

    protected override void Effect(Entity<ActorComponent> entity, ref EntityEffectEvent<SunriseScreenPulse> args)
    {
        if (_net.IsClient)
            return;
        var filter = Filter.SinglePlayer(entity.Comp.PlayerSession);
        if (args.Effect.Shader is { } shader)
            RaiseNetworkEvent(new SunriseScreenPulseEvent(shader, args.Effect.Duration, args.Effect.Parameters), filter);
        if (args.Effect.ShakeAmplitude > 0)
            RaiseNetworkEvent(new SunriseCameraShakeEvent(args.Effect.ShakeAmplitude, args.Effect.ShakeDuration), filter);
    }
}
