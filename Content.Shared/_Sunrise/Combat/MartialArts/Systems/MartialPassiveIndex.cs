using System.Linq;
using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Kind = Content.Shared._Sunrise.Combat.MartialArts.Conditions.MartialConditionKind;

namespace Content.Shared._Sunrise.Combat.MartialArts.Systems;

/// <summary>События владельца и данные, для которых нет полного набора событий изменения.</summary>
[Flags]
public enum MartialDependency : byte { None = 0, Hands = 1, Inventory = 2, Posture = 4, Poll = 8 }

/// <summary>Списки сохраняют порядок способностей школы. На пути удара ищется только конкретная фаза.</summary>
public sealed class MartialPassiveIndex
{
    private readonly Dictionary<(string, MartialTrigger, MartialPhase), List<MartialPassivePrototype>> _reactions = [];
    private readonly Dictionary<(string, MartialDependency), List<MartialPassivePrototype>> _states = [];

    internal MartialPassiveIndex(MartialCatalog catalog)
    {
        foreach (var art in catalog.Arts.Values)
        foreach (var id in art.Passives)
        {
            var passive = catalog.Passives[id];
            if (passive.Mode == MartialPassiveMode.Reactive)
            {
                foreach (var trigger in passive.Trigger)
                {
                    var key = (art.ID, trigger, passive.Phase);
                    if (!_reactions.TryGetValue(key, out var reactions))
                        _reactions[key] = reactions = [];
                    reactions.Add(passive);
                }
                continue;
            }

            var dependencies = Dependencies(passive.Conditions);
            if (passive.Modifiers.Any(m => catalog.Modifiers[m].Value.Source != null
                || catalog.Modifiers[m].Value.Operand != null))
                dependencies |= MartialDependency.Poll;
            foreach (var dependency in Enum.GetValues<MartialDependency>())
            {
                if (dependency != MartialDependency.None && (dependencies & dependency) == 0)
                    continue;
                var key = (art.ID, dependency);
                if (!_states.TryGetValue(key, out var states))
                    _states[key] = states = [];
                states.Add(passive);
            }
        }
    }

    /// <summary>Реакции конкретной фазы или пустой список.</summary>
    public IReadOnlyList<MartialPassivePrototype> Reactions(string style, MartialTrigger trigger, MartialPhase phase)
        => _reactions.TryGetValue((style, trigger, phase), out var list) ? list : Array.Empty<MartialPassivePrototype>();

    /// <summary>Зависимые состояния. Без фильтра возвращает все состояния для первичной оценки.</summary>
    public IReadOnlyList<MartialPassivePrototype> States(string style, MartialDependency dependency = MartialDependency.None)
        => _states.TryGetValue((style, dependency), out var list) ? list : Array.Empty<MartialPassivePrototype>();

    private static MartialDependency Dependencies(MartialCondition[] conditions)
    {
        var result = MartialDependency.None;
        foreach (var condition in conditions)
        {
            result |= condition.Kind switch
            {
                Kind.All or Kind.Any or Kind.Not => Dependencies(condition.Conditions),
                Kind.Alive or Kind.Critical => MartialDependency.None,
                Kind.Standing or Kind.Down => MartialDependency.Posture,
                Kind.FreeHands => MartialDependency.Hands,
                // Выбор активной руки и изменение тегов предмета не всегда меняют контейнер.
                Kind.Weapon or Kind.Unarmed => MartialDependency.Hands | MartialDependency.Poll,
                Kind.Equipped => MartialDependency.Inventory | MartialDependency.Poll,
                _ => MartialDependency.Poll,
            };
        }
        return result;
    }
}
