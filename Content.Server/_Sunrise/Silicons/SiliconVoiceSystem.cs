using System.Linq;
using Content.Server._Sunrise.TTS;
using Content.Shared._Sunrise.TTS;
using Content.Shared.Popups;
using Content.Sunrise.Interfaces.Shared;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.Silicons.Borgs;

/// <summary>
/// System that handles cyborg voice changing functionality.
/// </summary>
public sealed partial class SiliconVoiceSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private UserInterfaceSystem _uiSystem = default!;
    [Dependency] private IPlayerManager _playerManager = default!;

    [Dependency] private TTSSystem _tts = default!;

    private ISharedSponsorsManager? _sponsorsManager;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BorgVoiceComponent, MapInitEvent>(OnBorgVoiceStartup);

        SubscribeLocalEvent<BorgVoiceComponent, SiliconVoiceChangeActionEvent>(OnBorgVoiceChangeAction);

        // Subscribe to TTS voice transformation
        SubscribeLocalEvent<BorgVoiceComponent, TransformSpeakerVoiceEvent>(OnTransformSpeakerVoice);

        // Initialize sponsors manager
        IoCManager.Instance!.TryResolveType(out _sponsorsManager);

        // Subscribe to UI events
        Subs.BuiEvents<BorgVoiceComponent>(BorgVoiceUiKey.Key, subs =>
        {
            subs.Event<BorgVoicePreviewMessage>(OnPreview);
            subs.Event<BorgVoiceChangeMessage>(OnBorgVoiceChangeMessage);
        });
    }

    private void OnBorgVoiceChangeAction(EntityUid uid, BorgVoiceComponent component, SiliconVoiceChangeActionEvent args)
    {
        // Open the voice selection UI
        if (!_uiSystem.HasUi(uid, BorgVoiceUiKey.Key))
            return;

        // Get the player session for the performer
        if (!_playerManager.TryGetSessionByEntity(args.Performer, out var session))
            return;

        var state = CreateVoiceChangeState(component, session);
        _uiSystem.SetUiState(uid, BorgVoiceUiKey.Key, state);
        _uiSystem.OpenUi(uid, BorgVoiceUiKey.Key, session);
    }

    private async void OnPreview(EntityUid uid, BorgVoiceComponent component, BorgVoicePreviewMessage args)
    {
        if (args.Actor != uid || !_playerManager.TryGetSessionByEntity(args.Actor, out var session))
            return;

        byte[]? data = null;
        if (ProtoMan.TryIndex<TTSVoicePrototype>(args.VoiceId, out var voice) &&
            CanUseVoice(component, voice, session) &&
            _tts.TryStartSampleCooldown(session))
        {
            data = await _tts.GenerateVoicePreview(voice, CompOrNull<TTSComponent>(uid)?.Effect);
        }

        if (session.Status == SessionStatus.Disconnected)
            return;

        // Пустой ответ завершает ожидание на клиенте.
        if (session.AttachedEntity != uid || TerminatingOrDeleted(uid) || !_uiSystem.IsUiOpen(uid, BorgVoiceUiKey.Key))
            data = null;

        RaiseNetworkEvent(new TtsSampleEvent(args.Id, data ?? []), session);
    }

    private void OnBorgVoiceChangeMessage(EntityUid uid, BorgVoiceComponent component, BorgVoiceChangeMessage args)
    {
        if (args.Actor != uid || !_playerManager.TryGetSessionByEntity(args.Actor, out var session))
            return;

        if (!ProtoMan.TryIndex<TTSVoicePrototype>(args.VoiceId, out var voice) ||
            !CanUseVoice(component, voice, session))
        {
            var key = voice?.SponsorOnly == true ? "borg-voice-popup-sponsor-only" : "borg-voice-popup-invalid";
            _popup.PopupEntity(Loc.GetString(key), uid, args.Actor, PopupType.MediumCaution);
            return;
        }

        // Set the new voice
        component.SelectedVoiceId = args.VoiceId;
        Dirty(uid, component);

        _popup.PopupEntity(Loc.GetString("borg-voice-popup-changed", ("voice", Loc.GetString(voice.Name))), uid, args.Actor, PopupType.Medium);

        // Update UI
        var state = CreateVoiceChangeState(component, session);
        _uiSystem.SetUiState(uid, BorgVoiceUiKey.Key, state);
    }

    private void OnBorgVoiceStartup(EntityUid uid, BorgVoiceComponent component, ref MapInitEvent args)
    {
        if (component.SelectedVoiceId != null)
            return;

        var voice = ProtoMan.EnumeratePrototypes<TTSVoicePrototype>()
            .FirstOrDefault(v => CanUseVoice(component, v, null));
        if (voice == null)
            return;

        component.SelectedVoiceId = voice.ID;
        Dirty(uid, component);
    }

    private void OnTransformSpeakerVoice(EntityUid uid, BorgVoiceComponent component, TransformSpeakerVoiceEvent args)
    {
        // Use the borg's selected voice instead of the default
        if (component.SelectedVoiceId != null)
        {
            args.VoiceId = component.SelectedVoiceId.Value;
        }
    }

    private BorgVoiceChangeState CreateVoiceChangeState(BorgVoiceComponent component, ICommonSession player)
    {
        var availableVoices = ProtoMan
            .EnumeratePrototypes<TTSVoicePrototype>()
            .Where(v => CanUseVoice(component, v, player))
            .Select(v => v.ID)
            .ToList();

        return new BorgVoiceChangeState(component.SelectedVoiceId, availableVoices);
    }

    private bool CanUseVoice(BorgVoiceComponent component, TTSVoicePrototype voice, ICommonSession? player)
    {
        if (!voice.RoundStart || component.VoiceBlacklist?.Contains(voice.ID) == true ||
            component.VoiceWhitelist is { Count: > 0 } whitelist && !whitelist.Contains(voice.ID))
            return false;

        return !voice.SponsorOnly ||
               player != null && _sponsorsManager != null &&
               _sponsorsManager.TryGetPrototypes(player.UserId, out var allowed) && allowed.Contains(voice.ID);
    }
}
