using System.Linq;
using Content.Server.Holiday;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Server.Nuke;

/// <summary>
/// Выбор музыки боеголовки для активных праздников.
/// Общий пул задаётся по выбраной коллекции в NukeComponent - armMusic
/// Праздничные пулы задаются в Resources/Prototypes/_Sunrise/SoundCollections/holiday_nuke_music_map.yml
/// </summary>
public sealed partial class NukeSystem
{

    [Dependency] private HolidaySystem _holiday = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private static readonly ProtoId<_Sunrise.Nuke.SunriseHolidayNukeMusicMapPrototype> MusicMap = "SunriseHolidayNukeMusicMap";

    /// <summary>
    /// Выбирает музыкальную коллекцию для первого подходящего активного праздника.
    /// </summary>
    private SoundSpecifier GetSunriseNukeMusic(SoundSpecifier fallback)
    {
        if (!_prototypes.TryIndex(MusicMap, out var map))
            return fallback;

        var holidays = _holiday.GetCurrentHolidays();
        foreach (var entry in map.Entries)
        {
            if (holidays.Any(holiday => holiday.ID == entry.HolidayId))
                return new SoundCollectionSpecifier(entry.SoundCollection.Id);
        }

        return fallback;
    }
}
