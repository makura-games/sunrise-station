using Content.Server._Sunrise.TTS;
using Content.Shared._Sunrise.TTS;
using Robust.Shared.Prototypes;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    [Dependency] private TTSSystem _globalAnnouncementTts = default!;

    /// <summary>
    /// Выбирает глобальную доставку TTS вместо динамиков; выключатель озвучки сохраняет приоритет.
    /// </summary>
    private bool TryDispatchGlobalTtsAnnouncement(string message, bool playTts, bool globalTts,
        ProtoId<TTSVoicePrototype>? announceVoice, float volumeModifier)
    {
        if (!globalTts)
            return false;

        if (playTts)
            _globalAnnouncementTts.PlayGlobalTts(message, announceVoice, volumeModifier);
        return true;
    }
}
