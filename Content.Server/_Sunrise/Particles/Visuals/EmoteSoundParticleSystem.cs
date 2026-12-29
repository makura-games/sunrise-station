using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Prototypes;
using Content.Shared.Chat.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Particles;

/// <summary>
/// Проигрывает оркестр частиц, назначенный прозвучавшей эмоции.
/// </summary>
public sealed partial class EmoteSoundParticleSystem : EntitySystem
{
    [Dependency] private ParticleOrchestraSystem _orchestra = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private readonly Dictionary<ProtoId<EmotePrototype>, ProtoId<ParticleOrchestraPrototype>> _visuals = [];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<EmoteSoundPlayedEvent>(OnEmoteSoundPlayed);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        RebuildVisuals();
    }

    private void OnEmoteSoundPlayed(ref EmoteSoundPlayedEvent args)
    {
        if (TerminatingOrDeleted(args.Source) ||
            !_visuals.TryGetValue(args.Emote, out var orchestra))
        {
            return;
        }

        _orchestra.Play(new ParticleOrchestraSpecifier(orchestra), args.Source);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<EmoteParticleVisualsPrototype>())
            RebuildVisuals();
    }

    private void RebuildVisuals()
    {
        _visuals.Clear();
        foreach (var group in _proto.EnumeratePrototypes<EmoteParticleVisualsPrototype>())
        {
            foreach (var emote in group.Emotes)
            {
                if (_visuals.TryAdd(emote, group.Orchestra))
                    continue;

                Log.Error($"Emote particle visual '{emote}' is assigned by more than one prototype");
            }
        }
    }
}
