using Robust.Shared.Serialization;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Weapons.Melee.Events;

public sealed partial class DisarmAttackEvent
{
    /// <summary>Сервер сверяет предмет в руке с тем, который клиент сбрасывал.</summary>
    public NetEntity? ExpectedItem; // Sunrise added - защита от сброса другого предмета
}
