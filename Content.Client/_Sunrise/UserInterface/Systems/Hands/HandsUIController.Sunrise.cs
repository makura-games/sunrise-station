using Content.Client._Sunrise.UserInterface.Systems.Hands;
using Robust.Client.UserInterface;

// ReSharper disable once CheckNamespace
namespace Content.Client.UserInterface.Systems.Hands;

public sealed partial class HandsUIController
{
    // Отображение прототипов в пустых руках.
    [UISystemDependency] private readonly HandSlotPreviewSystem _handSlotPreview = default!;
}
