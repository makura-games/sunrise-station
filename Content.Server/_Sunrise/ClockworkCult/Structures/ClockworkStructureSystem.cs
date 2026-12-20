using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared.Bible;
using Content.Shared.Construction.Components;
using Content.Shared.Maps;

namespace Content.Server._Sunrise.ClockworkCult.Structures;

/// <summary>
/// Проверяет условия закрепления и открепления заводных структур культовой плитой.
/// </summary>
public sealed partial class ClockworkStructureSystem : EntitySystem
{
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private TurfSystem _turf = default!;

    [Dependency] private EntityQuery<EnchantableItemComponent> _enchantableQuery = default!;
    [Dependency] private EntityQuery<ActiveItemEnchantComponent> _activeEnchantQuery = default!;
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkStructureComponent, ComponentInit>(OnVisionInit);
        SubscribeLocalEvent<ClockworkStructureComponent, ComponentShutdown>(OnVisionShutdown);

        SubscribeLocalEvent<ClockworkStructureComponent, AnchorAttemptEvent>(OnAnchorAttempt);
        SubscribeLocalEvent<ClockworkStructureComponent, UnanchorAttemptEvent>(OnUnanchorAttempt);
        SubscribeLocalEvent<BibleTileHitEvent>(OnBibleTileHit);
    }

    private void OnVisionInit(Entity<ClockworkStructureComponent> ent, ref ComponentInit args)
    {
        if (HasComp<Content.Shared.StationAi.StationAiVisionComponent>(ent))
            return;

        EnsureComp<ClockworkAiVisionComponent>(ent);
        EnsureComp<Content.Shared.StationAi.StationAiVisionComponent>(ent);
    }

    private void OnVisionShutdown(Entity<ClockworkStructureComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent) || !HasComp<ClockworkAiVisionComponent>(ent))
            return;

        RemComp<Content.Shared.StationAi.StationAiVisionComponent>(ent);
        RemComp<ClockworkAiVisionComponent>(ent);
    }

    private void OnBibleTileHit(ref BibleTileHitEvent args)
    {
        if (args.Target is { } hitTarget && !HasComp<ClockworkStructureComponent>(hitTarget))
            return;

        if (!_turf.TryGetTileRef(args.Coordinates, out var tile) || tile.Value.Tile.IsEmpty)
            return;

        foreach (var target in _turf.GetEntitiesInTile(args.Coordinates, LookupFlags.Uncontained))
        {
            if (!HasComp<ClockworkStructureComponent>(target) || !_disguise.IsDisguised(target))
                continue;

            if (!_turf.TryGetTileRef(Transform(target).Coordinates, out var targetTile) || targetTile.Value != tile.Value)
                continue;

            args.Revealed |= _disguise.TryRevealDisguise(target);
        }
    }

    private void OnAnchorAttempt(Entity<ClockworkStructureComponent> ent, ref AnchorAttemptEvent args)
    {
        ValidateAnchorAttempt(ent, args);
    }

    private void OnUnanchorAttempt(Entity<ClockworkStructureComponent> ent, ref UnanchorAttemptEvent args)
    {
        ValidateAnchorAttempt(ent, args);
    }

    private void ValidateAnchorAttempt(Entity<ClockworkStructureComponent> ent, BaseAnchoredAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (!_cultistQuery.HasComponent(args.User))
        {
            args.FailMessage = Loc.GetString("clockwork-slab-not-cultist");
            args.Cancel();
            return;
        }

        if (_activeEnchantQuery.HasComponent(args.Tool) ||
            (_enchantableQuery.TryGetComponent(args.Tool, out var enchantable) && enchantable.AppliedEnchant != null))
        {
            args.Cancel();
            return;
        }

        if (_disguise.IsDisguised(ent.Owner))
        {
            args.FailMessage = Loc.GetString("clockwork-structure-disguised");
            args.Cancel();
        }
    }
}
