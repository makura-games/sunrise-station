using System.Numerics;
using Content.Shared._Sunrise.Light.ColorGrading;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.AlertLevel;
using Content.Shared.Station.Components;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Shaders.PostProcess;

/// <summary>
/// Плавно подводит цветокоррекцию обзора к той, что задана текущим уровнем тревоги станции игрока.
/// </summary>
public sealed partial class ColorGradingSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    [Dependency] private EntityQuery<StationMemberComponent> _memberQuery = default!;
    [Dependency] private EntityQuery<AlertLevelComponent> _alertQuery = default!;

    /// <summary>
    /// Секунды, за которые цветокоррекция проходит примерно две трети пути к новой.
    /// </summary>
    private const float FadeTime = 0.6f;

    /// <summary>
    /// Цветокоррекция для локального игрока с учётом его настройки силы.
    /// </summary>
    public Grade Current { get; private set; } = Grade.Identity;

    private Grade _smoothed = Grade.Identity;
    private string _preview = string.Empty;
    private bool _enabled;
    private float _strength;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, SunriseCCVars.ColorGradePreview, v => _preview = v, true);
        Subs.CVar(_cfg, SunriseCCVars.ColorGrading, v => _enabled = v, true);
        Subs.CVar(_cfg, SunriseCCVars.ColorGradingStrength, v => _strength = Math.Clamp(v, 0f, 1f), true);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var target = GetTarget();
        var t = 1f - MathF.Exp(-frameTime / FadeTime);
        _smoothed = Grade.Lerp(_smoothed, target, t);
        Current = Grade.Lerp(Grade.Identity, _smoothed, _strength);
    }

    private Grade GetTarget()
    {
        if (_preview != string.Empty)
        {
            return _proto.TryIndex<ColorGradePrototype>(_preview, out var previewProto)
                ? Grade.From(previewProto)
                : Grade.Identity;
        }

        if (!_enabled || _player.LocalEntity is not { } viewer)
            return Grade.Identity;

        if (Transform(viewer).GridUid is not { } grid
            || !_memberQuery.TryComp(grid, out var member)
            || !_alertQuery.TryComp(member.Station, out var alert)
            || !_proto.TryIndex(alert.CurrentAlertLevel, out var level)
            || level.ColorGrade is not { } gradeId
            || !_proto.TryIndex(gradeId, out var grade))
        {
            return Grade.Identity;
        }

        return Grade.From(grade);
    }

    /// <summary>
    /// Параметры цветокоррекции в том виде, в каком их принимает шейдер.
    /// </summary>
    public readonly record struct Grade(Vector3 Tint, Vector3 Shadows, float Saturation, float Contrast)
    {
        public static readonly Grade Identity = new(Vector3.One, Vector3.Zero, 1f, 1f);

        private static readonly Vector3 Luma = new(0.2126f, 0.7152f, 0.0722f);

        public bool IsIdentity
            => Vector3.DistanceSquared(Tint, Vector3.One) < 1e-6f
               && Shadows.LengthSquared() < 1e-6f
               && MathF.Abs(Saturation - 1f) < 1e-3f
               && MathF.Abs(Contrast - 1f) < 1e-3f;

        public static Grade From(ColorGradePrototype proto)
        {
            var tint = Color.FromSrgb(proto.Tint);
            var shadows = Color.FromSrgb(proto.Shadows);
            var tintRgb = new Vector3(tint.R, tint.G, tint.B);
            // Оттенок нормируется по яркости, чтобы менять цвет, а не затемнять картинку.
            var tintLuma = Vector3.Dot(tintRgb, Luma);
            if (tintLuma > 0.001f)
                tintRgb /= tintLuma;

            return new Grade(tintRgb, new Vector3(shadows.R, shadows.G, shadows.B), proto.Saturation, proto.Contrast);
        }

        public static Grade Lerp(Grade a, Grade b, float t)
            => new(Vector3.Lerp(a.Tint, b.Tint, t),
                Vector3.Lerp(a.Shadows, b.Shadows, t),
                a.Saturation + (b.Saturation - a.Saturation) * t,
                a.Contrast + (b.Contrast - a.Contrast) * t);
    }
}
