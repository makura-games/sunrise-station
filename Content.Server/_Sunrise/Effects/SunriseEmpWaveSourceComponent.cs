namespace Content.Server._Sunrise.Effects;

/// <summary>
/// Серверный маркерный компонент для сущностей с <c>EmpOnTriggerComponent</c>,
/// позволяющий перехватывать <c>TriggerEvent</c> без конфликта подписок с ванильной системой.
/// </summary>
[RegisterComponent]
public sealed partial class SunriseEmpWaveSourceComponent : Component
{
}
