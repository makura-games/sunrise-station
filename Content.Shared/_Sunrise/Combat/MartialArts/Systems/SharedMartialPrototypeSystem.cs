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
    [Dependency] private IPrototypeManager _prototypes = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        Validate(validateMartialPrototypes: true, validateAllEntityPrototypes: true);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        var martialPrototypesModified = args.WasModified<MartialRulesPrototype>() || args.WasModified<MartialArtPrototype>()
            || args.WasModified<MartialMovePrototype>() || args.WasModified<MartialPassivePrototype>()
            || args.WasModified<MartialModifierPrototype>() || args.WasModified<MartialEffectSetPrototype>();

        if (martialPrototypesModified)
            Validate(validateMartialPrototypes: true);

        if (args.TryGetModified<EntityPrototype>(out var modifiedEntities))
            Validate(changedEntityPrototypes: modifiedEntities);
    }

    /// <summary>Возвращает настройки школы, предпочитая явно заданные значения школы значениям из Rules.</summary>
    public MartialSettings ResolveSettings(ProtoId<MartialArtPrototype> id)
    {
        var art = _prototypes.Index(id);
        var rules = _prototypes.Index(art.Rules);
        return new(art.ExclusiveGroup ?? rules.ExclusiveGroup, art.ComboWindow ?? rules.ComboWindow,
            art.HistorySize ?? rules.HistorySize, art.Consume ?? rules.Consume, art.ResetOn ?? rules.ResetOn);
    }

    /// <summary>Пытается получить прототип боевого искусства по его идентификатору.</summary>
    public bool TryGetArt(ProtoId<MartialArtPrototype> id, [NotNullWhen(true)] out MartialArtPrototype? art)
        => _prototypes.TryIndex(id, out art);

    /// <summary>
    /// Проверяет, входит ли приём в активную школу и разрешён ли он при ограниченном знании.
    /// Не проверяет условия выполнения самого приёма.
    /// </summary>
    public bool CanUseMove(EntityUid user, ProtoId<MartialMovePrototype> move)
        => TryComp<MartialKnowledgeComponent>(user, out var knowledge) && knowledge.Active is { } style
            && _prototypes.TryIndex(style, out var art)
            && Array.IndexOf(art.Moves, move) >= 0
            && _prototypes.HasIndex(move)
            && (!knowledge.Restricted || !_prototypes.Index(move).FullOnly);

    /// <summary>
    /// Проверяет, входит ли пассивная способность в активную школу и разрешена ли она при ограниченном знании.
    /// Не проверяет условия срабатывания способности.
    /// </summary>
    public bool CanUsePassive(EntityUid user, ProtoId<MartialPassivePrototype> passive)
        => TryComp<MartialKnowledgeComponent>(user, out var knowledge) && knowledge.Active is { } style
            && _prototypes.TryIndex(style, out var art)
            && Array.IndexOf(art.Passives, passive) >= 0
            && _prototypes.HasIndex(passive)
            && (!knowledge.Restricted || !_prototypes.Index(passive).FullOnly);

    private void Validate(bool validateMartialPrototypes = false, HashSet<string>? changedEntityPrototypes = null,
        bool validateAllEntityPrototypes = false)
    {
        var visiting = new HashSet<string>();
        var effectPath = new List<string>();
        var checkedSets = new Dictionary<string, (int Count, int Depth)>();
        if (validateMartialPrototypes)
        {
            foreach (var rules in _prototypes.EnumeratePrototypes<MartialRulesPrototype>())
            {
                Check(Positive(rules.ComboWindow) && rules.HistorySize > 0 && !string.IsNullOrWhiteSpace(rules.ExclusiveGroup),
                    rules.ID, "invalid defaults");
                foreach (var limit in rules.Limits.Values)
                    Check(float.IsFinite(limit.Min) && float.IsFinite(limit.Max) && limit.Min <= limit.Max, rules.ID, "invalid limits");
            }

            foreach (var art in _prototypes.EnumeratePrototypes<MartialArtPrototype>())
            {
                var settings = ResolveSettings(art.ID);
                Check(settings.HistorySize > 0 && Positive(settings.ComboWindow) && !string.IsNullOrWhiteSpace(settings.Group),
                    art.ID, "invalid settings");
                Check(art.Moves.Distinct().Count() == art.Moves.Length, art.ID, "duplicate move references");
                Check(art.Passives.Distinct().Count() == art.Passives.Length, art.ID, "duplicate passive references");
                foreach (var id in art.Moves)
                    Check(_prototypes.Index(id).Sequence.Length <= settings.HistorySize, art.ID, $"history too short for {id}");
                foreach (var id in art.Passives)
                    _prototypes.Index(id);

                for (var i = 0; i < art.Moves.Length; i++)
                for (var j = i + 1; j < art.Moves.Length; j++)
                {
                    var first = _prototypes.Index(art.Moves[i]);
                    var second = _prototypes.Index(art.Moves[j]);
                    Check(first.Priority != second.Priority || first.TargetPolicy != second.TargetPolicy || first.MaxGap != second.MaxGap
                        || first.MaxDuration != second.MaxDuration || !SameSequence(first.Sequence, second.Sequence)
                        || !SameConditions(first.Conditions, second.Conditions), first.ID,
                        $"ambiguous sequence with {second.ID}");
                    WarnUnreachablePrefix(art, first, second, settings);
                    WarnUnreachablePrefix(art, second, first, settings);
                }
            }

            foreach (var mod in _prototypes.EnumeratePrototypes<MartialModifierPrototype>())
            {
                Check(Positive(mod.Duration) && mod.MaxStacks > 0, mod.ID, "invalid duration or stack count");
                ValidateValue(mod.ID, mod.Value);
            }

            foreach (var set in _prototypes.EnumeratePrototypes<MartialEffectSetPrototype>())
                Visit(set, out _);

            var moves = _prototypes.EnumeratePrototypes<MartialMovePrototype>().ToArray();
            foreach (var move in moves)
            {
                Check(move.Sequence.Length > 0 && NonNegative(move.Cooldown) && OptionalTime(move.MaxGap)
                    && OptionalTime(move.MaxDuration), move.ID, "invalid sequence or timing");
                Check(Enum.IsDefined(move.TargetPolicy) && (move.Consume == null || Enum.IsDefined(move.Consume.Value)),
                    move.ID, "invalid target or consumption policy");
                Check(Enum.IsDefined(move.MatchMode) && NonNegative(move.WaitTime)
                    && (move.MatchMode != MartialMatchMode.WaitForLonger || move.WaitTime > 0),
                    move.ID, "WaitForLonger requires positive waitTime");
                Check(OptionalTime(move.GroupCooldown) && (move.CooldownGroup == null
                    ? move.GroupCooldown == null : !string.IsNullOrWhiteSpace(move.CooldownGroup)),
                    move.ID, "invalid cooldownGroup or groupCooldown");
                foreach (var step in move.Sequence)
                {
                    Check(OptionalTime(step.MinGap) && OptionalTime(step.MaxGap) && !(step.MinGap > step.MaxGap)
                        && !(step.MinStage > step.MaxStage), move.ID, "invalid step bounds");
                    Check(step.Kind is MartialInput.Grab or MartialInput.GrabRepeat
                        || step.MinStage == null && step.MaxStage == null && step.StageChanged == null,
                        move.ID, "grab stage filters require a grab input");
                    Check(!step.RequireDamage || step.Kind is MartialInput.Harm or MartialInput.WeaponHit,
                        move.ID, "damage requirement needs a damaging input");
                }
                ValidateConditions(move.ID, move.Conditions);
                if (move.Power != null)
                    ValidateValue(move.ID, move.Power);
                if (move.StaminaCost != null)
                    ValidateValue(move.ID, move.StaminaCost);
                ValidateEffects(move.ID, move.Effects, out _);
            }

            foreach (var passive in _prototypes.EnumeratePrototypes<MartialPassivePrototype>())
            {
                Check(passive.Trigger.Length > 0 && passive.Chance is >= 0 and <= 1 && NonNegative(passive.Cooldown),
                    passive.ID, "invalid trigger, chance or cooldown");
                ValidateConditions(passive.ID, passive.Conditions);
                ValidateEffects(passive.ID, passive.Effects, out _);
            }
        }

        IEnumerable<EntityPrototype> entityPrototypes = [];
        if (validateAllEntityPrototypes)
            entityPrototypes = _prototypes.EnumeratePrototypes<EntityPrototype>();
        else if (changedEntityPrototypes != null)
        {
            entityPrototypes = changedEntityPrototypes
                .Select(id => _prototypes.TryIndex<EntityPrototype>(id, out var prototype) ? prototype : null)
                .OfType<EntityPrototype>();
        }

        foreach (var proto in entityPrototypes)
        {
            if (proto.TryGetComponent<SunriseTeachMartialArtComponent>(out var book))
            {
                _prototypes.Index(book.Style);
                Check(book.Uses > 0 && book.LearningSteps > 0 && Positive(book.DoAfter)
                    && book.StepDelayMin >= 0 && book.StepDelayMax >= book.StepDelayMin && book.StepDelayMax < int.MaxValue
                    && (book.ProgressGroup == null || !string.IsNullOrWhiteSpace(book.ProgressGroup))
                    && (book.ProgressScope == MartialProgressScope.Reader || book.ProgressGroup == null)
                    && Enum.IsDefined(book.ProgressScope)
                    && !proto.Components.ContainsKey("SpawnItemsOnUse"), proto.ID, "invalid manual");
                if (book.Remains is { } remains)
                    _prototypes.Index(remains);
            }

            if (proto.TryGetComponent<SunriseGrantMartialArtComponent>(out var source))
            {
                _prototypes.Index(source.Style);
                Check(source.GrantMode == MartialGrantMode.Equipped || source.Slots.Count == 0,
                    proto.ID, "slots require equipped source");
                Check(source.GrantMode != MartialGrantMode.Equipped || source.RemoveOnUnequip,
                    proto.ID, "equipped grants must be temporary");
            }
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

        int ValidateEffects(string id, MartialEffect[] effects, out int maxDepth, int nesting = 1, bool allowEmpty = false)
        {
            Check(allowEmpty || effects.Length > 0, id, "effect list cannot be empty");
            Check(nesting <= 16, id, "effect nesting exceeds 16");
            var count = 0;
            maxDepth = 1;
            foreach (var effect in effects)
            {
                count++;
                Check(Enum.IsDefined(effect.Subject), id, "invalid effect subject");
                ValidateConditions(id, effect.Conditions);
                switch (effect)
                {
                    case MartialBranch branch:
                        Check(branch.Flag == null || !string.IsNullOrWhiteSpace(branch.Flag), id, "invalid branch flag");
                        count += ValidateEffects(id, branch.Then, out var thenDepth, nesting + 1, true);
                        count += ValidateEffects(id, branch.Else, out var elseDepth, nesting + 1, true);
                        maxDepth = Math.Max(maxDepth, Math.Max(thenDepth, elseDepth) + 1);
                        break;
                    case MartialRunSet run:
                        count += Visit(_prototypes.Index(run.Set), out var nestedDepth);
                        maxDepth = Math.Max(maxDepth, nestedDepth + 1);
                        break;
                    case MartialApplyModifier apply:
                        _prototypes.Index(apply.Modifier);
                        break;
                    case MartialKnockdown knockdown:
                        Check(ValidDuration(knockdown.Duration), id, "invalid knockdown duration");
                        break;
                    case MartialTimedEffect timed:
                        Check(ValidDuration(timed.Duration), id, "invalid effect duration");
                        if (timed is MartialApplyStatus appliedStatus)
                            ValidateStatus(id, appliedStatus.Status);
                        break;
                    case MartialRemoveStatus status:
                        ValidateStatus(id, status.Status);
                        break;
                    case MartialDamage direct:
                        _prototypes.Index(direct.DamageType);
                        ValidateValue(id, direct.Amount);
                        break;
                    case MartialStaminaEffect damage:
                        ValidateValue(id, damage.Amount);
                        break;
                    case MartialSetGrabStage stage:
                        Check(stage.Stage is SunriseGrabStage.Hard or SunriseGrabStage.Suffocate, id, "invalid grab stage");
                        break;
                    case MartialThrow throwing:
                        Check(Positive(throwing.Distance) && Positive(throwing.Speed), id, "invalid throw parameters");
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
                        _prototypes.Index(emote.Emote);
                        break;
                    case MartialPlaySound sound:
                        Check(sound.Sound != null, id, "missing sound");
                        break;
                    case MartialPopup popup:
                        Check(!string.IsNullOrWhiteSpace(popup.Message), id, "missing popup message");
                        break;
                }
                Check(count <= 256, id, "expanded effect count exceeds 256");
                Check(maxDepth <= 16, id, "expanded effect nesting exceeds 16");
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
            var first = left[i];
            var second = right[i];
            if (first.Kind != second.Kind || first.MinStage != second.MinStage || first.MaxStage != second.MaxStage
                || first.StageChanged != second.StageChanged || first.MinGap != second.MinGap
                || first.MaxGap != second.MaxGap || first.RequireDamage != second.RequireDamage)
                return false;
        }

        return true;
    }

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
            var first = shorter.Sequence[i];
            var second = longer.Sequence[i];
            if (first.Kind != second.Kind || first.MinStage != second.MinStage || first.MaxStage != second.MaxStage
                || first.StageChanged != second.StageChanged || first.MinGap != second.MinGap
                || first.MaxGap != second.MaxGap || first.RequireDamage != second.RequireDamage)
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

    private void ValidateConditions(string id, MartialCondition[] conditions, int depth)
    {
        foreach (var c in conditions)
        {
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
        Check(depth <= 16 && value.Constant.HasValue != value.Source.HasValue && float.IsFinite(value.Constant ?? 0)
            && float.IsFinite(value.Exponent) && float.IsFinite(value.Min ?? 0) && float.IsFinite(value.Max ?? 0)
            && float.IsFinite(value.Scale) && float.IsFinite(value.Offset) && !(value.Min > value.Max)
            && Enum.IsDefined(value.Subject) && (value.Source == null || Enum.IsDefined(value.Source.Value))
            && (value.Operation == null || Enum.IsDefined(value.Operation.Value))
            && value.Operation.HasValue == (value.Operand != null)
            && (value.Source == MartialSource.RemainingStatus) == value.Status.HasValue
            && (value.Status is not { } status || _prototypes.HasIndex(status))
            && (value.Source == MartialSource.RandomRange) == (value.Range != null)
            && (value.Range is not { } range || float.IsFinite(range.Min) && float.IsFinite(range.Max)
                && range.Min <= range.Max && float.IsFinite(range.Max - range.Min)), id, "invalid numeric value");
        if (value.Operand != null)
            ValidateValue(id, value.Operand, depth + 1);
    }

    private void ValidateStatus(string id, EntProtoId status)
    {
        var prototype = _prototypes.Index(status);
        Check(prototype.TryGetComponent<StatusEffectComponent>(out _), id, "status requires StatusEffect component");
    }

    private static bool Positive(float value) => float.IsFinite(value) && value > 0;
    private static bool ValidDuration(float value) => Positive(value) && value < TimeSpan.MaxValue.TotalSeconds;
    private static bool NonNegative(float value) => float.IsFinite(value) && value >= 0;
    private static bool OptionalTime(float? value) => value == null || NonNegative(value.Value);

    private static void Check(bool valid, string id, string reason)
    {
        if (!valid)
            throw new InvalidOperationException($"Martial arts prototype {id}: {reason}");
    }
}

public readonly record struct MartialSettings(string Group, float ComboWindow, int HistorySize,
    MartialConsume Consume, MartialReset[] ResetOn);
