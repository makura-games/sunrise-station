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
/// Туманность как объект неба: квад со своей позицией, силуэт которого задаётся маской.
/// Это тёмное полупрозрачное газовое облако с рваным краем, клубящейся структурой, прожилками и слабой кромкой.
/// Форма статична, цвет задаётся полями, поэтому одна маска даёт туманности разных цветов.
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class NebulaParallaxTextureSource : ProceduralParallaxTextureSource
{
    private static readonly ProtoId<ShaderPrototype> Shader = "SunriseParallaxNebula";

    /// <summary>
    /// Текстура маски: красный канал — поле формы, зелёный — прожилки. Поддерживаются пути NetTextures.
    /// </summary>
    [DataField(required: true)]
    public ResPath Mask { get; private set; }

    /// <summary>
    /// Поворот маски внутри квада.
    /// </summary>
    [DataField]
    public Angle Angle = Angle.Zero;

    /// <summary>
    /// Отражает маску по горизонтали, чтобы одна форма не узнавалась на разных картах.
    /// </summary>
    [DataField]
    public bool Flip;

    /// <summary>
    /// Гасит поле маски к краям квада круглым окном. Нужно шумовым маскам, которые заполняют весь квад.
    /// Маскам с готовым силуэтом окно не нужно.
    /// </summary>
    [DataField]
    public bool Envelope;

    /// <summary>
    /// Значение поля маски, по которому проходит край туманности.
    /// </summary>
    [DataField]
    public float Threshold = 0.5f;

    /// <summary>
    /// Полуширина сглаживания края в единицах поля. Чем меньше, тем резче силуэт.
    /// </summary>
    [DataField]
    public float EdgeSoftness = 0.09f;

    /// <summary>
    /// Насколько шум рвёт край на языки и клочья. Ноль — гладкий силуэт маски.
    /// </summary>
    [DataField]
    public float EdgeRaggedness = 1f;

    /// <summary>
    /// Ширина светящейся кромки в единицах поля.
    /// </summary>
    [DataField]
    public float RimWidth = 0.35f;

    /// <summary>
    /// Яркость кромки.
    /// </summary>
    [DataField]
    public float RimStrength = 0.25f;

    /// <summary>
    /// Яркость нутра без прожилок. Малые значения дают тёмное пылевое облако.
    /// </summary>
    [DataField]
    public float InteriorBrightness = 0.1f;

    /// <summary>
    /// Яркость прожилок.
    /// </summary>
    [DataField]
    public float VeinStrength = 0.45f;

    /// <summary>
    /// Берёт прожилки из зелёного канала маски. Иначе они строятся как хребты мелкой выборки маски.
    /// </summary>
    [DataField]
    public bool VeinsFromMask;

    /// <summary>
    /// Масштаб мелкой выборки для прожилок, когда они не берутся из маски.
    /// </summary>
    [DataField]
    public float VeinScale = 3.2f;

    /// <summary>
    /// Скорость едва заметного дрейфа прожилок в долях маски в секунду. Силуэт при этом не меняется.
    /// </summary>
    [DataField]
    public float VeinDrift;

    /// <summary>
    /// Яркость горячих участков на кромке. Ноль их отключает.
    /// </summary>
    [DataField]
    public float HotStrength = 0.4f;

    /// <summary>
    /// Цвет горячих участков.
    /// </summary>
    [DataField]
    public Color HotColor = Color.FromHex("#FFD9B0");

    /// <summary>
    /// Общая непрозрачность. Сквозь разрежённые места газа видны звёзды.
    /// </summary>
    [DataField]
    public float Opacity = 0.42f;

    /// <summary>
    /// Цвет светлых областей: кромки и прожилок.
    /// </summary>
    [DataField]
    public Color Color = Color.FromHex("#7A3CC8");

    /// <summary>
    /// Цвет тёмного нутра.
    /// </summary>
    [DataField]
    public Color SecondaryColor = Color.FromHex("#1A0A30");

    public NebulaParallaxTextureSource()
    {
        Size = new Vector2(640f, 640f);
    }

    public override ProtoId<ShaderPrototype>? DefaultShader => Shader;

    public override void ApplyParameters(ShaderInstance shader, float seed, IDependencyCollection dependencies)
    {
        base.ApplyParameters(shader, seed, dependencies);
        shader.SetParameter("nebulaAngle", (float) Angle.Theta);
        shader.SetParameter("flip", Flip ? 1f : 0f);
        shader.SetParameter("envelope", Envelope ? 1f : 0f);
        shader.SetParameter("threshold", Threshold);
        shader.SetParameter("edgeSoftness", MathF.Max(EdgeSoftness, 0.001f));
        shader.SetParameter("edgeRaggedness", EdgeRaggedness);
        shader.SetParameter("rimWidth", RimWidth);
        shader.SetParameter("rimStrength", RimStrength);
        shader.SetParameter("interiorBrightness", InteriorBrightness);
        shader.SetParameter("veinStrength", VeinStrength);
        shader.SetParameter("veinsFromMask", VeinsFromMask ? 1f : 0f);
        shader.SetParameter("veinScale", VeinScale);
        shader.SetParameter("veinDrift", VeinDrift);
        shader.SetParameter("hotStrength", HotStrength);
        shader.SetParameter("hotColor", HotColor);
        shader.SetParameter("opacityScale", Opacity);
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
