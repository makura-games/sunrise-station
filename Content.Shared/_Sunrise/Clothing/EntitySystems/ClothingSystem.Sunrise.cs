using Content.Shared.Clothing.Components;

#pragma warning disable IDE0130
namespace Content.Shared.Clothing.EntitySystems;

/// <summary>
/// Расширение ClothingSystem добавляет метод для механики
/// переключение спрайта одежды в зависимости от накрыта ли одежда другой.
/// </summary>
public abstract partial class ClothingSystem
{
    /// <summary>
    /// Изменяет state одетой вещи.
    /// </summary>
    public void SetEquippedState(EntityUid uid, string? state, ClothingComponent? clothing = null)
    {
        if (!Resolve(uid, ref clothing, false))
            return;

        if (clothing.EquippedState == state)
            return;

        clothing.EquippedState = state;
        _itemSys.VisualsChanged(uid);
        Dirty(uid, clothing);
    }
}
