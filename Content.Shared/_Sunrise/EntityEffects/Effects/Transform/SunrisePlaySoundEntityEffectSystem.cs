using Content.Shared.EntityEffects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.EntityEffects.Effects.Transform;

/// <summary>Воспроизводит пространственный звук на цели эффекта.</summary>
/// <inheritdoc cref="EntityEffectSystem{T,TEffect}"/>
public sealed partial class SunrisePlaySoundEntityEffectSystem : EntityEffectSystem<TransformComponent, SunrisePlaySound>
{
    [Dependency] private SharedAudioSystem _audio = default!;

    [Dependency] private INetManager _net = default!;

    protected override void Effect(Entity<TransformComponent> entity, ref EntityEffectEvent<SunrisePlaySound> args)
    {
        if (_net.IsClient)
            return;

        if (args.Effect.Private)
        {
            if (TryComp<Robust.Shared.Player.ActorComponent>(entity, out var actor))
                _audio.PlayGlobal(args.Effect.Sound, Robust.Shared.Player.Filter.SinglePlayer(actor.PlayerSession), false);
            return;
        }
        _audio.PlayPvs(args.Effect.Sound, entity.Owner);
    }
}

/// <inheritdoc cref="EntityEffect"/>
public sealed partial class SunrisePlaySound : EntityEffectBase<SunrisePlaySound>
{
    [DataField(required: true)]
    public SoundSpecifier Sound = default!;

    /// <summary>Воспроизводит звук только управляющему целью игроку без пространственного затухания.</summary>
    [DataField] public bool Private;

}
