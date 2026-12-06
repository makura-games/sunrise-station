using System.Linq;
using Content.Server._Sunrise.TTS; // Sunrise added - глобальная озвучка объявлений
using Content.Shared._Sunrise.TTS;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Station.Components;
using Robust.Shared.Audio;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    [Dependency] private TTSSystem _tts = default!; // Sunrise added - глобальная озвучка объявлений

    /// <inheritdoc />
    public override void DispatchGlobalAnnouncement(
        string message,
        string? sender = null,
        bool playDefault = true,
        SoundSpecifier? announcementSound = null,
        bool playTts = true, // Sunrise edit - поддержка механик Sunrise
        ProtoId<TTSVoicePrototype>? announceVoice = null, // Sunrise edit - поддержка механик Sunrise
        Color? colorOverride = null,
        bool globalTts = false, // Sunrise added - глобальный маршрут озвучки
        // Sunrise added start - настройки глобальной озвучки
        float ttsVolumeModifier = 1.0f,
        string? ttsEffect = null)
        // Sunrise added end
    {
        sender ??= Loc.GetString("chat-manager-sender-announcement");

        var wrappedMessage = Loc.GetString("chat-manager-sender-announcement-wrap-message", ("sender", sender), ("message", FormattedMessage.EscapeText(message)));

        // Sunrise edit start - глобальные объявления рассылаются всем, обычные — игрокам рядом с рабочими динамиками
        var filteredPlayers = globalTts ? Filter.Broadcast() : GetPlayersWithWorkingSpeakers();
        if (filteredPlayers.Recipients.Any())
            _chatManager.ChatMessageToManyFiltered(filteredPlayers, ChatChannel.Radio, message, wrappedMessage, default, false, true, colorOverride);
        // Sunrise edit end

        // Sunrise edit start - глобальная озвучка или воспроизведение объявлений через сеть динамиков
        if (globalTts)
        {
            if (playDefault && announcementSound == null)
                announcementSound = new SoundPathSpecifier(DefaultSunriseAnnouncementSound);

            if (announcementSound != null)
                _audio.PlayGlobal(announcementSound, Filter.Broadcast(), true,
                    announcementSound.Params);

            if (playTts)
                _tts.PlayGlobalTts(message, announceVoice, ttsVolumeModifier, ttsEffect);
        }
        else
        {
            if (playDefault && announcementSound == null)
                announcementSound = new SoundPathSpecifier(DefaultSunriseAnnouncementSound);

            if (playTts || announcementSound != null)
                _announcementSpeaker.DispatchAnnouncementToAllStations(message, announcementSound, announceVoice?.Id, playTts);
        }
        // Sunrise edit end

        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Global station announcement from {sender}: {message}");
    }

    /// <inheritdoc />
    public override void DispatchFilteredAnnouncement(
        Filter filter,
        string message,
        EntityUid? source = null,
        string? sender = null,
        bool playDefault = true,
        bool playTts = true, // Sunrise edit - поддержка механик Sunrise
        ProtoId<TTSVoicePrototype>? announceVoice = null, // Sunrise edit - поддержка механик Sunrise
        SoundSpecifier? announcementSound = null,
        Color? colorOverride = null)
    {
        sender ??= Loc.GetString("chat-manager-sender-announcement");

        var wrappedMessage = Loc.GetString("chat-manager-sender-announcement-wrap-message", ("sender", sender), ("message", FormattedMessage.EscapeText(message)));

        // Sunrise edit start - объявления получают игроки рядом с рабочими динамиками
        var filteredPlayers = FilterPlayersByWorkingSpeakers(filter);
        if (filteredPlayers.Recipients.Any())
            _chatManager.ChatMessageToManyFiltered(filteredPlayers, ChatChannel.Radio, message, wrappedMessage, source ?? default, false, true, colorOverride);
        // Sunrise edit end

        // Sunrise edit start - воспроизведение объявлений через сеть динамиков
        if (playDefault && announcementSound == null)
            announcementSound = new SoundPathSpecifier(DefaultSunriseAnnouncementSound);

        if (playTts || announcementSound != null)
        {
            if (source != null && _stationSystem.GetOwningStation(source.Value) is { } station)
                _announcementSpeaker.DispatchAnnouncementToSpeakers(station, message, announcementSound, announceVoice?.Id, playTts);
            else
                _announcementSpeaker.DispatchAnnouncementToAllStations(message, announcementSound, announceVoice?.Id, playTts);
        }
        // Sunrise edit end

        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Station Announcement from {sender}: {message}");
    }

    /// <inheritdoc />
    public override void DispatchStationAnnouncement(
        EntityUid source,
        string message,
        string? sender = null,
        bool playDefault = true, // Sunrise edit - поддержка механик Sunrise
        bool playTts = true, // Sunrise edit - поддержка механик Sunrise
        ProtoId<TTSVoicePrototype>? announceVoice = null, // Sunrise edit - поддержка механик Sunrise
        bool playDefaultSound = true,
        SoundSpecifier? announcementSound = null,
        Color? colorOverride = null)
    {
        sender ??= Loc.GetString("chat-manager-sender-announcement");

        var wrappedMessage = Loc.GetString("chat-manager-sender-announcement-wrap-message", ("sender", sender), ("message", FormattedMessage.EscapeText(message)));
        var station = _stationSystem.GetOwningStation(source);

        if (station == null)
        {
            // you can't make a station announcement without a station
            return;
        }

        if (!TryComp<StationDataComponent>(station, out var stationDataComp)) return;

        var filter = _stationSystem.GetInStation(stationDataComp);

        // Sunrise edit start - объявления получают игроки рядом с рабочими динамиками
        var filteredPlayers = FilterPlayersByWorkingSpeakers(filter);
        if (filteredPlayers.Recipients.Any())
            _chatManager.ChatMessageToManyFiltered(filteredPlayers, ChatChannel.Radio, message, wrappedMessage, source, false, true, colorOverride);
        // Sunrise edit end

        // Sunrise edit start - воспроизведение объявлений через сеть динамиков
        if (playDefault && playDefaultSound && announcementSound == null)
            announcementSound = new SoundPathSpecifier(DefaultSunriseAnnouncementSound);

        if (playTts || announcementSound != null)
            _announcementSpeaker.DispatchAnnouncementToSpeakers(station.Value, message, announcementSound, announceVoice?.Id, playTts);
        // Sunrise edit end

        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Station Announcement on {station} from {sender}: {message}");
    }
}
