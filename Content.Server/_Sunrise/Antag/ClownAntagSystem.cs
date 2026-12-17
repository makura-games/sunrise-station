using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Roles;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Antag;

/// <summary>Отключает только врождённую неуклюжесть клоуна на время владения телом антагонистом.</summary>
public sealed partial class ClownAntagSystem : EntitySystem
{
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private StatusEffectsSystem _effects = default!;

    private static readonly EntProtoId Clumsy = "StatusEffectClumsyClown";
    private readonly HashSet<EntityUid> _pending = new();
    private readonly List<EntityUid> _processing = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoleAddedEvent>(args => Schedule(args.Mind.OwnedEntity));
        SubscribeLocalEvent<RoleRemovedEvent>(args => Schedule(args.Mind.OwnedEntity));
        SubscribeLocalEvent<PermanentStatusEffectsComponent, MindAddedMessage>((uid, _, _) => Schedule(uid));
        SubscribeLocalEvent<PermanentStatusEffectsComponent, MindRemovedMessage>((uid, _, _) => Schedule(uid));
        SubscribeLocalEvent<PermanentStatusEffectsComponent, ComponentStartup>(OnStartup);
    }

    private void OnStartup(Entity<PermanentStatusEffectsComponent> ent, ref ComponentStartup args)
    {
        Schedule(ent.Owner);
    }

    private void Schedule(EntityUid? body)
    {
        if (body is { } uid && TryComp<PermanentStatusEffectsComponent>(uid, out var permanent) &&
            permanent.StatusEffects.Contains(Clumsy))
            _pending.Add(uid);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_pending.Count == 0)
            return;

        _processing.Clear();
        _processing.AddRange(_pending);
        _pending.Clear();

        foreach (var uid in _processing)
        {
            if (TerminatingOrDeleted(uid) || !TryComp<PermanentStatusEffectsComponent>(uid, out var permanent) ||
                !permanent.StatusEffects.Contains(Clumsy))
                continue;

            if (_minds.TryGetMind(uid, out var mind, out _) && _roles.MindIsAntagonist(mind))
                _effects.TryRemoveStatusEffect(uid, Clumsy);
            else if (!_effects.HasStatusEffect(uid, Clumsy))
                _effects.TrySetStatusEffectDuration(uid, Clumsy);
        }
    }
}
