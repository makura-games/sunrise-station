using Content.Shared._Sunrise.Chemistry;
using Content.Shared._Sunrise.TapePlayer;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Chemistry;

public sealed partial class IntoxicationMusicSystem : EntitySystem
{
    [Dependency] private IComponentFactory _componentFactory = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    private EntityUid? _stream;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<IntoxicationMusicEvent>(OnMusic);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(OnDetached);
    }

    private void OnMusic(IntoxicationMusicEvent ev)
    {
        _stream = _audio.Stop(_stream);
        var sound = ev.Sound;
        if (ev.MusicTape is { } id)
        {
            if (!ProtoMan.TryIndex(id, out EntityPrototype? prototype)
                || !prototype.Components.TryGetComponent(_componentFactory, out MusicTapeComponent? tape))
            {
                Log.Error($"Intoxication music tape '{id}' was not found or has no MusicTapeComponent.");
                return;
            }
            sound = tape.Sound;
        }

        if (sound != null)
            _stream = _audio.PlayGlobal(sound, Filter.Local(), false, sound.Params.AddVolume(-8f))?.Entity;
    }

    private void OnDetached(LocalPlayerDetachedEvent ev)
    {
        _stream = _audio.Stop(_stream);
    }
}
