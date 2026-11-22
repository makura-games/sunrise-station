using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Content.Client.IoC;
using Content.Client.Resources;
using JetBrains.Annotations;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемой vanilla-подсистемой.
namespace Content.Client.Parallax.Data;

/// <summary>
/// Туманность как объект неба: квад со своей позицией и размером, форма которого задаётся маской,
/// а внутренний узор медленно течёт. В отличие от тайлового слоя не повторяется сеткой
/// и не зависит от пропорций холста.
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class NebulaParallaxTextureSource : ProceduralParallaxTextureSource
{
    private static readonly ProtoId<ShaderPrototype> Shader = "SunriseParallaxNebula";

    /// <summary>
    /// Текстура маски, задающая форму и узор туманности. Поддерживаются пути NetTextures.
    /// </summary>
    [DataField(required: true)]
    public ResPath Mask { get; private set; }

    /// <summary>
    /// Полуоси оболочки туманности в долях половины высоты квада.
    /// Вместе с размытием края должны помещаться в квад, иначе край обрежется.
    /// </summary>
    [DataField]
    public Vector2 Ellipse = new(0.65f, 0.38f);

    /// <summary>
    /// Поворот туманности внутри квада.
    /// </summary>
    [DataField]
    public Angle Angle = Angle.Zero;

    /// <summary>
    /// Масштаб маски внутри оболочки.
    /// </summary>
    [DataField]
    public Vector2 MaskScale = Vector2.One;

    /// <summary>
    /// Сдвиг маски внутри оболочки.
    /// </summary>
    [DataField]
    public Vector2 MaskOffset = Vector2.Zero;

    /// <summary>
    /// Масштаб детальных выборок маски.
    /// </summary>
    [DataField]
    public float DetailScale = 2.7f;

    /// <summary>
    /// Сдвиг детальных выборок маски.
    /// </summary>
    [DataField]
    public Vector2 DetailOffset = Vector2.Zero;

    /// <summary>
    /// Скорость течения внутреннего узора в долях маски в секунду.
    /// </summary>
    [DataField]
    public Vector2 FlowSpeed = Vector2.Zero;

    /// <summary>
    /// Порог плотности, ниже которого туманность прозрачна.
    /// </summary>
    [DataField]
    public float MaskThreshold = 0.34f;

    /// <summary>
    /// Контраст крупной формы.
    /// </summary>
    [DataField]
    public float MaskExponent = 1.35f;

    /// <summary>
    /// Мягкость края оболочки.
    /// </summary>
    [DataField]
    public float EdgeSoftness = 0.3f;

    /// <summary>
    /// Сила искажения формы шумом.
    /// </summary>
    [DataField]
    public float WarpStrength = 0.065f;

    /// <summary>
    /// Сила разбиения формы на облачные полости.
    /// </summary>
    [DataField]
    public float DetailStrength = 0.38f;

    /// <summary>
    /// Сила тонких прожилок.
    /// </summary>
    [DataField]
    public float FilamentStrength = 0.26f;

    /// <summary>
    /// Множитель непрозрачности.
    /// </summary>
    [DataField]
    public float Opacity = 0.24f;

    /// <summary>
    /// Предел непрозрачности, чтобы туманность не закрывала звёзды целиком.
    /// </summary>
    [DataField]
    public float MaxOpacity = 0.42f;

    /// <summary>
    /// Основной цвет плотных областей.
    /// </summary>
    [DataField]
    public Color Color = Color.FromHex("#FF267F");

    /// <summary>
    /// Цвет разреженных областей.
    /// </summary>
    [DataField]
    public Color SecondaryColor = Color.FromHex("#50105F");

    public NebulaParallaxTextureSource()
    {
        Size = new Vector2(1024f, 1024f);
    }

    public override ProtoId<ShaderPrototype>? DefaultShader => Shader;

    public override void ApplyParameters(ShaderInstance shader, float seed, IDependencyCollection dependencies)
    {
        base.ApplyParameters(shader, seed, dependencies);
        shader.SetParameter("ellipse", Vector2.Max(Ellipse, new Vector2(0.01f)));
        shader.SetParameter("nebulaAngle", (float) Angle.Theta);
        shader.SetParameter("maskScale", MaskScale);
        shader.SetParameter("maskOffset", MaskOffset);
        shader.SetParameter("detailScale", DetailScale);
        shader.SetParameter("detailOffset", DetailOffset);
        shader.SetParameter("flowSpeed", FlowSpeed);
        shader.SetParameter("maskThreshold", MaskThreshold);
        shader.SetParameter("maskExponent", MaskExponent);
        shader.SetParameter("edgeSoftness", EdgeSoftness);
        shader.SetParameter("warpStrength", WarpStrength);
        shader.SetParameter("detailStrength", DetailStrength);
        shader.SetParameter("filamentStrength", FilamentStrength);
        shader.SetParameter("opacityScale", Opacity);
        shader.SetParameter("maxOpacity", MaxOpacity);
        shader.SetParameter("nebulaColor", Color);
        shader.SetParameter("secondaryColor", SecondaryColor);
    }

    protected override async Task<Texture> GenerateBackingTexture(CancellationToken cancel)
    {
        // Маска рисуется как основная текстура квада, шейдер читает её через zTexture.
        if (ImageParallaxTextureSource.TryGenerateNetworkTexture(Mask, cancel, out var networkTexture))
            return await networkTexture;

        return StaticIoC.ResC.GetTexture(Mask);
    }
}
