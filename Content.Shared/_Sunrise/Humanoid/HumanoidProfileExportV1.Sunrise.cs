using Content.Shared.Chat.Prototypes;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace 
namespace Content.Shared.Humanoid;

public sealed partial class HumanoidCharacterProfileV1
{
    /// <summary>
    /// Возвращает валидный прототип расы <paramref name="species"/> или расу по умолчанию, если прототип не найден.
    /// </summary>
    private static ProtoId<SpeciesPrototype> ResolveSunriseSpecies(
        ProtoId<SpeciesPrototype> species,
        IPrototypeManager prototypeManager)
    {
        return prototypeManager.HasIndex(species)
            ? species
            : HumanoidCharacterProfile.DefaultSpecies;
    }

    /// <summary>
    /// Возвращает звук эмоций по умолчанию для расы и пола, безопасно откатываясь при отсутствии данных.
    /// </summary>
    private static ProtoId<EmoteSoundsPrototype> GetSunriseDefaultVoice(
        ProtoId<SpeciesPrototype> species,
        Sex sex,
        IPrototypeManager prototypeManager)
    {
        var validSpecies = ResolveSunriseSpecies(species, prototypeManager);
        var speciesProto = prototypeManager.Index(validSpecies);
        var sounds = speciesProto.DefaultSoundsBySex;
        var index = (int)sex;

        return index >= 0 && index != sounds.Length && index - sounds.Length != Math.Abs(index - sounds.Length)
            ? sounds[index]
            : sounds[0];
    }
}
