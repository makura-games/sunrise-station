using Content.Shared.Chemistry.Reagent;
using Content.Shared.Body;
using Content.Shared.Nutrition;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared._Sunrise.TapePlayer;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Chemistry;

/// <summary>Связывает музыку реагента с применением и удалением указанного статусного эффекта.</summary>
public sealed partial class IntoxicationMusicSystem : EntitySystem
{
    [Dependency] private IComponentFactory _componentFactory = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;

    private readonly Dictionary<EntityUid, ReagentIntoxicationMusic> _pendingMusic = [];
    private readonly Dictionary<EntityUid, ActiveIntoxicationMusic> _activeMusic = [];

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BodyComponent, IngestingEvent>(OnIngesting);
        SubscribeLocalEvent<StatusEffectComponent, StatusEffectAppliedEvent>(OnStatusEffectApplied);
        SubscribeLocalEvent<StatusEffectComponent, StatusEffectRemovedEvent>(OnStatusEffectRemoved);
        SubscribeLocalEvent<MetaDataComponent, ComponentShutdown>(OnEntityShutdown);
    }

    private void OnIngesting(Entity<BodyComponent> drinker, ref IngestingEvent args)
    {
        ReagentIntoxicationMusic? music = null;

        foreach (var reagent in args.Split.Contents)
        {
            if (!ProtoMan.TryIndex(reagent.Reagent.Prototype, out ReagentPrototype? reagentPrototype)
                || reagentPrototype?.IntoxicationMusic is not { HasSingleSoundSource: true } reagentMusic)
                continue;

            music = reagentMusic;
        }

        if (music == null)
            return;

        var target = drinker.Owner;
        _pendingMusic[target] = music;

        if (_statusEffects.TryGetStatusEffect(target, music.StatusEffect, out var statusEffect)
            && TryComp(statusEffect, out StatusEffectComponent? status)
            && status.Applied)
        {
            StartMusic(target, music);
        }
        else
        {
            StopMusic(target);
        }
    }

    private void OnStatusEffectApplied(Entity<StatusEffectComponent> statusEffect, ref StatusEffectAppliedEvent args)
    {
        if (!_pendingMusic.TryGetValue(args.Target, out var music)
            || MetaData(statusEffect).EntityPrototype?.ID != music.StatusEffect.Id)
            return;

        StartMusic(args.Target, music);
    }

    private void OnStatusEffectRemoved(Entity<StatusEffectComponent> statusEffect, ref StatusEffectRemovedEvent args)
    {
        var statusEffectId = MetaData(statusEffect).EntityPrototype?.ID;

        if (_pendingMusic.TryGetValue(args.Target, out var pendingMusic)
            && pendingMusic.StatusEffect.Id == statusEffectId)
        {
            _pendingMusic.Remove(args.Target);
        }

        if (_activeMusic.TryGetValue(args.Target, out var activeMusic)
            && activeMusic.StatusEffect.Id == statusEffectId)
        {
            StopMusic(args.Target);
        }
    }

    private void OnEntityShutdown(Entity<MetaDataComponent> entity, ref ComponentShutdown args)
    {
        _pendingMusic.Remove(entity.Owner);
        StopMusic(entity.Owner);
    }

    private void StartMusic(EntityUid target, ReagentIntoxicationMusic music)
    {
        if (_activeMusic.TryGetValue(target, out var activeMusic)
            && activeMusic.StatusEffect == music.StatusEffect
            && activeMusic.MusicTape == music.MusicTape
            && activeMusic.Way == music.Way)
            return;

        StopMusic(target);

        SoundSpecifier sound;
        if (music.MusicTape is { } musicTape)
        {
            if (!ProtoMan.TryIndex(musicTape, out EntityPrototype? tapePrototype)
                || tapePrototype == null
                || !tapePrototype.Components.TryGetComponent(_componentFactory, out MusicTapeComponent? tape)
                || tape == null)
                return;

            sound = tape.Sound;
        }
        else if (!string.IsNullOrWhiteSpace(music.Way))
        {
            sound = new SoundPathSpecifier(music.Way);
        }
        else
        {
            return;
        }

        if (_audio.PlayPvs(sound, target) is not { } audio)
            return;

        _activeMusic[target] = new ActiveIntoxicationMusic(music.StatusEffect, music.MusicTape, music.Way, audio.Entity);
    }

    private void StopMusic(EntityUid target)
    {
        if (!_activeMusic.Remove(target, out var activeMusic))
            return;

        _audio.Stop(activeMusic.AudioStream);
    }

    private sealed record ActiveIntoxicationMusic(EntProtoId StatusEffect, string? MusicTape, string? Way, EntityUid AudioStream);
}
