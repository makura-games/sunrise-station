using Content.Shared.Clothing.Components;

#pragma warning disable IDE0130 // Partial-расширение системы Wizden находится в папке Sunrise.
namespace Content.Shared.Clothing.EntitySystems;

public sealed partial class ToggleableClothingSystem
{
    /// <summary>
    /// Помечает одежду частью <paramref name="owner"/>: её нельзя снять отдельно, а доступность проверяется по владельцу.
    /// </summary>
    public void AttachTo(EntityUid clothing, EntityUid owner)
    {
        var attached = EnsureComp<AttachedClothingComponent>(clothing);
        attached.AttachedUid = owner;
        Dirty(clothing, attached);
    }
}
