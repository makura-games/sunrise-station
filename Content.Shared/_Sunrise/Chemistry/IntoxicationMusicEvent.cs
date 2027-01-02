using Robust.Shared.Audio;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Chemistry;

[Serializable, NetSerializable]
public sealed class IntoxicationMusicEvent(string? musicTape, SoundSpecifier? sound) : EntityEventArgs
{
    public string? MusicTape = musicTape;
    public SoundSpecifier? Sound = sound;
}
