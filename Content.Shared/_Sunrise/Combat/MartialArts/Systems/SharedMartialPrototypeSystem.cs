using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Effects;
using Content.Shared._Sunrise.Combat.MartialArts.Modifiers;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared.StatusEffectNew.Components;
using Robust.Shared.Prototypes;
using Kind = Content.Shared._Sunrise.Combat.MartialArts.Conditions.MartialConditionKind;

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
            || args.WasModified<MartialMovePrototype>() || args.WasModified<MartialPassivePrototype>()
            || args.WasModified<MartialModifierPrototype>() || args.WasModified<MartialEffectSetPrototype>();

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
            _prototypes.GetInstances<MartialEffectSetPrototype>(), _prototypes.GetInstances<MartialModifierPrototype>(),
            _prototypes.GetInstances<MartialPassivePrototype>());
        ValidateCatalog(candidate);
        ValidateEntities(_prototypes.EnumeratePrototypes<EntityPrototype>());
        var index = new MartialPassiveIndex(candidate);
        Catalog = candidate;
        Passives = index;
    }

    /// <summary>Проверяет связанную версию без публикации и изменения действующих эффектов.</summary>
    public void ValidateCatalog(MartialCatalog candidate)
    {
        ValidateRules(candidate);
        ValidateMoves(candidate);
        ValidateArts(candidate);
        ValidateEffectGraph(candidate);
    }

    private static void ValidateMoves(MartialCatalog candidate)
    {
        var errors = new List<string>();
        foreach (var move in candidate.Moves.Values)
            errors.AddRange(move.Validate());
        if (errors.Count != 0)
            throw new InvalidOperationException(string.Join(Environment.NewLine, errors));
    }

    private static void ValidateRules(MartialCatalog candidate)
    {
        Check(candidate.Rules.ContainsKey("SunriseBaseRules"), "SunriseBaseRules", "missing base rules");
        var baseline = candidate.Rules["SunriseBaseRules"];
        foreach (var stat in Enum.GetValues<MartialStat>())
            Check(stat == MartialStat.IncomingDamage || baseline.Limits.ContainsKey(stat), baseline.ID, $"missing Limits[{stat}]");

        foreach (var rules in candidate.Rules.Values)
        {
            Check(float.IsFinite(rules.StationaryThreshold) && rules.StationaryThreshold >= 0,
                rules.ID, $"StationaryThreshold = {rules.StationaryThreshold}");
            Check(ValidDuration(rules.ComboWindow), rules.ID, $"ComboWindow = {rules.ComboWindow}");
            Check(rules.HistorySize > 0, rules.ID, $"HistorySize = {rules.HistorySize}");
            Check(!string.IsNullOrWhiteSpace(rules.ExclusiveGroup), rules.ID, $"ExclusiveGroup = '{rules.ExclusiveGroup}'");
            foreach (var (stat, limit) in rules.Limits)
            {
                Check(Enum.IsDefined(stat), rules.ID, $"Limits[{stat}]");
                var (min, max) = stat switch
                {
                    MartialStat.AttackRate => (0.5f, 4f),
                    MartialStat.Damage => (0.5f, 3f),
                    MartialStat.MovementSpeed => (0.2f, 1.5f),
                    MartialStat.ExtraDamage => (-20f, 20f),
                    MartialStat.ExtraAttackRate => (-4f, 4f),
                    _ => (0f, float.MaxValue),
                };
                if (baseline.Limits.TryGetValue(stat, out var hard))
                {
                    min = Math.Max(min, hard.Min);
                    max = Math.Min(max, hard.Max);
                }
                var neutral = stat is MartialStat.ExtraDamage or MartialStat.ExtraAttackRate ? 0f : 1f;
                Check(limit.Min >= min && limit.Min <= neutral && limit.Max >= neutral && limit.Max <= max,
                    rules.ID, $"Limits[{stat}] must include {neutral} and stay within [{min}, {max}]");
            }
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
                    || !SameConditions(first.Conditions, second.Conditions), first.ID,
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

    private void ValidateEffectGraph(MartialCatalog candidate)
    {
        var visiting = new HashSet<string>();
        var effectPath = new List<string>();
        var checkedSets = new Dictionary<string, (int Count, int Depth)>();

        foreach (var mod in candidate.Modifiers.Values)
        {
            Check(Enum.IsDefined(mod.Stat), mod.ID, $"Stat = {mod.Stat}");
            Check(mod.Operation == MartialOperation.Add || mod.Operation == MartialOperation.Multiply
                && mod.Stat is not (MartialStat.ExtraDamage or MartialStat.ExtraAttackRate), mod.ID,
                $"Operation = {mod.Operation} for {mod.Stat}");
            Check(mod.Stacking is MartialStacking.Refresh or MartialStacking.Stack or MartialStacking.Independent,
                mod.ID, $"Stacking = {mod.Stacking}");
            Check(mod.Scope == null, mod.ID, "Scope is obsolete, use Subject on MartialApplyModifier");
            var expiry = mod.Stacking == MartialStacking.Independent ? MartialExpiry.Independent : MartialExpiry.Shared;
            Check(mod.Expiry == null || mod.Expiry == expiry, mod.ID, $"Expiry = {mod.Expiry} for {mod.Stacking}");
            Check(ValidDuration(mod.Duration) && TimeSpan.FromSeconds(mod.Duration) > TimeSpan.Zero, mod.ID, $"Duration = {mod.Duration}");
            Check(mod.Stacking == MartialStacking.Stack ? mod.MaxStacks > 0 : mod.MaxStacks == 1, mod.ID, $"MaxStacks = {mod.MaxStacks}");
            ValidateValue(mod.ID, mod.Value);
        }

        foreach (var set in candidate.Sets.Values)
            Visit(set, out _);

        foreach (var move in candidate.Moves.Values)
        {
            ValidateConditions(move.ID, move.Conditions);
            if (move.Power != null)
                ValidateValue($"{move.ID}.Power", move.Power);
            if (move.StaminaCost != null)
                ValidateValue($"{move.ID}.StaminaCost", move.StaminaCost);
            var count = ValidateEffects(move.ID, move.Effects, out _);
            if (move.StaminaCost != null)
                count++;
            Check(count <= MartialMovePrototype.MaxOperations, move.ID,
                $"Effects.Count including StaminaCost = {count}, maximum {MartialMovePrototype.MaxOperations}");
        }

        foreach (var passive in candidate.Passives.Values)
        {
            foreach (var error in passive.Validate())
                throw new InvalidOperationException(error);
            ValidateConditions(passive.ID, passive.Conditions);
            if (passive.Mode == MartialPassiveMode.Reactive)
                ValidateEffects(passive.ID, passive.Effects, out _);
            ValidatePassiveContext(candidate, passive);
        }

        int Visit(MartialEffectSetPrototype set, out int depth)
        {
            if (checkedSets.TryGetValue(set.ID, out var cached))
            {
                Check(effectPath.Count + cached.Depth <= 16, set.ID, "effect set nesting exceeds 16");
                depth = cached.Depth;
                return cached.Count;
            }
            if (!visiting.Add(set.ID))
                throw new InvalidOperationException($"Martial arts prototype cycle: {string.Join(" -> ", effectPath)} -> {set.ID}");
            Check(effectPath.Count < 16, set.ID, "effect set nesting exceeds 16");
            effectPath.Add(set.ID);
            ValidateConditions(set.ID, set.Conditions);
            var count = ValidateEffects(set.ID, set.Effects, out depth);
            effectPath.RemoveAt(effectPath.Count - 1);
            visiting.Remove(set.ID);
            checkedSets.Add(set.ID, (count, depth));
            return count;
        }

        int ValidateEffects(string path, MartialEffect[] effects, out int maxDepth, int nesting = 1, bool allowEmpty = false)
        {
            Check(allowEmpty || effects.Length > 0, path, "effect list cannot be empty");
            Check(nesting <= MartialMovePrototype.MaxDepth, path, "effect nesting exceeds 16");
            var count = 0;
            maxDepth = 1;
            for (var i = 0; i < effects.Length; i++)
            {
                var effect = effects[i];
                var id = $"{path}.Effects[{i}]";
                count++;
                Check(Enum.IsDefined(effect.Subject), id, "invalid effect subject");
                ValidateConditions(id, effect.Conditions);
                switch (effect)
                {
                    case MartialBranch branch:
                        Check(branch.Flag == null || !string.IsNullOrWhiteSpace(branch.Flag), id, "invalid branch flag");
                        count += ValidateEffects($"{id}.Then", branch.Then, out var thenDepth, nesting + 1, true);
                        count += ValidateEffects($"{id}.Else", branch.Else, out var elseDepth, nesting + 1, true);
                        maxDepth = Math.Max(maxDepth, Math.Max(thenDepth, elseDepth) + 1);
                        break;
                    case MartialRunSet run:
                        Check(candidate.Sets.ContainsKey(run.Set), id, $"Set = {run.Set}");
                        count += Visit(candidate.Sets[run.Set], out var nestedDepth);
                        maxDepth = Math.Max(maxDepth, nestedDepth + 1);
                        break;
                    case MartialApplyModifier apply:
                        Check(candidate.Modifiers.ContainsKey(apply.Modifier), id, $"Modifier = {apply.Modifier}");
                        Check(apply.SourceId == null || !string.IsNullOrWhiteSpace(apply.SourceId), id, "empty SourceId");
                        break;
                    case MartialKnockdown knockdown:
                        Check(ValidDuration(knockdown.Duration), id, $"Knockdown.Duration = {knockdown.Duration}");
                        break;
                    case MartialTimedEffect timed:
                        Check(ValidDuration(timed.Duration), id, $"{timed.GetType().Name}.Duration = {timed.Duration}");
                        if (timed is MartialApplyStatus appliedStatus)
                            ValidateStatus(id, appliedStatus.Status);
                        break;
                    case MartialRemoveStatus status:
                        ValidateStatus(id, status.Status);
                        break;
                    case MartialDamage direct:
                        Check(_prototypes.HasIndex(direct.DamageType), id, $"DamageType = {direct.DamageType}");
                        ValidateValue(id, direct.Amount);
                        break;
                    case MartialStaminaEffect damage:
                        ValidateValue(id, damage.Amount);
                        break;
                    case MartialSetGrabStage stage:
                        Check(stage.Stage is SunriseGrabStage.Hard or SunriseGrabStage.Suffocate, id, "invalid grab stage");
                        break;
                    case MartialThrow throwing:
                        Check(Positive(throwing.Distance), id, $"Throw.Distance = {throwing.Distance}");
                        Check(Positive(throwing.Speed), id, $"Throw.Speed = {throwing.Speed}");
                        break;
                    case MartialTransferItem transfer:
                        Check(Enum.IsDefined(transfer.Recipient) && transfer.Recipient != transfer.Subject,
                            id, "invalid item recipient");
                        break;
                    case MartialSetFlag flag:
                        Check(!string.IsNullOrWhiteSpace(flag.Flag), id, "invalid flag");
                        break;
                    case MartialAddCounter counter:
                        ValidateCounter(id, true, counter.Counter, counter.Scope, counter.Subject);
                        ValidateValue(id, counter.Amount);
                        break;
                    case MartialResetCounter counter:
                        ValidateCounter(id, true, counter.Counter, counter.Scope, counter.Subject);
                        break;
                    case MartialEmote emote:
                        Check(_prototypes.HasIndex(emote.Emote), id, $"Emote = {emote.Emote}");
                        break;
                    case MartialPlaySound sound:
                        Check(sound.Sound != null, id, "missing sound");
                        break;
                    case MartialStand or MartialDropItem or MartialReleaseGrab or MartialStopSprint:
                        break;
                    default:
                        throw new InvalidOperationException($"{id}: unsupported effect {effect.GetType().Name}");
                    case MartialPopup popup:
                        Check(!string.IsNullOrWhiteSpace(popup.Message), id, "missing popup message");
                        break;
                }
                Check(count <= MartialMovePrototype.MaxOperations, id, $"Effects.Count = {count}, maximum {MartialMovePrototype.MaxOperations}");
                Check(maxDepth <= MartialMovePrototype.MaxDepth, id, "expanded effect nesting exceeds 16");
            }
            return count;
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

    private static bool SameConditions(MartialCondition[] left, MartialCondition[] right)
    {
        if (left.Length != right.Length)
            return false;

        var matched = new bool[right.Length];
        foreach (var first in left)
        {
            var found = false;
            for (var i = 0; i < right.Length; i++)
            {
                var second = right[i];
                if (matched[i] || first.Kind != second.Kind || first.EffectiveSubject != second.EffectiveSubject
                    || first.Sample.GetValueOrDefault() != second.Sample.GetValueOrDefault()
                    || first.Scope.GetValueOrDefault() != second.Scope.GetValueOrDefault() || first.Invert != second.Invert
                    || first.Min != second.Min || first.Max != second.Max || first.MinStage != second.MinStage
                    || first.MaxStage != second.MaxStage || first.Slot != second.Slot || first.Tag != second.Tag
                    || first.Status != second.Status || first.Counter != second.Counter || first.Radius != second.Radius
                    || !SameConditions(first.Conditions, second.Conditions))
                    continue;

                matched[i] = true;
                found = true;
                break;
            }

            if (!found)
                return false;
        }

        return true;
    }

    /// <summary>Проверяет дерево условий при загрузке приёмов и пассивных способностей.</summary>
    public void ValidateConditions(string id, MartialCondition[] conditions)
        => ValidateConditions(id, conditions, 1);

    private void ValidateConditions(string path, MartialCondition[] conditions, int depth)
    {
        for (var i = 0; i < conditions.Length; i++)
        {
            var id = $"{path}.Conditions[{i}]";
            var c = conditions[i];
            Check(depth <= 16 && Enum.IsDefined(c.Kind), id, "invalid condition or nesting exceeds 16");
            ValidateParticipants(id, c);
            ValidateBounds(id, c);
            ValidateFields(id, c);
            if (c.Conditions.Length > 0)
                ValidateConditions(id, c.Conditions, depth + 1);
        }
    }

    private static void ValidateParticipants(string id, MartialCondition c)
    {
        if (c.Kind is Kind.All or Kind.Any or Kind.Not)
        {
            Check(c.Subject == null && c.Sample == null, id, "logical groups cannot define subject or sample");
            Check(c.Kind == Kind.Not ? c.Conditions.Length == 1 : c.Conditions.Length > 0,
                id, "All/Any require children, Not requires one child");
            return;
        }

        Check(c.Conditions.Length == 0, id, "only groups accept nested conditions");
        Check(Enum.IsDefined(c.EffectiveSubject) && Enum.IsDefined(c.Sample.GetValueOrDefault()),
            id, "invalid condition subject or sample");
        if (c.Sample == MartialSample.Snapshot)
            Check(c.Subject != MartialSubject.Weapon && c.Kind is Kind.Standing or Kind.Down or Kind.Alive
                or Kind.Critical or Kind.Dead or Kind.Holding or Kind.Unarmed or Kind.Speed or Kind.Direction
                or Kind.Distance or Kind.GrabStage or Kind.DifferentEntities, id, "condition has no snapshot data");
    }

    private static void ValidateBounds(string id, MartialCondition c)
    {
        var numeric = c.Kind is Kind.Stamina or Kind.FreeHands or Kind.Direction or Kind.Distance
            or Kind.Speed or Kind.Counter;
        var hasBounds = c.Min != null || c.Max != null;
        Check(c.Kind == Kind.Status || numeric == hasBounds, id, $"invalid bounds for {c.Kind}");
        Check(!(c.Min > c.Max) && ValidBound(c.Kind, c.Min) && ValidBound(c.Kind, c.Max),
            id, $"invalid {c.Kind} range");

        if (c.MinStage != null || c.MaxStage != null)
            Check(c.Kind == Kind.GrabStage && !(c.MinStage > c.MaxStage)
                && (c.MinStage == null || Enum.IsDefined(c.MinStage.Value))
                && (c.MaxStage == null || Enum.IsDefined(c.MaxStage.Value)), id, "invalid grab stage range");
    }

    private static bool ValidBound(Kind kind, float? bound)
    {
        if (bound is not { } value)
            return true;
        if (!float.IsFinite(value))
            return false;
        return kind switch
        {
            Kind.Direction => value is >= 0 and <= 180,
            Kind.FreeHands => value >= 0 && value == MathF.Truncate(value),
            Kind.Counter => true,
            _ => value >= 0,
        };
    }

    private void ValidateFields(string id, MartialCondition c)
    {
        Check(c.Kind == Kind.Equipped ? !string.IsNullOrWhiteSpace(c.Slot) : c.Slot == null, id, "invalid slot");
        ValidateCounter(id, c.Kind == Kind.Counter, c.Counter, c.Scope, c.EffectiveSubject);
        Check(c.Kind == Kind.Status ? c.Status is { } status && _prototypes.HasIndex(status) : c.Status == null,
            id, "invalid status");
        Check(c.Kind == Kind.Territory ? c.Radius is { } radius && Positive(radius) : c.Radius == null,
            id, "invalid territory radius");
        if (c.Tag is { } tag)
            Check(c.Kind is Kind.Weapon or Kind.Equipped or Kind.Tag or Kind.Territory && _prototypes.HasIndex(tag),
                id, "invalid tag");
        else
            Check(c.Kind is not (Kind.Tag or Kind.Territory), id, "missing tag");
    }

    private static void ValidateCounter(string id, bool isCounter, string? name, MartialScope? scope, MartialSubject subject)
    {
        Check(isCounter ? !string.IsNullOrWhiteSpace(name) : name == null && scope == null, id, "invalid counter");
        Check(Enum.IsDefined(scope.GetValueOrDefault()) && (scope != MartialScope.Pair || subject != MartialSubject.Weapon),
            id, "pair counters require a user or target");
    }

    private void ValidateValue(string id, MartialValue value, int depth = 1)
    {
        ValidateCounter(id, value.Source == MartialSource.Counter, value.Counter, value.Scope, value.Subject);
        Check(depth <= 16, id, $"Operand depth = {depth}");
        Check(value.Constant.HasValue != value.Source.HasValue, id, $"Constant = {value.Constant}, Source = {value.Source}, expected exactly one");
        Check(float.IsFinite(value.Constant ?? 0), id, $"Constant = {value.Constant}");
        Check(float.IsFinite(value.Exponent), id, $"Exponent = {value.Exponent}");
        Check(float.IsFinite(value.Min ?? 0), id, $"Min = {value.Min}");
        Check(float.IsFinite(value.Max ?? 0), id, $"Max = {value.Max}");
        Check(float.IsFinite(value.Scale), id, $"Scale = {value.Scale}");
        Check(float.IsFinite(value.Offset), id, $"Offset = {value.Offset}");
        Check(!(value.Min > value.Max), id, $"Min = {value.Min} exceeds Max = {value.Max}");
        Check(Enum.IsDefined(value.Subject), id, $"Subject = {value.Subject}");
        if (value.Source is { } source)
            Check(Enum.IsDefined(source), id, $"Source = {source}");
        if (value.Operation is { } operation)
            Check(Enum.IsDefined(operation), id, $"Operation = {operation}");
        Check(value.Operation.HasValue == (value.Operand != null), id, $"Operation = {value.Operation}, Operand present = {value.Operand != null}");
        Check((value.Source == MartialSource.RemainingStatus) == value.Status.HasValue, id, $"Status = {value.Status} for {value.Source}");
        if (value.Status is { } status)
            Check(_prototypes.HasIndex(status), id, $"Status = {status}");
        Check((value.Source == MartialSource.RandomRange) == (value.Range != null), id, $"Range present = {value.Range != null} for {value.Source}");
        if (value.Range is { } range)
        {
            Check(float.IsFinite(range.Min), id, $"Range.Min = {range.Min}");
            Check(float.IsFinite(range.Max), id, $"Range.Max = {range.Max}");
            Check(range.Min <= range.Max, id, $"Range.Min = {range.Min} exceeds Range.Max = {range.Max}");
            Check(float.IsFinite(range.Max - range.Min), id, $"Range width = {range.Max - range.Min}");
        }
        if (value.Operand != null)
            ValidateValue($"{id}.Operand", value.Operand, depth + 1);
    }

    private void ValidateStatus(string id, EntProtoId status)
    {
        Check(_prototypes.HasIndex(status), id, $"Status = {status}");
        var prototype = _prototypes.Index(status);
        Check(prototype.TryComp<StatusEffectComponent>(out _, _componentFactory), id, "status requires StatusEffect component");
    }

    private static bool Positive(float value) => float.IsFinite(value) && value > 0;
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
    FrozenDictionary<string, MartialEffectSetPrototype> Sets,
    FrozenDictionary<string, MartialModifierPrototype> Modifiers,
    FrozenDictionary<string, MartialPassivePrototype> Passives);
