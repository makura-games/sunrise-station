using Content.Client.Clothing;
using Content.Shared._Sunrise.Clothing;
using Content.Shared.Clothing;

namespace Content.Client._Sunrise.Clothing;

/// <summary>
///     Добавляет слой последней прикреплённой медали к визуалам экипированной формы.
/// </summary>
public sealed partial class ClothingMedalsVisualsSystem : EntitySystem
{
    [Dependency] private ClothingMedalsSystem _clothingMedals = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClothingMedalsComponent, GetEquipmentVisualsEvent>(OnGetEquipmentVisuals,
            after: [typeof(ClientClothingSystem)]);
    }

    private void OnGetEquipmentVisuals(Entity<ClothingMedalsComponent> ent, ref GetEquipmentVisualsEvent args)
    {
        if (args.Layers.Count == 0 || !ClothingMedalsSystem.IsSupportedSlot(args.Slot))
            return;

        _clothingMedals.AppendMedalVisuals(ent.AsNullable(), args.Layers, args.Slot);
    }
}
