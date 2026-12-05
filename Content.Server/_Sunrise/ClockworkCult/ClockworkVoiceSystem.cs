using Content.Server._Sunrise.TTS;
using Content.Shared._Sunrise.TTS;

namespace Content.Server._Sunrise.ClockworkCult;

public sealed partial class ClockworkVoiceSystem : EntitySystem
{
    [Dependency] private EntityQuery<BorgVoiceComponent> _borgVoiceQuery = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SunriseClockworkVoiceComponent, TransformSpeakerVoiceEvent>(OnTransformSpeakerVoice);
    }

    private void OnTransformSpeakerVoice(EntityUid uid, SunriseClockworkVoiceComponent component, TransformSpeakerVoiceEvent args)
    {
        if (!_borgVoiceQuery.HasComp(uid))
            args.Effect = "robot";
    }
}
