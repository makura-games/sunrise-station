namespace Content.Server.Wires;

public sealed partial class WiresSystem
{
    /// <summary>
    /// Сохраняет состояния разреза проводов для отката временной аномалией.
    /// </summary>
    public bool[] CaptureRecallWireStates(Entity<WiresComponent> ent)
    {
        var wires = ent.Comp.WiresList;
        var states = new bool[wires.Count];
        for (var i = 0; i < wires.Count; i++)
            states[i] = wires[i].IsCut;

        return states;
    }

    /// <summary>
    /// Восстанавливает состояния проводов и уведомляет клиентский интерфейс.
    /// </summary>
    public void RestoreRecallWireStates(Entity<WiresComponent> ent, bool[] cutStates)
    {
        var wires = ent.Comp.WiresList;
        var count = Math.Min(wires.Count, cutStates.Length);
        var changed = false;

        for (var i = 0; i < count; i++)
        {
            var wire = wires[i];
            var targetCut = cutStates[i];
            if (wire.IsCut == targetCut)
                continue;

            if (targetCut)
            {
                if (wire.Action == null || wire.Action.Cut(EntityUid.Invalid, wire))
                    wire.IsCut = true;
            }
            else
            {
                if (wire.Action == null || wire.Action.Mend(EntityUid.Invalid, wire))
                    wire.IsCut = false;
            }

            changed = true;
        }

        if (!changed)
            return;

        for (var i = 0; i < count; i++)
            wires[i].Action?.Update(wires[i]);

        UpdateUserInterface(ent.Owner, ent.Comp);
    }
}
