using Content.Shared.Interaction;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Stacks;
using Robust.Shared.Audio.Systems;

namespace Content.Shared._Sunrise.Power;

/// <summary>
/// Превращает материалы из руки в заряд батареи. Лишнее остаётся у владельца.
/// </summary>
public sealed partial class StackFuelBatterySystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBatterySystem _battery = default!;
    [Dependency] private SharedStackSystem _stack = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StackFuelBatteryComponent, InteractUsingEvent>(OnInteractUsing);
    }

    private void OnInteractUsing(Entity<StackFuelBatteryComponent> ent, ref InteractUsingEvent args)
    {
        if (!args.Handled)
            args.Handled = TryRefuel(ent, args.Used, args.User);
    }

    private bool TryRefuel(Entity<StackFuelBatteryComponent> ent, EntityUid fuel, EntityUid user)
    {
        if (!TryComp<StackComponent>(fuel, out var stack) || !ent.Comp.Fuels.TryGetValue(stack.StackTypeId, out var energy))
            return false;

        var (charge, maxCharge) = _battery.GetCharge(ent.Owner);
        var amount = Math.Min(stack.Count, (int) MathF.Ceiling((maxCharge - charge) / energy));
        if (amount <= 0 || !_stack.TryUse((fuel, stack), amount))
            return false;

        _battery.ChangeCharge(ent.Owner, energy * amount);
        _audio.PlayPredicted(ent.Comp.Sound, ent, user);
        return true;
    }
}
