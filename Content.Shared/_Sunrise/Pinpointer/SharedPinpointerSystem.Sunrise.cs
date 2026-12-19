namespace Content.Shared.Pinpointer;

public abstract partial class SharedPinpointerSystem
{
    /// <summary>Задаёт название цели, заданной координатами, для осмотра компаса.</summary>
    public void SetTargetName(Entity<PinpointerComponent?> ent, string? name)
    {
        if (!Resolve(ent, ref ent.Comp))
            return;

        ent.Comp.TargetName = name;
    }
}
