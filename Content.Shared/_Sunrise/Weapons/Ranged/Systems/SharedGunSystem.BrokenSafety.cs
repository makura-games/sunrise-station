using Content.Shared.Weapons.Ranged.Components;

namespace Content.Shared.Weapons.Ranged.Systems;

public abstract partial class SharedGunSystem
{
    /// <summary>
    /// Выбирает случайный доступный режим, отличный от текущего.
    /// </summary>
    public bool TryRandomizeFireMode(EntityUid uid)
    {
        if (!TryComp<GunComponent>(uid, out var component))
            return false;

        var modes = new List<SelectiveFire>();
        foreach (var mode in Enum.GetValues<SelectiveFire>())
        {
            if (mode == SelectiveFire.Invalid || (component.AvailableModes & mode) == 0 || mode == component.SelectedMode)
                continue;

            modes.Add(mode);
        }

        if (modes.Count == 0)
            return false;

        var selected = modes[Random.Next(modes.Count)];
        component.SelectedMode = selected;
        Dirty(uid, component);
        return true;
    }
}
