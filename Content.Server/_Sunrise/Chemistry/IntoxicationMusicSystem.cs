using Content.Shared._Sunrise.Chemistry;
using Content.Shared.Body;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Nutrition;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.Chemistry;

public sealed partial class IntoxicationMusicSystem : EntitySystem
{
    [Dependency] private StatusEffectsSystem _statusEffects = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BodyComponent, IngestingEvent>(OnIngesting);
        SubscribeLocalEvent<StatusEffectComponent, StatusEffectAppliedEvent>(OnApplied);
        SubscribeLocalEvent<StatusEffectComponent, StatusEffectRemovedEvent>(OnRemoved);
        SubscribeLocalEvent<IntoxicationMusicComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<IntoxicationMusicComponent, PlayerAttachedEvent>(OnAttached);
    }

    private void OnIngesting(Entity<BodyComponent> drinker, ref IngestingEvent args)
    {
        ReagentIntoxicationMusic? music = null;
        foreach (var reagent in args.Split.Contents)
        {
            if (!ProtoMan.TryIndex(reagent.Reagent.Prototype, out ReagentPrototype? prototype)
                || prototype?.IntoxicationMusic is not { } candidate)
                continue;

            if (!candidate.HasSingleSoundSource)
            {
                Log.Error($"Invalid intoxication music configuration for {reagent.Reagent.Prototype}: specify exactly one sound or music tape.");
                continue;
            }
            music = candidate;
        }

        if (music == null)
            return;

        var state = EnsureComp<IntoxicationMusicComponent>(drinker);
        state.Pending = music;
        if (_statusEffects.TryGetStatusEffect(drinker, music.StatusEffect, out var effect)
            && TryComp(effect, out StatusEffectComponent? status) && status.Applied)
            StartMusic(drinker, state, music);
        else
            StopMusic(drinker, state);
    }

    private void OnApplied(Entity<StatusEffectComponent> effect, ref StatusEffectAppliedEvent args)
    {
        if (TryComp(args.Target, out IntoxicationMusicComponent? state)
            && state.Pending is { } music
            && MetaData(effect).EntityPrototype?.ID == music.StatusEffect.Id)
            StartMusic(args.Target, state, music);
    }

    private void OnRemoved(Entity<StatusEffectComponent> effect, ref StatusEffectRemovedEvent args)
    {
        if (!TryComp(args.Target, out IntoxicationMusicComponent? state))
            return;

        var id = MetaData(effect).EntityPrototype?.ID;
        if (state.Pending?.StatusEffect.Id == id)
            state.Pending = null;
        if (state.Active?.StatusEffect.Id == id)
            StopMusic(args.Target, state);
        if (state.Pending == null && state.Active == null)
            RemComp<IntoxicationMusicComponent>(args.Target);
    }

    private void OnShutdown(Entity<IntoxicationMusicComponent> entity, ref ComponentShutdown args)
    {
        StopMusic(entity, entity.Comp);
    }

    private void OnAttached(Entity<IntoxicationMusicComponent> entity, ref PlayerAttachedEvent args)
    {
        if (entity.Comp.Active is { } music)
            RaiseNetworkEvent(new IntoxicationMusicEvent(music.MusicTape, music.Sound), args.Player);
    }

    private void StartMusic(EntityUid target, IntoxicationMusicComponent state, ReagentIntoxicationMusic music)
    {
        if (state.Active == music)
            return;

        state.Active = music;
        if (TryComp(target, out ActorComponent? actor))
            RaiseNetworkEvent(new IntoxicationMusicEvent(music.MusicTape, music.Sound), actor.PlayerSession);
    }

    private void StopMusic(EntityUid target, IntoxicationMusicComponent state)
    {
        if (state.Active == null)
            return;
        state.Active = null;
        if (TryComp(target, out ActorComponent? actor))
            RaiseNetworkEvent(new IntoxicationMusicEvent(null, null), actor.PlayerSession);
    }
}
