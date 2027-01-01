using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Content.Shared.Chat;

namespace Content.Shared._Sunrise.Modsuit.Systems.Modules;

/// <summary>
/// Подменяет манеру речи владельца костюма.
/// </summary>
public sealed partial class SpeechModsuitModuleSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SpeechModsuitModuleComponent, ModsuitModuleRelayedEvent<TransformSpeakerNameEvent>>(OnTransformSpeaker);
    }

    private void OnTransformSpeaker(Entity<SpeechModsuitModuleComponent> ent, ref ModsuitModuleRelayedEvent<TransformSpeakerNameEvent> args)
    {
        args.Args.SpeechVerb = ent.Comp.Verb;
    }
}
