using System.Diagnostics.CodeAnalysis;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.SponsorInventory;

/// <summary>
/// Куклы с отметками для предпросмотров спонсорского инвентаря: одна кукла на отметку, общая для всех карточек.
/// </summary>
public sealed partial class SponsorInventoryMarkingDummySystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private MarkingManager _markingManager = default!;
    [Dependency] private SharedVisualBodySystem _visualBody = default!;

    // Пересобранная витрина подхватывает тех же кукол, если их отпустили недавно.
    private static readonly TimeSpan ReleasedLifetime = TimeSpan.FromSeconds(10);

    private readonly Dictionary<string, PooledDummy> _dummies = new();

    // Раса, на которой отметка уже прижилась; null — не подошла ни одна.
    private readonly Dictionary<string, string?> _speciesByMarking = new();
    private readonly List<string> _expired = new();
    private static readonly TimeSpan SpawnInterval = TimeSpan.FromMilliseconds(50);

    private uint _lastSpawnFrame = uint.MaxValue;
    private TimeSpan _lastSpawnTime;

    /// <summary>
    /// Сторона, в которую смотрит кукла спустя time секунд: раз в секунду по часовой стрелке.
    /// </summary>
    public static Direction GetDirection(float time)
    {
        return (Direction)((int)time % 4 * 2);
    }

    /// <summary>
    /// Берёт общую куклу отметки. retryLater — кукла ещё не создана, потому что в этом кадре уже создавали другую.
    /// </summary>
    public bool TryAcquire(string markingId, out EntityUid dummy, out bool retryLater)
    {
        retryLater = false;
        dummy = default;

        if (_dummies.TryGetValue(markingId, out var pooled))
        {
            if (Exists(pooled.Uid))
            {
                pooled.Refs++;
                dummy = pooled.Uid;
                return true;
            }

            _dummies.Remove(markingId);
        }

        if (_speciesByMarking.TryGetValue(markingId, out var knownSpecies) && knownSpecies == null)
            return false;

        if (!_prototype.TryIndex<MarkingPrototype>(markingId, out var marking))
            return false;

        // Кукла — тяжёлая сущность с органами, поэтому за кадр создаём не больше одной.
        // Запасной порог по времени нужен там, где кадры не отрисовываются и счётчик кадров стоит.
        if (_lastSpawnFrame == _timing.CurFrame && _timing.RealTime - _lastSpawnTime < SpawnInterval)
        {
            retryLater = true;
            return false;
        }

        TrySpawnDummy(marking, out var spawned);
        _lastSpawnFrame = _timing.CurFrame;
        _lastSpawnTime = _timing.RealTime;
        if (spawned is not { } uid)
            return false;

        _dummies[markingId] = new PooledDummy(uid) { Refs = 1 };
        dummy = uid;
        return true;
    }

    public void Release(string markingId, EntityUid dummy)
    {
        if (!_dummies.TryGetValue(markingId, out var pooled) || pooled.Uid != dummy)
            return;

        pooled.Refs = Math.Max(0, pooled.Refs - 1);
        if (pooled.Refs == 0)
            pooled.ReleasedAt = _timing.RealTime;
    }

    /// <summary>
    /// Создаёт отдельную куклу с отметкой; удалять её должен вызывающий.
    /// </summary>
    public bool TrySpawnDummy(MarkingPrototype marking, [NotNullWhen(true)] out EntityUid? dummy)
    {
        if (_speciesByMarking.TryGetValue(marking.ID, out var knownSpecies))
        {
            if (knownSpecies == null)
            {
                dummy = null;
                return false;
            }

            if (_prototype.TryIndex<SpeciesPrototype>(knownSpecies, out var known) &&
                TrySpawnOn(known, marking, out dummy))
            {
                return true;
            }

            _speciesByMarking.Remove(marking.ID);
        }

        // Отметки привязаны к группам на органах, поэтому расу ищем перебором один раз и запоминаем.
        foreach (var species in GetPreviewSpecies(marking))
        {
            if (!TrySpawnOn(species, marking, out dummy))
                continue;

            _speciesByMarking[marking.ID] = species.ID;
            return true;
        }

        _speciesByMarking[marking.ID] = null;
        dummy = null;
        return false;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (_dummies.Count == 0)
            return;

        var now = _timing.RealTime;
        foreach (var (markingId, pooled) in _dummies)
        {
            if (pooled.Refs == 0 && now - pooled.ReleasedAt >= ReleasedLifetime)
                _expired.Add(markingId);
        }

        foreach (var markingId in _expired)
        {
            Del(_dummies[markingId].Uid);
            _dummies.Remove(markingId);
        }

        _expired.Clear();
    }

    public override void Shutdown()
    {
        base.Shutdown();

        foreach (var pooled in _dummies.Values)
        {
            Del(pooled.Uid);
        }

        _dummies.Clear();
        _speciesByMarking.Clear();
    }

    private bool TrySpawnOn(SpeciesPrototype species, MarkingPrototype marking, [NotNullWhen(true)] out EntityUid? dummy)
    {
        var spawned = Spawn(species.DollPrototype, MapCoordinates.Nullspace);
        if (TryApplyMarking(spawned, marking))
        {
            dummy = spawned;
            return true;
        }

        Del(spawned);
        dummy = null;
        return false;
    }

    private IEnumerable<SpeciesPrototype> GetPreviewSpecies(MarkingPrototype marking)
    {
        var tried = new HashSet<string>();

        // Группа отметок расы обычно называется как сама раса, поэтому её кукла почти всегда подходит с первой попытки.
        if (marking.GroupWhitelist != null)
        {
            foreach (var group in marking.GroupWhitelist)
            {
                if (_prototype.TryIndex<SpeciesPrototype>(group.Id, out var groupSpecies) && tried.Add(groupSpecies.ID))
                    yield return groupSpecies;
            }
        }

        if (_prototype.TryIndex(HumanoidCharacterProfile.DefaultSpecies, out var defaultSpecies) && tried.Add(defaultSpecies.ID))
            yield return defaultSpecies;

        foreach (var species in _prototype.EnumeratePrototypes<SpeciesPrototype>())
        {
            if (species.RoundStart && tried.Add(species.ID))
                yield return species;
        }
    }

    private bool TryApplyMarking(EntityUid dummy, MarkingPrototype marking)
    {
        if (!_visualBody.TryGatherMarkingsData(dummy, null, out _, out var organMarkings, out _))
            return false;

        var sex = marking.SexRestriction ?? Sex.Male;
        foreach (var (organ, markingData) in organMarkings)
        {
            if (!markingData.Layers.Contains(marking.BodyPart) ||
                !_markingManager.CanBeApplied(markingData.Group, sex, marking))
            {
                continue;
            }

            _visualBody.ApplyMarkings(dummy,
                new()
                {
                    // Collection expression для List компилируется в CollectionsMarshal.SetCount, а он запрещён песочницей.
                    [organ] = new() { [marking.BodyPart] = new List<Marking> { marking.AsMarking() } },
                });
            return true;
        }

        return false;
    }

    private sealed class PooledDummy(EntityUid uid)
    {
        public readonly EntityUid Uid = uid;
        public int Refs;
        public TimeSpan ReleasedAt;
    }
}
