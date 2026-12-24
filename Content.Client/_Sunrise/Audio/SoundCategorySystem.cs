using System.Collections.Frozen;
using System.Linq;
using System.Numerics;
using Content.Shared._Sunrise.Audio;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared._Sunrise.TapePlayer;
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
    [Dependency] private EntityQuery<TapePlayerComponent> _tapePlayerQuery = default!;

    private readonly SoundCategoryMixer _mixer = new();
    private readonly Dictionary<EntityUid, SoundCategoryMixer.Rule> _streams = new();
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

    /// <summary>
    /// Повторяет пространственную обработку AudioSystem.ProcessStream. Движок вызывает этот
    /// обработчик и при старте предсказанного звука, и параллельно для уже играющих потоков.
    /// Весь поиск по прототипам выполняется заранее в основном потоке.
    /// </summary>
    private void ProcessStream(EntityUid uid, AudioComponent audio, TransformComponent xform, MapCoordinates listener)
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

        var parent = xform.ParentUid;
        if (audio.Global)
        {
            audio.Gain = _mixer.GetGain(GetCategory(uid, parent), audio.Params.Volume);
            return;
        }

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
        audio.Gain = _mixer.GetGain(GetCategory(uid, parent), audio.Params.Volume);
        audio.Occlusion = (audio.Flags & AudioFlags.NoOcclusion) != 0
            ? 0f
            : _audio.GetOcclusion(listener, delta, distance, parent);
        audio.Position = position;

        if (_physicsQuery.TryComp(parent, out var physics))
            audio.Velocity = _physics.GetMapLinearVelocity(parent, physics);
    }

    private SoundCategory GetCategory(EntityUid uid, EntityUid parent)
    {
        if (!_streams.TryGetValue(uid, out var rule))
            return SoundCategory.Ignore;

        // Громкость записи задаёт плеер. Остальные звуки устройства сохраняют свои категории.
        if (_tapePlayerQuery.TryComp(parent, out var player) && player.AudioStream == uid)
            return SoundCategory.Ignore;

        if (rule.SourceComponents.Count == 0)
            return rule.Category;

        // У предсказанного звука источник назначается после ComponentInit.
        foreach (var component in rule.SourceComponents)
        {
            if (EntityManager.HasComponent(parent, component))
                return rule.Category;
        }

        return SoundCategory.Effects;
    }

    private void Bind(SoundCategory category, CVarDef<float> cvar)
    {
        Subs.CVar(_cfg, cvar, value => OnCategoryVolumeChanged(category, value), true);
    }

    private void LoadRules()
    {
        _mixer.ClearRules();
        foreach (var prototype in _proto.EnumeratePrototypes<SoundCategoryPrototype>())
        {
            var sources = prototype.SourceComponents
                .Select(component => Factory.GetRegistration(component.Name))
                .ToFrozenSet();
            var rule = new SoundCategoryMixer.Rule(prototype.Category, sources);

            foreach (var path in prototype.Paths)
                AddRule(path, rule, prototype);

            foreach (var collection in prototype.Collections)
            {
                foreach (var file in _proto.Index(collection).PickFiles)
                    AddRule(file.ToString(), rule, prototype);
            }
        }

        _mixer.SortPrefixes();
    }

    private void AddRule(string path, SoundCategoryMixer.Rule rule, SoundCategoryPrototype prototype)
    {
        // Исключение здесь сорвало бы инициализацию систем клиента из-за одного прототипа.
        if (!_mixer.TryAddPath(path, rule, out var existing))
            Log.Error($"Conflicting sound rules for {path}: keeping {existing}, ignoring {rule} from {prototype.ID}");
    }

    public readonly struct BypassScope(SoundCategorySystem system) : IDisposable
    {
        public void Dispose()
        {
            system._bypassDepth--;
        }
    }
}
