namespace Content.Client._Sunrise.Particles;

/// <summary>После аварийной очистки владельцы эмиттеров отменяют запланированные запуски и освобождают ссылки.</summary>
[ByRefEvent]
internal readonly record struct ParticlePanicEvent;
