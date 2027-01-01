using Content.Server._Sunrise.Atmos.Components;
using Content.Shared.Atmos.Components;

// ReSharper disable once CheckNamespace
namespace Content.Server.Atmos.EntitySystems;

public sealed partial class FlammableSystem
{
    private void OnFlammableStartup(Entity<FlammableComponent> ent, ref ComponentStartup args)
    {
        if (IsFlammableActive(ent.Comp))
            EnsureComp<ActiveFlammableComponent>(ent);
    }

    private static bool IsFlammableActive(FlammableComponent flammable)
    {
        return flammable.OnFire || flammable.FireStacks < 0 || flammable.ResistCompleteTime != null;
    }

    private void UpdateActiveFlammable(EntityUid uid, FlammableComponent flammable)
    {
        if (TerminatingOrDeleted(uid))
            return;

        if (IsFlammableActive(flammable))
        {
            if (HasComp<ActiveFlammableComponent>(uid))
                return;

            if (flammable.NextUpdate < _timing.CurTime)
                flammable.NextUpdate = _timing.CurTime;

            AddComp<ActiveFlammableComponent>(uid);
        }
        else
        {
            RemCompDeferred<ActiveFlammableComponent>(uid);
        }
    }
}
