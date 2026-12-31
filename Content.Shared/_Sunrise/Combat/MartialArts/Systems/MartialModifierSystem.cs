using System.Linq;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Modifiers;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.Combat.MartialArts.Systems;

/// <summary>Сервер выдаёт и отзывает модификаторы. Обе стороны предсказывают истечение и характеристики.</summary>
public sealed partial class MartialModifierSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeedModifier = default!;
    [Dependency] private SharedMartialPrototypeSystem _styles = default!;
    [Dependency] private MobStateSystem _mobs = default!;

    private readonly Dictionary<(NetEntity, ProtoId<MartialArtPrototype>), HashSet<EntityUid>> _targets = [];

    public override void Initialize()
    {
        base.Initialize();
        InitializeStats();
        SubscribeLocalEvent<MartialModifierTimerComponent, EntityUnpausedEvent>(OnUnpaused);
        SubscribeLocalEvent<MartialModifiersComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnReload, after: [typeof(SharedMartialPrototypeSystem)]);
        if (!_net.IsServer)
            return;

        SubscribeLocalEvent<MartialKnowledgeComponent, MartialKnowledgeChangedEvent>(OnKnowledgeChanged);
        SubscribeLocalEvent<MartialModifiersComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<MartialModifiersComponent, MindRemovedMessage>(OnTargetMindRemoved);
    }

    private void OnKnowledgeChanged(Entity<MartialKnowledgeComponent> ent, ref MartialKnowledgeChangedEvent args)
    {
        if (args.Previous is { } previous)
            Revoke(ent.Owner, previous, previous == args.Active);
    }

    private void OnTargetMindRemoved(Entity<MartialModifiersComponent> ent, ref MindRemovedMessage args)
        => Commit(ent, []);

    private void OnMobStateChanged(Entity<MartialModifiersComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            Commit(ent, []);
    }

    private void OnShutdown(Entity<MartialModifiersComponent> ent, ref ComponentShutdown args)
    {
        Untrack(ent);
        if (TerminatingOrDeleted(ent.Owner) || _timing.ApplyingState || ent.Comp.Entries.Count == 0)
            return;

        ent.Comp.Stats = MartialStats.Neutral;
        RemComp<MartialModifierTimerComponent>(ent.Owner);
        _movementSpeedModifier.RefreshMovementSpeedModifiers(ent.Owner);
    }

    private void OnUnpaused(Entity<MartialModifierTimerComponent> ent, ref EntityUnpausedEvent args)
    {
        if (!TryComp<MartialModifiersComponent>(ent.Owner, out var modifiers) || _timing.ApplyingState)
            return;

        // Генератор отдельно сдвигает NextExpiry. Список из сетевого снимка не изменяем.
        var entries = new List<ActiveMartialModifier>(modifiers.Entries);
        for (var i = 0; i < entries.Count; i++)
        {
            if (entries[i].ExpiresAt is { } expires)
                entries[i] = entries[i] with { ExpiresAt = expires + args.PausedTime };
        }
        modifiers.Entries = entries;
        Dirty(ent.Owner, modifiers);
    }

    private void OnReload(PrototypesReloadedEventArgs args)
    {
        if (!_net.IsServer || !(args.WasModified<MartialModifierPrototype>() || args.WasModified<MartialRulesPrototype>()
            || args.WasModified<MartialArtPrototype>() || args.WasModified<MartialMovePrototype>()
            || args.WasModified<MartialPassivePrototype>() || args.WasModified<MartialEffectSetPrototype>()))
            return;

        var query = AllEntityQuery<MartialModifiersComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            var entries = new List<ActiveMartialModifier>(comp.Entries);
            entries.RemoveAll(entry => !_styles.Catalog.Modifiers.ContainsKey(entry.ModifierId)
                || !HasSource(entry.SourceKey, entry.Style, entry.ModifierId));
            Commit((uid, comp), entries);
        }
    }

    /// <summary>Число носителей, с которых при утрате школы потребуется снять записи.</summary>
    public int TargetCount(EntityUid user, ProtoId<MartialArtPrototype> style)
        => _targets.GetValueOrDefault((GetNetEntity(user), style))?.Count ?? 0;

    /// <summary>Проверяет право источника и пригодность носителя без выдачи и обновления таймеров.</summary>
    public bool CanApply(EntityUid target, MartialSourceKey source, ProtoId<MartialArtPrototype> style,
        ProtoId<MartialModifierPrototype> modifier, float amount)
        => _net.IsServer && float.IsFinite(amount) && !TerminatingOrDeleted(target) && !_mobs.IsDead(target)
            && _styles.Catalog.Modifiers.ContainsKey(modifier) && HasSource(source, style, modifier)
            && (source.Kind != MartialAbilityKind.StatePassive || source.User == GetNetEntity(target));

    /// <summary>Применяет уже вычисленное сервером значение. Повторное состояние не накапливает стаки.</summary>
    public bool TryApply(EntityUid target, MartialSourceKey source, ProtoId<MartialArtPrototype> style,
        ProtoId<MartialModifierPrototype> modifier, float amount)
    {
        if (!CanApply(target, source, style, modifier, amount))
            return false;

        var prototype = _styles.Catalog.Modifiers[modifier];
        var now = CurrentTime(target);
        var permanent = source.Kind == MartialAbilityKind.StatePassive;
        TimeSpan? end = permanent ? null : now + TimeSpan.FromSeconds(prototype.Duration);
        var comp = EnsureComp<MartialModifiersComponent>(target);
        var entries = new List<ActiveMartialModifier>(comp.Entries);
        entries.RemoveAll(entry => entry.ExpiresAt <= now);
        var index = !permanent && prototype.Stacking == MartialStacking.Independent ? -1
            : entries.FindIndex(entry => entry.ModifierId == modifier && entry.SourceKey == source && entry.Style == style);
        var stacks = index >= 0 && !permanent && prototype.Stacking == MartialStacking.Stack
            ? Math.Min(entries[index].Stacks, prototype.MaxStacks - 1) + 1 : 1;
        var next = new ActiveMartialModifier(modifier, source, style, end, stacks, amount);
        if (index < 0)
            entries.Add(next);
        else if (entries[index] == next && entries.Count == comp.Entries.Count)
            return true;
        else
            entries[index] = next;

        Commit((target, comp), entries);
        return true;
    }

    /// <summary>Согласует бессрочную запись владельца. Без изменений не копирует список и не обновляет скорость.</summary>
    public void SetState(EntityUid user, MartialSourceKey source, ProtoId<MartialArtPrototype> style,
        ProtoId<MartialModifierPrototype> modifier, float? amount)
    {
        if (!_net.IsServer || source.Kind != MartialAbilityKind.StatePassive || source.User != GetNetEntity(user))
            return;

        if (TryComp<MartialModifiersComponent>(user, out var comp))
        {
            for (var i = 0; i < comp.Entries.Count; i++)
            {
                var entry = comp.Entries[i];
                if (entry.SourceKey != source || entry.ModifierId != modifier || entry.Style != style)
                    continue;
                if (entry.Amount == amount)
                    return;
                if (amount == null)
                {
                    var remaining = new List<ActiveMartialModifier>(comp.Entries);
                    remaining.RemoveAt(i);
                    Commit((user, comp), remaining);
                    return;
                }
                break;
            }
        }
        if (amount is { } value)
            TryApply(user, source, style, modifier, value);
    }

    /// <summary>Число активных наложений данного источника перед следующим применением.</summary>
    public int GetStacks(EntityUid target, MartialSourceKey source, ProtoId<MartialArtPrototype> style,
        ProtoId<MartialModifierPrototype> modifier)
    {
        if (!TryComp<MartialModifiersComponent>(target, out var comp))
            return 0;

        var now = CurrentTime(target);
        var count = 0;
        foreach (var entry in comp.Entries)
        {
            if (entry.ModifierId == modifier && entry.SourceKey == source && entry.Style == style && !(entry.ExpiresAt <= now))
                count += entry.Stacks;
        }
        return count;
    }

    /// <summary>Снимает записи школы со всех её целей при отзыве знания.</summary>
    public void Revoke(EntityUid user, ProtoId<MartialArtPrototype> style)
        => Revoke(user, style, false);

    public override void Update(float frameTime)
    {
        var query = EntityQueryEnumerator<MartialModifierTimerComponent, MartialModifiersComponent>();
        while (query.MoveNext(out var uid, out _, out var comp))
        {
            if (!(comp.NextExpiry <= _timing.CurTime))
                continue;

            var remaining = new List<ActiveMartialModifier>();
            foreach (var entry in comp.Entries)
            {
                if (!(entry.ExpiresAt <= _timing.CurTime))
                    remaining.Add(entry);
            }
            Commit((uid, comp), remaining);
        }
    }

    private TimeSpan CurrentTime(EntityUid target) => _timing.CurTime - _metaData.GetPauseTime(target);

    private bool HasSource(MartialSourceKey source, ProtoId<MartialArtPrototype> style,
        ProtoId<MartialModifierPrototype> modifier)
    {
        if (string.IsNullOrWhiteSpace(source.Ability) || source.SourceId != null && string.IsNullOrWhiteSpace(source.SourceId)
            || !TryGetEntity(source.User, out var user) || TerminatingOrDeleted(user.Value) || !_mobs.IsAlive(user.Value)
            || !TryComp<MartialKnowledgeComponent>(user, out var knowledge) || knowledge.Active != style)
            return false;

        return source.Kind switch
        {
            MartialAbilityKind.Move => _styles.CanUseMove(user.Value, source.Ability),
            MartialAbilityKind.StatePassive => _styles.CanUsePassive(user.Value, source.Ability)
                && _styles.Catalog.Passives[source.Ability].Mode == MartialPassiveMode.State
                && Array.IndexOf(_styles.Catalog.Passives[source.Ability].Modifiers, modifier) >= 0,
            MartialAbilityKind.ReactivePassive => _styles.CanUsePassive(user.Value, source.Ability)
                && _styles.Catalog.Passives[source.Ability].Mode == MartialPassiveMode.Reactive,
            _ => false,
        };
    }

    private void Revoke(EntityUid user, ProtoId<MartialArtPrototype> style, bool keepAllowed)
    {
        var source = GetNetEntity(user);
        if (!_targets.TryGetValue((source, style), out var targets))
            return;

        foreach (var target in targets.ToArray())
        {
            if (!TryComp<MartialModifiersComponent>(target, out var comp) || TerminatingOrDeleted(target))
                continue;

            var entries = new List<ActiveMartialModifier>(comp.Entries);
            if (entries.RemoveAll(entry => entry.SourceKey.User == source && entry.Style == style
                && (!keepAllowed || !HasSource(entry.SourceKey, style, entry.ModifierId))) > 0)
                Commit((target, comp), entries);
        }
    }

    private void Commit(Entity<MartialModifiersComponent> ent, List<ActiveMartialModifier> entries)
    {
        var (uid, comp) = ent;
        Untrack(ent);
        comp.Entries = entries;
        comp.NextExpiry = null;
        foreach (var entry in entries)
        {
            if (entry.ExpiresAt is { } end && (comp.NextExpiry == null || end < comp.NextExpiry))
                comp.NextExpiry = end;
            if (!_net.IsServer)
                continue;

            var key = (entry.SourceKey.User, entry.Style);
            if (!_targets.TryGetValue(key, out var targets))
                _targets[key] = targets = [];
            targets.Add(uid);
        }

        comp.Stats = CalculateStats(entries);
        Dirty(ent);
        if (comp.NextExpiry != null)
            EnsureComp<MartialModifierTimerComponent>(uid);
        else
            RemComp<MartialModifierTimerComponent>(uid);

        _movementSpeedModifier.RefreshMovementSpeedModifiers(uid);
        if (entries.Count == 0)
            RemComp<MartialModifiersComponent>(uid);
    }

    private void Untrack(Entity<MartialModifiersComponent> ent)
    {
        if (!_net.IsServer)
            return;

        foreach (var entry in ent.Comp.Entries)
        {
            var key = (entry.SourceKey.User, entry.Style);
            if (_targets.TryGetValue(key, out var targets) && targets.Remove(ent.Owner) && targets.Count == 0)
                _targets.Remove(key);
        }
    }
}
