using Content.Shared._Sunrise.CloudEmote;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;

namespace Content.Server._Sunrise.CloudEmotes;

public sealed partial class CloudEmoteSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly EntProtoId StartPrototype = "CloudEmoteStart";
    private static readonly EntProtoId EndPrototype = "CloudEmoteEnd";

    private readonly Dictionary<string, EntProtoId> _emotes = [];

    /// <summary>
    /// Эмоции по имени для команды emote, собранные из прототипов с <see cref="CloudEmoteComponent"/>.
    /// </summary>
    public IReadOnlyDictionary<string, EntProtoId> Emotes => _emotes;

    public override void Initialize()
    {
        base.Initialize();

        CollectEmotes();
    }

    [SubscribeLocalEvent]
    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<EntityPrototype>())
            CollectEmotes();
    }

    private void CollectEmotes()
    {
        _emotes.Clear();
        foreach (var prototype in _prototype.EnumeratePrototypes<EntityPrototype>())
        {
            if (!prototype.Abstract && prototype.TryComp<CloudEmoteComponent>(out var emote, Factory))
                _emotes[emote.Name] = prototype.ID;
        }
    }

    /// <summary>
    /// Показывает облачко эмоции над сущностью; false, если предыдущее ещё не закончилось.
    /// </summary>
    public bool TryStartEmote(EntityUid uid, EntProtoId emote)
    {
        // Облачко могли удалить в обход таймера: тогда старый компонент не должен блокировать новую эмоцию.
        if (TryComp<CloudEmoteActiveComponent>(uid, out var active) && Exists(active.Emote))
            return false;

        active = EnsureComp<CloudEmoteActiveComponent>(uid);
        active.EmotePrototype = emote;
        active.Phase = CloudEmotePhase.Start;
        Show((uid, active), StartPrototype);
        return true;
    }

    [SubscribeLocalEvent]
    private void OnActiveShutdown(Entity<CloudEmoteActiveComponent> ent, ref ComponentShutdown args)
    {
        // Облачко не привязано к персонажу и иначе переживёт его удаление.
        if (!TerminatingOrDeleted(ent.Comp.Emote))
            QueueDel(ent.Comp.Emote);
    }

    [SubscribeLocalEvent]
    private void OnPhaseDespawn(Entity<CloudEmotePhaseComponent> ent, ref TimedDespawnEvent args)
    {
        if (ent.Comp.Player is not { } player
            || !TryComp<CloudEmoteActiveComponent>(player, out var active)
            || active.Emote != ent.Owner)
            return;

        switch (active.Phase)
        {
            case CloudEmotePhase.Start when active.EmotePrototype is { } emote:
                active.Phase = CloudEmotePhase.Emote;
                Show((player, active), emote);
                break;
            case CloudEmotePhase.Start:
            case CloudEmotePhase.Emote:
                active.Phase = CloudEmotePhase.End;
                Show((player, active), EndPrototype);
                break;
            default:
                RemComp(player, active);
                break;
        }
    }

    private void Show(Entity<CloudEmoteActiveComponent> ent, EntProtoId prototype)
    {
        var coords = _transform.GetMapCoordinates(ent.Owner).Offset(0, 0.7f);
        var emote = Spawn(prototype, coords);
        EnsureComp<CloudEmotePhaseComponent>(emote).Player = ent.Owner;

        ent.Comp.Emote = emote;
        Dirty(ent);
    }
}
