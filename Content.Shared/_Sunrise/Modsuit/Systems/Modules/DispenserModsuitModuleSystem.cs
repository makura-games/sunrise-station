using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Content.Shared._Sunrise.Random;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.Audio.Systems;

namespace Content.Shared._Sunrise.Modsuit.Systems.Modules;

/// <summary>
/// Выдаёт владельцу костюма предметы из модуля-раздатчика.
/// </summary>
public sealed partial class DispenserModsuitModuleSystem : EntitySystem
{
    [Dependency] private RandomPredictedSystem _random = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DispenserModsuitModuleComponent, ModsuitModuleUsedEvent>(OnUsed);
    }

    private void OnUsed(Entity<DispenserModsuitModuleComponent> ent, ref ModsuitModuleUsedEvent args)
    {
        if (ent.Comp.Items.Count == 0)
            return;

        var prototype = _random.PickForEntity(ent, ent.Comp.Items);
        var item = PredictedSpawnNextToOrDrop(prototype, args.Wearer);
        _hands.PickupOrDrop(args.Wearer, item, animate: false);
        _audio.PlayPredicted(ent.Comp.Sound, args.Wearer, args.Wearer);

        args.Handled = true;
    }
}
