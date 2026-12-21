using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Schizophrenia;

/// <summary>
/// Сетевое событие от клиента админа для назначения или снятия шизофрении у цели.
/// </summary>
[Serializable, NetSerializable]
public sealed class SchizophreniaAdminToggleEvent : EntityEventArgs
{
    public NetEntity Target;

    public SchizophreniaAdminToggleEvent(NetEntity target)
    {
        Target = target;
    }
}
/// <summary>
/// Сетевое событие с сервера для немедленного отключения всех клиентских эффектов шизофрении (при смерти или выходе в призрака).
/// </summary>
[Serializable, NetSerializable]
public sealed class SchizophreniaClearEffectsEvent : EntityEventArgs;
/// <summary>
/// Сетевое событие с сервера для открытия окна управления шизофренией у админа.
/// </summary>
[Serializable, NetSerializable]
public sealed class SchizophreniaOpenAdminUiEvent : EntityEventArgs
{
    public NetEntity Target;

    public SchizophreniaOpenAdminUiEvent(NetEntity target)
    {
        Target = target;
    }
}

/// <summary>
/// Сетевое событие от клиента админа на сервер для запуска галлюцинации у выбранной цели.
/// </summary>
[Serializable, NetSerializable]
public sealed class SchizophreniaAdminTriggerEvent : EntityEventArgs
{
    public NetEntity Target;
    public HallucinationType Type;
    public string? CustomText;

    public SchizophreniaAdminTriggerEvent(NetEntity target, HallucinationType type, string? customText = null)
    {
        Target = target;
        Type = type;
        CustomText = customText;
    }
}
