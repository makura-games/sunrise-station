using Content.Server.Atmos.EntitySystems;
using Content.Shared._Sunrise.FactionEquipment;

namespace Content.Server._Sunrise.FactionEquipment;

public sealed partial class FactionEquipmentServerSystem : EntitySystem
{
    [Dependency] private FlammableSystem _flammable = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<IgniteFactionEquipmentHostileEvent>(OnIgniteHostile);
    }

    private void OnIgniteHostile(IgniteFactionEquipmentHostileEvent args)
    {
        if (args.FireStacks > 0)
            _flammable.AdjustFireStacks(args.User, args.FireStacks);

        _flammable.Ignite(args.User, args.Source);
    }
}
