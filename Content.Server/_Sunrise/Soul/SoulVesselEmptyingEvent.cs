namespace Content.Server._Sunrise.Soul;

/// <summary>Вызывается на сосуде перед стиранием или после успешного извлечения разума для снятия связанных с сосудом ролей.</summary>
[ByRefEvent]
public readonly record struct SoulVesselEmptyingEvent(EntityUid User, EntityUid? ReleasedMind = null);
