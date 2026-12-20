using System.Numerics;
using Content.Shared._Sunrise.Audio;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Client.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Audio;

/// <summary>
/// Применяет настройки микшера к источнику звука, сохраняя исходные параметры для сетевых
/// обновлений, затухания и последующего восстановления громкости.
/// </summary>
public sealed partial class SoundCategorySystem : EntitySystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;

    private readonly SoundCategoryMixer _mixer = new();
    private readonly Dictionary<EntityUid, SoundCategory> _streams = new();
    private int _bypassDepth;

    public override void Initialize()
    {
        base.Initialize();
        LoadRules();

        Bind(SoundCategory.Footsteps, SunriseCCVars.FootstepsVolume);
        Bind(SoundCategory.Combat, SunriseCCVars.CombatVolume);
        Bind(SoundCategory.Voice, SunriseCCVars.VoiceVolume);
        Bind(SoundCategory.Announcements, SunriseCCVars.AnnouncementsVolume);
        Bind(SoundCategory.Effects, SunriseCCVars.EffectsVolume);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _audio.ProcessStreamOverride -= ProcessStream;
        _streams.Clear();
    }

    private void Bind(SoundCategory category, CVarDef<float> cvar)
    {
        Subs.CVar(_cfg, cvar, value => OnCategoryVolumeChanged(category, value), true);
    }

    private void OnCategoryVolumeChanged(SoundCategory category, float value)
    {
        var wasActive = _mixer.Active;
        _mixer.SetGain(category, value);
        if (_mixer.Active == wasActive)
            return;

        // При стандартных настройках обработку целиком выполняет движок.
        if (_mixer.Active)
            _audio.ProcessStreamOverride += ProcessStream;
        else
            _audio.ProcessStreamOverride -= ProcessStream;
    }

    private void LoadRules()
    {
        _mixer.ClearRules();
        foreach (var rule in _proto.EnumeratePrototypes<SoundCategoryPrototype>())
        {
            foreach (var path in rule.Paths)
                _mixer.AddPath(path, rule.Category);

            foreach (var collection in rule.Collections)
            {
                foreach (var file in _proto.Index(collection).PickFiles)
                    _mixer.AddFile(file.ToString(), rule.Category);
            }
        }

        _mixer.SortPaths();
    }

    [SubscribeLocalEvent]
    private void OnReload(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<SoundCategoryPrototype>() && !args.WasModified<SoundCollectionPrototype>())
            return;

        LoadRules();
        foreach (var uid in _streams.Keys)
        {
            if (TryComp<AudioComponent>(uid, out var audio))
                _streams[uid] = _mixer.Resolve(audio.FileName);
        }
    }

    [SubscribeLocalEvent]
    private void OnInit(EntityUid uid, AudioComponent audio, ComponentInit args)
    {
        if (_bypassDepth == 0)
            _streams[uid] = _mixer.Resolve(audio.FileName);
    }

    [SubscribeLocalEvent]
    private void OnRemove(EntityUid uid, AudioComponent audio, ComponentRemove args)
    {
        _streams.Remove(uid);
    }

    /// <summary>
    /// Пропускает создаваемые внутри блока потоки, громкостью которых управляет другая система.
    /// </summary>
    public BypassScope Bypass()
    {
        _bypassDepth++;
        return new BypassScope(this);
    }

    public readonly struct BypassScope(SoundCategorySystem system) : IDisposable
    {
        public void Dispose()
        {
            system._bypassDepth--;
        }

    }

    /// <summary>
    /// Повторяет пространственную обработку AudioSystem.ProcessStream. Движок вызывает этот
    /// обработчик и при старте предсказанного звука, и параллельно для уже играющих потоков.
    /// Весь поиск по прототипам выполняется заранее в основном потоке.
    /// </summary>
    internal void ProcessStream(EntityUid uid, AudioComponent audio, TransformComponent xform, MapCoordinates listener)
    {
        if (!audio.Started)
        {
            audio.Started = true;
            audio.StartPlaying();
        }

        if (xform.MapID != listener.MapId && !(audio.Global && xform.MapID == MapId.Nullspace))
        {
            audio.Gain = 0f;
            return;
        }

        var category = _streams.GetValueOrDefault(uid);
        if (audio.Global)
        {
            audio.Gain = _mixer.GetGain(category, audio.Params.Volume, audio.Global);
            return;
        }

        var parent = xform.ParentUid;
        var position = (audio.Flags & AudioFlags.GridAudio) != 0
            ? _map.GetGridPosition(parent)
            : _transform.GetWorldPosition(uid);
        var delta = position - listener.Position;
        var distance = delta.Length();
        if (_audio.GetAudioDistance(distance) > audio.MaxDistance)
        {
            audio.Gain = 0f;
            return;
        }

        if (distance is > 0f and < 0.01f)
        {
            position = listener.Position;
            delta = Vector2.Zero;
            distance = 0f;
        }

        // Без EFX окклюзия ослабляет gain, поэтому её нужно применить после восстановления с нуля.
        audio.Gain = _mixer.GetGain(category, audio.Params.Volume, audio.Global);
        audio.Occlusion = (audio.Flags & AudioFlags.NoOcclusion) != 0
            ? 0f
            : _audio.GetOcclusion(listener, delta, distance, parent);
        audio.Position = position;

        if (_physicsQuery.TryComp(parent, out var physics))
            audio.Velocity = _physics.GetMapLinearVelocity(parent, physics);
    }
}
