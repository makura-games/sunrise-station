using Content.Shared._Sunrise.SpaceEffects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.SpaceEffects;

/// <summary>
/// Оверлей размытия и искажения по краям экрана при нахождении игрока в вакууме.
/// </summary>
public sealed partial class SpaceVacuumOverlay : Overlay
{
    /// <summary>
    /// Зависимости оверлея размытия вакуума.
    /// </summary>
    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;

    private static readonly ProtoId<ShaderPrototype> ShaderId = "SunriseVacuumEdgeBlur";
    private readonly ShaderInstance _shader;
    private float _currentIntensity;
    private EntityUid? _lastEntity;

    /// <inheritdoc/>
    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    /// <inheritdoc/>
    public override bool RequestScreenTexture => true;

    /// <summary>
    /// Создаёт экземпляр оверлея вакуума и загружает шейдер.
    /// </summary>
    public SpaceVacuumOverlay()
    {
        IoCManager.InjectDependencies(this);
        _shader = _prototypeManager.Index(ShaderId).InstanceUnique();
    }

    /// <inheritdoc/>
    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        var localEntity = _playerManager.LocalEntity;
        if (localEntity != _lastEntity)
        {
            _lastEntity = localEntity;
            _currentIntensity = 0f;
        }

        if (localEntity == null ||
            !_entityManager.TryGetComponent<SpaceVacuumEffectComponent>(localEntity, out var vacuum))
        {
            _currentIntensity = 0f;
            return;
        }

        var target = vacuum.InVacuum ? vacuum.EffectMultiplier : 0f;
        // Переводим коэффициент сглаживания 0.08 на 60 FPS в шаг, независимый от частоты кадров.
        var factor = 1f - MathF.Pow(0.92f, 60f * args.DeltaSeconds);
        _currentIntensity = MathHelper.Lerp(_currentIntensity, target, factor);
    }

    /// <inheritdoc/>
    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _currentIntensity > 0.01f;
    }

    /// <inheritdoc/>
    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null)
            return;

        _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
        _shader.SetParameter("Intensity", _currentIntensity);

        var handle = args.WorldHandle;
        handle.UseShader(_shader);
        handle.DrawRect(args.WorldBounds, Color.White);
        handle.UseShader(null);
    }
}
