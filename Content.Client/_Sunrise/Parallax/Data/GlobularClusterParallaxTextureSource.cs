using System.Numerics;
using JetBrains.Annotations;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемой vanilla-подсистемой.
namespace Content.Client.Parallax.Data;

/// <summary>
/// Шаровое звёздное скопление: плотное ядро по профилю Пламмера, отдельные звёзды на периферии
/// и мягкое свечение неразрешённых звёзд.
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class GlobularClusterParallaxTextureSource : ProceduralParallaxTextureSource
{
    private static readonly ProtoId<ShaderPrototype> Shader = "SunriseParallaxGlobularCluster";

    /// <summary>
    /// Число ячеек звёздной сетки по стороне холста. Чем больше, тем мельче и многочисленнее звёзды.
    /// </summary>
    [DataField]
    public float GridSize = 96f;

    /// <summary>
    /// Радиус ядра в долях радиуса холста.
    /// </summary>
    [DataField]
    public float CoreRadius = 0.12f;

    /// <summary>
    /// Внешний радиус скопления в долях радиуса холста.
    /// </summary>
    [DataField]
    public float TidalRadius = 0.95f;

    /// <summary>
    /// Вероятность появления звезды в ячейке у центра скопления.
    /// </summary>
    [DataField]
    public float StarDensity = 0.85f;

    /// <summary>
    /// Сила свечения неразрешённых звёзд.
    /// </summary>
    [DataField]
    public float GlowStrength = 0.55f;

    /// <summary>
    /// Общий множитель яркости.
    /// </summary>
    [DataField]
    public float Brightness = 1f;

    /// <summary>
    /// Цвет старых звёзд ядра.
    /// </summary>
    [DataField]
    public Color CoreColor = Color.FromHex("#FFE9C4");

    /// <summary>
    /// Цвет звёзд гало.
    /// </summary>
    [DataField]
    public Color HaloColor = Color.FromHex("#BFD4FF");

    /// <summary>
    /// Скорость мерцания отдельных звёзд.
    /// </summary>
    [DataField]
    public float TwinkleSpeed = 1.2f;

    public GlobularClusterParallaxTextureSource()
    {
        Size = new Vector2(160f, 160f);
    }

    public override ProtoId<ShaderPrototype>? DefaultShader => Shader;

    public override bool KeepInView => true;

    public override void ApplyParameters(ShaderInstance shader, float seed, IDependencyCollection dependencies)
    {
        base.ApplyParameters(shader, seed, dependencies);
        shader.SetParameter("gridSize", GridSize);
        shader.SetParameter("coreRadius", CoreRadius);
        shader.SetParameter("tidalRadius", TidalRadius);
        shader.SetParameter("starDensity", StarDensity);
        shader.SetParameter("glowStrength", GlowStrength);
        shader.SetParameter("brightness", Brightness);
        shader.SetParameter("coreColor", CoreColor);
        shader.SetParameter("haloColor", HaloColor);
        shader.SetParameter("twinkleSpeed", TwinkleSpeed);
    }
}
