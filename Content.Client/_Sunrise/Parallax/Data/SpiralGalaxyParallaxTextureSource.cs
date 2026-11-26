using System.Numerics;
using JetBrains.Annotations;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемой vanilla-подсистемой.
namespace Content.Client.Parallax.Data;

/// <summary>
/// Далёкая спиральная галактика: яркий балдж, логарифмические рукава с пылевыми прожилками
/// и розовыми областями звездообразования.
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class SpiralGalaxyParallaxTextureSource : ProceduralParallaxTextureSource
{
    private static readonly ProtoId<ShaderPrototype> Shader = "SunriseParallaxSpiralGalaxy";

    /// <summary>
    /// Число спиральных рукавов. Должно быть целым, иначе на рукавах появится шов.
    /// </summary>
    [DataField]
    public int Arms = 2;

    /// <summary>
    /// Закрученность рукавов.
    /// </summary>
    [DataField]
    public float Twist = 1.8f;

    /// <summary>
    /// Наклон диска: отношение малой оси к большой.
    /// </summary>
    [DataField]
    public float Tilt = 0.5f;

    /// <summary>
    /// Поворот галактики на холсте.
    /// </summary>
    [DataField]
    public Angle Angle = Angle.Zero;

    /// <summary>
    /// Цвет балджа.
    /// </summary>
    [DataField]
    public Color CoreColor = Color.FromHex("#FFE7B8");

    /// <summary>
    /// Цвет молодых звёзд в рукавах.
    /// </summary>
    [DataField]
    public Color ArmColor = Color.FromHex("#9FC3FF");

    /// <summary>
    /// Резкость рукавов. Чем больше, тем рукава тоньше.
    /// </summary>
    [DataField]
    public float ArmWidth = 3f;

    /// <summary>
    /// Радиус балджа в долях радиуса холста.
    /// </summary>
    [DataField]
    public float CoreSize = 0.13f;

    /// <summary>
    /// Клочковатость рукавов, от 0 до 1.
    /// </summary>
    [DataField]
    public float Clumpiness = 0.6f;

    /// <summary>
    /// Скорость вращения в радианах в секунду. Для далёкой галактики должна быть очень малой.
    /// </summary>
    [DataField]
    public float RotationSpeed = 0.004f;

    /// <summary>
    /// Общий множитель яркости.
    /// </summary>
    [DataField]
    public float Brightness = 0.8f;

    public SpiralGalaxyParallaxTextureSource()
    {
        Size = new Vector2(192f, 192f);
    }

    public override ProtoId<ShaderPrototype>? DefaultShader => Shader;

    public override bool KeepInView => true;

    public override void ApplyParameters(ShaderInstance shader, float seed, IDependencyCollection dependencies)
    {
        base.ApplyParameters(shader, seed, dependencies);
        shader.SetParameter("arms", (float) Arms);
        shader.SetParameter("twist", Twist);
        shader.SetParameter("tilt", Tilt);
        shader.SetParameter("galaxyAngle", (float) Angle.Theta);
        shader.SetParameter("coreColor", CoreColor);
        shader.SetParameter("armColor", ArmColor);
        shader.SetParameter("armWidth", ArmWidth);
        shader.SetParameter("coreSize", CoreSize);
        shader.SetParameter("clumpiness", Clumpiness);
        shader.SetParameter("rotationSpeed", RotationSpeed);
        shader.SetParameter("brightness", Brightness);
    }
}
