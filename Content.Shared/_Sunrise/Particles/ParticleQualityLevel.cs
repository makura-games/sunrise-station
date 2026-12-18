namespace Content.Shared._Sunrise.Particles;

/// <summary>
/// Уровни качества частиц, на которые опираются LOD-правила прототипов.
/// </summary>
public enum ParticleQualityLevel : byte
{
    /// <summary>Частицы выключены, работают только критичные эффекты.</summary>
    Off,

    /// <summary>25% частиц каждого эмиттера.</summary>
    Low,

    /// <summary>50% частиц каждого эмиттера.</summary>
    Medium,

    /// <summary>Полное количество частиц.</summary>
    High,
}
