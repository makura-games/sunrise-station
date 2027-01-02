using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Schizophrenia;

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
