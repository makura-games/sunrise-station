using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Combat.MartialArts.Systems;

public sealed partial class SharedMartialPrototypeSystem : EntitySystem
{
    [Dependency] private IComponentFactory _componentFactory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    /// <summary>Последняя целиком проверенная версия прототипов. При ошибке перезагрузки остаётся прежней.</summary>
    public MartialCatalog Catalog { get; private set; } = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        ReloadCatalog();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        var martialPrototypesModified = args.WasModified<MartialRulesPrototype>() || args.WasModified<MartialArtPrototype>()
            || args.WasModified<MartialMovePrototype>() || args.WasModified<MartialPassivePrototype>();

        if (martialPrototypesModified)
            ReloadCatalog();
        else if (args.TryGetModified<EntityPrototype>(out var modifiedEntities))
            ValidateEntities(modifiedEntities
                .Select(id => _prototypes.TryIndex<EntityPrototype>(id, out var prototype) ? prototype : null)
                .OfType<EntityPrototype>());
    }

    /// <summary>Возвращает настройки школы, предпочитая явно заданные значения школы значениям из Rules.</summary>
    public MartialSettings ResolveSettings(ProtoId<MartialArtPrototype> id)
    {
        var art = Catalog.Arts[id];
        return ResolveSettings(art, Catalog.Rules[art.Rules]);
    }

    private static MartialSettings ResolveSettings(MartialArtPrototype art, MartialRulesPrototype rules)
    {
        return new(art.ExclusiveGroup ?? rules.ExclusiveGroup, art.ComboWindow ?? rules.ComboWindow,
            art.HistorySize ?? rules.HistorySize, art.Consume ?? rules.Consume, art.ResetOn ?? rules.ResetOn);
    }

    /// <summary>Пытается получить прототип боевого искусства по его идентификатору.</summary>
    public bool TryGetArt(ProtoId<MartialArtPrototype> id, [NotNullWhen(true)] out MartialArtPrototype? art)
        => Catalog.Arts.TryGetValue(id, out art);

    /// <summary>
    /// Проверяет, входит ли приём в активную школу и разрешён ли он при ограниченном знании.
    /// Не проверяет условия выполнения самого приёма.
    /// </summary>
    public bool CanUseMove(EntityUid user, ProtoId<MartialMovePrototype> move)
        => TryComp<MartialKnowledgeComponent>(user, out var knowledge) && knowledge.Active is { } style
            && Catalog.Arts.TryGetValue(style, out var art)
            && Array.IndexOf(art.Moves, move) >= 0
            && Catalog.Moves.TryGetValue(move, out var prototype)
            && (!knowledge.Restricted || !prototype.FullOnly);

    /// <summary>
    /// Проверяет, входит ли пассивная способность в активную школу и разрешена ли она при ограниченном знании.
    /// Не проверяет условия срабатывания способности.
    /// </summary>
    public bool CanUsePassive(EntityUid user, ProtoId<MartialPassivePrototype> passive)
        => TryComp<MartialKnowledgeComponent>(user, out var knowledge) && knowledge.Active is { } style
            && Catalog.Arts.TryGetValue(style, out var art)
            && Array.IndexOf(art.Passives, passive) >= 0
            && Catalog.Passives.TryGetValue(passive, out var prototype)
            && (!knowledge.Restricted || !prototype.FullOnly);

    private void ReloadCatalog()
    {
        var candidate = new MartialCatalog(_prototypes.GetInstances<MartialArtPrototype>(),
            _prototypes.GetInstances<MartialRulesPrototype>(), _prototypes.GetInstances<MartialMovePrototype>(),
            _prototypes.GetInstances<MartialPassivePrototype>());
        ValidateCatalog(candidate);
        ValidateEntities(_prototypes.EnumeratePrototypes<EntityPrototype>());
        Catalog = candidate;
    }

    /// <summary>Проверяет связанную версию без публикации и изменения действующих эффектов.</summary>
    public void ValidateCatalog(MartialCatalog candidate)
    {
        ValidateRules(candidate);
        ValidateMoves(candidate);
        ValidateArts(candidate);
    }

    private static void ValidateMoves(MartialCatalog candidate)
    {
        var errors = new List<string>();
        foreach (var move in candidate.Moves.Values)
            errors.AddRange(move.Validate());
        foreach (var passive in candidate.Passives.Values)
            errors.AddRange(passive.Validate());
        if (errors.Count != 0)
            throw new InvalidOperationException(string.Join(Environment.NewLine, errors));
    }

    private static void ValidateRules(MartialCatalog candidate)
    {
        Check(candidate.Rules.ContainsKey("SunriseBaseRules"), "SunriseBaseRules", "missing base rules");
        foreach (var rules in candidate.Rules.Values)
        {
            Check(ValidDuration(rules.ComboWindow), rules.ID, $"ComboWindow = {rules.ComboWindow}");
            Check(rules.HistorySize > 0, rules.ID, $"HistorySize = {rules.HistorySize}");
            Check(!string.IsNullOrWhiteSpace(rules.ExclusiveGroup), rules.ID, $"ExclusiveGroup = '{rules.ExclusiveGroup}'");
        }
    }

    private void ValidateArts(MartialCatalog candidate)
    {
        foreach (var art in candidate.Arts.Values)
        {
            Check(candidate.Rules.ContainsKey(art.Rules), art.ID, $"Rules = {art.Rules}");
            var settings = ResolveSettings(art, candidate.Rules[art.Rules]);
            Check(ValidDuration(settings.ComboWindow), art.ID, $"ComboWindow = {settings.ComboWindow}");
            Check(settings.HistorySize > 0, art.ID, $"HistorySize = {settings.HistorySize}");
            Check(!string.IsNullOrWhiteSpace(settings.Group), art.ID, $"ExclusiveGroup = '{settings.Group}'");
            Check(art.Moves.Length > 0 || art.Passives.Length > 0, art.ID, "expected at least one move or passive");
            Check(art.Moves.Distinct().Count() == art.Moves.Length, art.ID, "duplicate move references");
            Check(art.Passives.Distinct().Count() == art.Passives.Length, art.ID, "duplicate passive references");
            foreach (var id in art.Moves)
                Check(candidate.Moves.TryGetValue(id, out var move) && move.Sequence.Length <= settings.HistorySize,
                    art.ID, $"unknown move or history too short for {id}");
            foreach (var id in art.Passives)
                Check(candidate.Passives.ContainsKey(id), art.ID, $"Passives = {id}");

            for (var i = 0; i < art.Moves.Length; i++)
            for (var j = i + 1; j < art.Moves.Length; j++)
            {
                var first = candidate.Moves[art.Moves[i]];
                var second = candidate.Moves[art.Moves[j]];
                Check(first.Priority != second.Priority || first.TargetPolicy != second.TargetPolicy || first.MaxGap != second.MaxGap
                    || first.MaxDuration != second.MaxDuration || !SameSequence(first.Sequence, second.Sequence)
                    || first.Conditions.Length != 0 || second.Conditions.Length != 0
                    || first.UserConditions.Length != 0 || second.UserConditions.Length != 0, first.ID,
                    $"ambiguous sequence with {second.ID}");
                WarnUnreachablePrefix(art, first, second, settings);
                WarnUnreachablePrefix(art, second, first, settings);
            }
        }
    }

    private void ValidateEntities(IEnumerable<EntityPrototype> entityPrototypes)
    {
        foreach (var proto in entityPrototypes)
        {
            if (proto.TryComp<SunriseTeachMartialArtComponent>(out var book, _componentFactory))
            {
                _prototypes.Index(book.Style);
                Check(ValidDuration(book.DoAfter), proto.ID, $"DoAfter = {book.DoAfter}");
                Check(book.Uses > 0, proto.ID, $"Uses = {book.Uses}");
                Check(book.LearningSteps > 0, proto.ID, $"LearningSteps = {book.LearningSteps}");
                Check(book.StepDelayMin >= 0, proto.ID, $"StepDelayMin = {book.StepDelayMin}");
                Check(book.StepDelayMax >= book.StepDelayMin, proto.ID, $"StepDelayMax = {book.StepDelayMax} below {book.StepDelayMin}");
                Check(book.StepDelayMax < int.MaxValue, proto.ID, $"StepDelayMax = {book.StepDelayMax}");
                Check(Enum.IsDefined(book.ProgressScope), proto.ID, $"ProgressScope = {book.ProgressScope}");
                if (book.ProgressGroup != null)
                {
                    Check(!string.IsNullOrWhiteSpace(book.ProgressGroup), proto.ID, $"ProgressGroup = '{book.ProgressGroup}'");
                    Check(book.ProgressScope == MartialProgressScope.Reader, proto.ID, $"ProgressScope = {book.ProgressScope} with ProgressGroup");
                }
                Check(!proto.Components.ContainsKey("SpawnItemsOnUse"), proto.ID, "SpawnItemsOnUse conflicts with teaching");
                if (book.Remains is { } remains)
                    _prototypes.Index(remains);
            }

            if (proto.TryComp<SunriseGrantMartialArtComponent>(out var source, _componentFactory))
            {
                _prototypes.Index(source.Style);
                Check(source.GrantMode == MartialGrantMode.Equipped || source.Slots.Count == 0,
                    proto.ID, "slots require equipped source");
                Check(source.GrantMode != MartialGrantMode.Equipped || source.RemoveOnUnequip,
                    proto.ID, "equipped grants must be temporary");
            }
        }
    }

    private static bool SameSequence(MartialStep[] left, MartialStep[] right)
    {
        if (left.Length != right.Length)
            return false;

        for (var i = 0; i < left.Length; i++)
        {
            if (!SameStep(left[i], right[i]))
                return false;
        }

        return true;
    }

    private static bool SameStep(MartialStep first, MartialStep second)
        => first.Kind == second.Kind && first.MinStage == second.MinStage && first.MaxStage == second.MaxStage
            && first.StageChanged == second.StageChanged && first.MinGap == second.MinGap
            && first.MaxGap == second.MaxGap && first.RequireDamage == second.RequireDamage;

    private void WarnUnreachablePrefix(MartialArtPrototype art, MartialMovePrototype shorter,
        MartialMovePrototype longer, MartialSettings settings)
    {
        if (shorter.Sequence.Length >= longer.Sequence.Length || shorter.MatchMode != MartialMatchMode.Immediate
            || shorter.FullOnly || longer.FullOnly || shorter.Conditions.Length != 0 || longer.Conditions.Length != 0
            || shorter.UserConditions.Length != 0 || longer.UserConditions.Length != 0
            || shorter.TargetPolicy != longer.TargetPolicy || shorter.Cooldown > 0 || shorter.CooldownGroup != null
            || (shorter.Consume ?? settings.Consume) == MartialConsume.None
            || !ShorterCoversLongerTiming(shorter, longer, settings.ComboWindow))
            return;

        for (var i = 0; i < shorter.Sequence.Length; i++)
        {
            if (!SameStep(shorter.Sequence[i], longer.Sequence[i]))
                return;
        }

        Log.Warning("Martial art {Art} move {ShortMove} consumes the prefix of {LongMove} before it can match",
            art.ID, shorter.ID, longer.ID);
    }

    private static bool ShorterCoversLongerTiming(MartialMovePrototype shorter, MartialMovePrototype longer,
        float comboWindow)
    {
        var shorterMaxGap = Math.Min(shorter.MaxGap ?? comboWindow, comboWindow);
        var longerMaxGap = Math.Min(longer.MaxGap ?? comboWindow, comboWindow);
        if (shorterMaxGap < longerMaxGap)
            return false;

        var maximumPrefixDuration = (shorter.Sequence.Length - 1) * comboWindow;
        var shorterMaxDuration = Math.Min(shorter.MaxDuration ?? maximumPrefixDuration, maximumPrefixDuration);
        var longerMaxDuration = Math.Min(longer.MaxDuration ?? maximumPrefixDuration, maximumPrefixDuration);
        return shorterMaxDuration >= longerMaxDuration;
    }

    private static bool ValidDuration(float value) => value > 0 && MartialMovePrototype.ValidTime(value);

    private static void Check(bool valid, string id, string reason)
    {
        if (!valid)
            throw new InvalidOperationException($"Martial arts prototype {id}: {reason}");
    }
}

public readonly record struct MartialSettings(string Group, float ComboWindow, int HistorySize,
    MartialConsume Consume, MartialReset[] ResetOn);

public sealed record MartialCatalog(
    FrozenDictionary<string, MartialArtPrototype> Arts,
    FrozenDictionary<string, MartialRulesPrototype> Rules,
    FrozenDictionary<string, MartialMovePrototype> Moves,
    FrozenDictionary<string, MartialPassivePrototype> Passives);
