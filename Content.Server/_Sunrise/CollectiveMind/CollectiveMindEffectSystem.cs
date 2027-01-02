using Content.Server.Chat.Systems;
using Content.Shared._Sunrise.CollectiveMind;
using Content.Shared.ActionBlocker;
using Content.Shared.Chat;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Whitelist;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.CollectiveMind;

/// <summary>
/// Выполняет настроенные эффекты <see cref="CollectiveMindEffect"/> при речи в канале коллективного разума.
/// </summary>
public sealed partial class CollectiveMindEffectSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CollectiveMindSpokeEvent>(OnCollectiveMindSpoke);
    }

    private void OnCollectiveMindSpoke(CollectiveMindSpokeEvent args)
    {
        if (!_proto.TryIndex<CollectiveMindPrototype>(args.CollectiveMindId, out var mindProto)
            || mindProto.Effects.Count == 0)
        {
            return;
        }

        foreach (var effect in mindProto.Effects)
        {
            if (!_whitelist.CheckBoth(args.Source, effect.SpeakerBlacklist, effect.SpeakerWhitelist))
                continue;

            ExecuteEffect(args, effect);
        }
    }

    private void ExecuteEffect(CollectiveMindSpokeEvent args, CollectiveMindEffect effect)
    {
        switch (effect)
        {
            case CollectiveMindWhisperEffect whisper when !args.SuppressWhisper:
                ExecuteWhisper(args, whisper);
                break;

            case CollectiveMindSoundEffect sound:
                _audio.PlayPvs(sound.Sound, args.Source);
                break;

            case CollectiveMindPopupEffect popup:
                if (popup.OnlyWhenMuted && _actionBlocker.CanSpeak(args.Source))
                    return;

                var text = Loc.GetString(popup.Message, ("entity", Identity.Entity(args.Source, EntityManager)));
                _popup.PopupEntity(text, args.Source, popup.PopupType);
                break;
        }
    }

    private void ExecuteWhisper(CollectiveMindSpokeEvent args, CollectiveMindWhisperEffect whisper)
    {
        var text = whisper.Phrases.Count > 0
            ? Loc.GetString(_random.Pick(whisper.Phrases))
            : args.Message;

        if (string.IsNullOrWhiteSpace(text))
            return;

        if (whisper.Accent is { } accent)
        {
            var ev = new CollectiveMindTransformWhisperEvent(accent, text);
            RaiseLocalEvent(ref ev);
            text = ev.Message;
            if (string.IsNullOrWhiteSpace(text))
                return;
        }

        _chat.SendCollectiveMindWhisper(
            args.Source,
            text,
            ChatTransmitRange.Normal,
            hideLog: whisper.HideLog,
            ignoreActionBlocker: whisper.IgnoreActionBlocker);
    }
}
