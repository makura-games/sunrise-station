using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared.Construction.Components;

namespace Content.Server._Sunrise.ClockworkCult.Structures;

/// <summary>
/// Проверяет условия закрепления и открепления заводных структур культовой плитой.
/// </summary>
public sealed partial class ClockworkStructureSystem : EntitySystem
{
    [Dependency] private DisguiseSystem _disguise = default!;

    [Dependency] private EntityQuery<EnchantableItemComponent> _enchantableQuery = default!;
    [Dependency] private EntityQuery<ActiveItemEnchantComponent> _activeEnchantQuery = default!;
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkStructureComponent, AnchorAttemptEvent>(OnAnchorAttempt);
        SubscribeLocalEvent<ClockworkStructureComponent, UnanchorAttemptEvent>(OnUnanchorAttempt);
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
