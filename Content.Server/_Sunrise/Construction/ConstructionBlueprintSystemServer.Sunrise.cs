using Content.Shared._Sunrise.Construction;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Popups;

namespace Content.Server._Sunrise.Construction;

/// <summary>
/// Серверная система управления сохранением и очисткой данных инженерного чертежа.
/// </summary>
public sealed partial class ConstructionBlueprintSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<SaveBlueprintGhostsEvent>(OnSaveBlueprintGhosts);
    }

    private void OnSaveBlueprintGhosts(SaveBlueprintGhostsEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user)
            return;

        if (!TryGetEntity(msg.Blueprint, out var blueprint) ||
            !TryComp<ConstructionBlueprintComponent>(blueprint, out var comp))
            return;

        if (!_hands.IsHolding(user, blueprint))
            return;

        if (comp.Entries.Count > 0 || msg.Entries.Count == 0)
            return;

        var count = Math.Min(msg.Entries.Count, comp.MaxEntries);
        comp.Entries = msg.Entries.GetRange(0, count);
        Dirty(blueprint.Value, comp);

        _popup.PopupEntity(
            Loc.GetString("construction-blueprint-saved", ("count", comp.Entries.Count)),
            user,
            user);
    }
}
