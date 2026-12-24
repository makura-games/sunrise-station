using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Shared.Chat;
using Content.Shared.Database;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._Sunrise.MapAnnouncements;

/// <summary>
/// Сообщения для всех, кто находится на карте.
/// </summary>
public sealed partial class MapAnnouncementSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _map = default!;

    /// <summary>
    /// Сообщение всем на карте. В отличие от объявлений станции не требует динамиков поблизости.
    /// Его видят и призраки, и люди без гарнитуры.
    /// </summary>
    /// <param name="map">Карта, на которой находятся получатели.</param>
    /// <param name="message">Готовый текст. Разметка из него показывается как есть.</param>
    /// <param name="sound">Звук, который услышат те же люди.</param>
    /// <param name="color">Цвет сообщения в чате.</param>
    /// <param name="sender">От чьего имени объявление. Без него в чат попадает только текст.</param>
    public void Announce(
        MapId map,
        string message,
        SoundSpecifier? sound = null,
        Color? color = null,
        string? sender = null)
    {
        var text = FormattedMessage.EscapeText(message);
        var wrappedMessage = sender == null
            ? Loc.GetString("sunrise-map-announcement-wrap-message", ("message", text))
            : Loc.GetString("chat-manager-sender-announcement-wrap-message",
                ("sender", FormattedMessage.EscapeText(sender)),
                ("message", text));

        var filter = Filter.BroadcastMap(map);
        _chat.ChatMessageToManyFiltered(
            filter,
            ChatChannel.Radio,
            message,
            wrappedMessage,
            EntityUid.Invalid,
            false,
            true,
            color);
        _audio.PlayGlobal(sound, filter, true);

        _adminLogger.Add(
            LogType.Chat,
            LogImpact.Low,
            $"Map announcement on {_map.GetMapOrInvalid(map):map} from {sender}: {message}");
    }
}
