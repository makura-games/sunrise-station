using System.Numerics;
using JetBrains.Annotations;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемой vanilla-подсистемой.
namespace Content.Client.Parallax.Data;

/// <summary>
/// Чёрная дыра с аккреционным диском: непрозрачный горизонт, фотонное кольцо, наклонный диск
/// с кеплеровским вращением, доплеровским усилением и линзированной дугой над горизонтом.
/// Слой должен стоять после звёздных слоёв, чтобы горизонт закрывал звёзды за собой.
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class BlackHoleParallaxTextureSource : ProceduralParallaxTextureSource
{
    private static readonly ProtoId<ShaderPrototype> Shader = "SunriseParallaxBlackHole";

    /// <summary>
    /// Радиус горизонта событий в долях радиуса холста.
    /// </summary>
    [DataField]
    public float HorizonRadius = 0.15f;

    /// <summary>
    /// Внутренний радиус аккреционного диска в долях радиуса холста.
    /// </summary>
    [DataField]
    public float DiskInner = 0.21f;

    /// <summary>
    /// Внешний радиус аккреционного диска в долях радиуса холста.
    /// </summary>
    [DataField]
    public float DiskOuter = 0.7f;

    /// <summary>
    /// Наклон диска: отношение малой оси к большой. Маленькие значения — диск почти с ребра.
    /// </summary>
    [DataField]
    public float Tilt = 0.2f;

    /// <summary>
    /// Поворот всей системы на холсте.
    /// </summary>
    [DataField]
    public Angle DiskAngle = Angle.Zero;

    /// <summary>
    /// Цвет горячей внутренней части диска.
    /// </summary>
    [DataField]
    public Color HotColor = Color.FromHex("#FFF2D0");

    /// <summary>
    /// Цвет холодной внешней части диска.
    /// </summary>
    [DataField]
    public Color CoolColor = Color.FromHex("#FF6A1F");

    /// <summary>
    /// Угловая скорость внутреннего края диска.
    /// </summary>
    [DataField]
    public float SpinSpeed = 0.5f;

    /// <summary>
    /// Сила доплеровского усиления приближающейся стороны диска.
    /// </summary>
    [DataField]
    public float DopplerStrength = 0.5f;

    /// <summary>
    /// Яркость фотонного кольца.
    /// </summary>
    [DataField]
    public float RingBrightness = 1.1f;

    /// <summary>
    /// Ширина линзированной дуги относительно ширины диска.
    /// </summary>
    [DataField]
    public float LensStrength = 1f;

    /// <summary>
    /// Сила турбулентных полос в диске, от 0 до 1.
    /// </summary>
    [DataField]
    public float Turbulence = 0.6f;

    /// <summary>
    /// Общий множитель яркости.
    /// </summary>
    [DataField]
    public float Brightness = 1f;

    /// <summary>
    /// Радиус Эйнштейна в долях радиуса холста: на этом расстоянии звёзды неба за дырой растягиваются в кольцо.
    /// Ноль отключает искривление звёзд.
    /// </summary>
    [DataField]
    public float Lensing = 0.3f;

    public BlackHoleParallaxTextureSource()
    {
        Size = new Vector2(320f, 320f);
    }

    public override ProtoId<ShaderPrototype>? DefaultShader => Shader;

    public override bool KeepInView => true;

    public override void ApplyParameters(ShaderInstance shader, float seed, IDependencyCollection dependencies)
    {
        base.ApplyParameters(shader, seed, dependencies);
        shader.SetParameter("horizonRadius", HorizonRadius);
        shader.SetParameter("diskInner", DiskInner);
        shader.SetParameter("diskOuter", DiskOuter);
        shader.SetParameter("tilt", Tilt);
        shader.SetParameter("diskAngle", (float) DiskAngle.Theta);
        shader.SetParameter("hotColor", HotColor);
        shader.SetParameter("coolColor", CoolColor);
        shader.SetParameter("spinSpeed", SpinSpeed);
        shader.SetParameter("dopplerStrength", DopplerStrength);
        shader.SetParameter("ringBrightness", RingBrightness);
        shader.SetParameter("lensStrength", LensStrength);
        shader.SetParameter("turbulence", Turbulence);
        shader.SetParameter("brightness", Brightness);
    }
}
