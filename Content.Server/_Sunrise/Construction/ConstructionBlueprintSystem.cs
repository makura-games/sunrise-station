using Content.Shared._Sunrise.Construction;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Popups;
using Robust.Shared.Localization;

namespace Content.Server._Sunrise.Construction;

/// <summary>
/// Серверная система валидации и сохранения призраков строительства в инженерный чертёж.
/// </summary>
public sealed partial class ConstructionBlueprintSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    /// <summary>
    /// Инициализирует сетевые подписки системы чертежа.
    /// </summary>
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

        TrySaveGhosts((blueprint.Value, comp), user, msg.Entries);
    }

    /// <summary>
    /// Проверяет возможность сохранения списка призраков в инженерный чертёж.
    /// </summary>
    /// <returns>Возвращает true, если чертёж пуст, находится в руках игрока и передан непустой список.</returns>
    public bool CanSaveGhosts(
        Entity<ConstructionBlueprintComponent> ent,
        EntityUid user,
        List<BlueprintGhostEntry>? entries)
    {
        if (ent.Comp.Entries.Count > 0 || entries is null or { Count: 0 })
            return false;

        return _hands.IsHolding(user, ent);
    }

    /// <summary>
    /// Валидирует и сохраняет переданные записи призраков строительства в чертёж.
    /// </summary>
    /// <returns>Возвращает true, если хотя бы одна корректная запись была сохранена.</returns>
    public bool TrySaveGhosts(
        Entity<ConstructionBlueprintComponent> ent,
        EntityUid user,
        List<BlueprintGhostEntry>? entries)
    {
        if (!CanSaveGhosts(ent, user, entries))
            return false;

        var validEntries = new List<BlueprintGhostEntry>();
        foreach (var entry in entries!)
        {
            if (validEntries.Count >= ent.Comp.MaxEntries)
                break;

            if (entry.Direction is not (Direction.North or Direction.East or Direction.South or Direction.West))
                continue;

            validEntries.Add(entry);
        }

        if (validEntries.Count == 0)
            return false;

        ent.Comp.Entries = validEntries;
        Dirty(ent);

        _popup.PopupEntity(
            Loc.GetString("construction-blueprint-saved", ("count", ent.Comp.Entries.Count)),
            user,
            user);

        return true;
    }
}
