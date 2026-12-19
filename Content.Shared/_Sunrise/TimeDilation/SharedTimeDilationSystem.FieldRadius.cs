namespace Content.Shared._Sunrise.TimeDilation;

public sealed partial class SharedTimeDilationSystem
{
    /// <summary>Возвращает время, по которому обновляются граница и визуал поля.</summary>
    public TimeSpan GetFieldTime(EntityUid uid, MetaDataComponent? metadata = null) =>
        _timing.CurTime - _fieldMetadata.GetPauseTime(uid, metadata);

    /// <summary>Возвращает фактический радиус поля с учётом всех переходов.</summary>
    public float GetFieldRadius(Entity<TimeDilationFieldComponent> ent, TimeSpan? at = null)
    {
        var field = ent.Comp;
        var endTime = _net.IsServer ? GetLiveFieldEndTime(ent) : field.EndTime;
        if (field.ExpansionSpeed <= 0f && field.GrowDuration <= TimeSpan.Zero && endTime == null && field.RadiusChangeEnd == null)
            return field.Radius;

        var now = at ?? GetFieldTime(ent);
        var radius = GetBaseFieldRadius(field, now);
        var expansion = GetExpandingRadius(field, now, radius);
        var contraction = 1f;
        if (endTime is { } end)
        {
            if (now >= end)
                return 0f;

            if (field.ShrinkDuration > TimeSpan.Zero)
                contraction = SmoothFraction(end - now, field.ShrinkDuration);
        }

        return MathF.Min(expansion, radius * contraction);
    }

    private TimeSpan? GetLiveFieldEndTime(EntityUid uid, TimeSpan? fieldTime = null) =>
        _despawnQuery.TryComp(uid, out var despawn) && float.IsFinite(despawn.Lifetime)
            ? (fieldTime ?? GetFieldTime(uid)) + TimeSpan.FromSeconds(MathF.Max(0f, despawn.Lifetime))
            : null;

    private static float GetExpandingRadius(TimeDilationFieldComponent field, TimeSpan now, float baseRadius)
    {
        var elapsed = now - field.StartTime;
        if (field.ExpansionSpeed > 0f)
            return Math.Clamp((float) elapsed.TotalSeconds * field.ExpansionSpeed, 0f, baseRadius);

        return field.GrowDuration > TimeSpan.Zero
            ? baseRadius * SmoothFraction(elapsed, field.GrowDuration)
            : baseRadius;
    }

    /// <summary>
    /// Задаёт базовый радиус существующего поля. При ненулевой длительности
    /// переход начинается с текущего базового радиуса и не сбрасывает фазы жизни поля.
    /// </summary>
    public void SetFieldRadius(Entity<TimeDilationFieldComponent?> ent, float radius, TimeSpan duration = default)
    {
        if (!float.IsFinite(radius) || radius < 0f)
            throw new ArgumentOutOfRangeException(nameof(radius));

        if (duration < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(duration));

        if (!_net.IsServer || !Resolve(ent, ref ent.Comp))
            return;

        var now = GetFieldTime(ent);
        var field = ent.Comp;
        field.RadiusFrom = GetBaseFieldRadius(field, now);
        field.RadiusChangeStart = now;
        field.RadiusChangeEnd = duration > TimeSpan.Zero ? now + duration : null;
        field.Radius = radius;
        Dirty(ent, field);
    }

    /// <summary>Сдвигает переход радиуса, когда течение времени его владельца замедляется.</summary>
    public void DelayFieldRadiusTransition(Entity<TimeDilationFieldComponent> ent, TimeSpan delay)
    {
        if (!_net.IsServer || delay <= TimeSpan.Zero || ent.Comp.RadiusChangeEnd is not { } end)
            return;

        ent.Comp.RadiusChangeStart += delay;
        ent.Comp.RadiusChangeEnd = end + delay;
        Dirty(ent, ent.Comp);
    }

    /// <summary>Назначает визуальный шейдер существующего поля. Значение null выключает отрисовку.</summary>
    public void SetFieldShader(Entity<TimeDilationFieldComponent?> ent, string? shader, bool useScreenTexture = false)
    {
        if (!_net.IsServer || !Resolve(ent, ref ent.Comp))
            return;

        ent.Comp.Shader = shader;
        ent.Comp.ShaderUsesScreenTexture = useScreenTexture;
        Dirty(ent, ent.Comp);
    }

    private static float GetBaseFieldRadius(TimeDilationFieldComponent field, TimeSpan now)
    {
        if (field.RadiusChangeEnd is not { } end || end <= now)
            return field.Radius;

        var progress = SmoothFraction(now - field.RadiusChangeStart, end - field.RadiusChangeStart);
        return MathHelper.Lerp(field.RadiusFrom, field.Radius, progress);
    }

    private static float SmoothFraction(TimeSpan elapsed, TimeSpan duration)
    {
        var t = (float) Math.Clamp(elapsed / duration, 0.0, 1.0);
        return t * t * (3f - 2f * t);
    }
}
