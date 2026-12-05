using System.Numerics;
using JetBrains.Annotations;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемой vanilla-подсистемой.
namespace Content.Client.Parallax.Data;

/// <summary>
/// Близкая звезда: диск фотосферы с потемнением к краю и грануляцией, корона с лучами
/// и дифракционные лучи, как на снимке телескопа.
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class SunParallaxTextureSource : ProceduralParallaxTextureSource
{
    private static readonly ProtoId<ShaderPrototype> Shader = "SunriseParallaxSun";

    /// <summary>
    /// Радиус диска фотосферы в долях радиуса холста.
    /// </summary>
    [DataField]
    public float DiskRadius = 0.16f;

    /// <summary>
    /// Цвет фотосферы. Задаёт спектральный класс звезды.
    /// </summary>
    [DataField]
    public Color Color = Color.FromHex("#FFF1D6");

    /// <summary>
    /// Цвет короны и дифракционных лучей.
    /// </summary>
    [DataField]
    public Color CoronaColor = Color.FromHex("#FFC46B");

    /// <summary>
    /// Масштаб затухания короны в долях радиуса холста.
    /// </summary>
    [DataField]
    public float CoronaSize = 0.12f;

    /// <summary>
    /// Число лучей короны.
    /// </summary>
    [DataField]
    public float RayCount = 9f;

    /// <summary>
    /// Контраст лучей короны, от 0 до 1.
    /// </summary>
    [DataField]
    public float RayStrength = 0.35f;

    /// <summary>
    /// Число дифракционных лучей. Используются чётные значения до 8.
    /// </summary>
    [DataField]
    public float SpikeCount = 4f;

    /// <summary>
    /// Яркость дифракционных лучей.
    /// </summary>
    [DataField]
    public float SpikeStrength = 0.35f;

    /// <summary>
    /// Толщина дифракционных лучей в долях радиуса холста.
    /// </summary>
    [DataField]
    public float SpikeWidth = 0.006f;

    /// <summary>
    /// Потемнение диска к краю, от 0 до 1.
    /// </summary>
    [DataField]
    public float LimbDarkening = 0.55f;

    /// <summary>
    /// Контраст грануляции поверхности, от 0 до 1.
    /// </summary>
    [DataField]
    public float Granulation = 0.18f;

    /// <summary>
    /// Скорость «дыхания» короны.
    /// </summary>
    [DataField]
    public float PulseSpeed = 0.6f;

    /// <summary>
    /// Общий множитель яркости.
    /// </summary>
    [DataField]
    public float Brightness = 1f;

    public SunParallaxTextureSource()
    {
        Size = new Vector2(256f, 256f);
    }

    public override ProtoId<ShaderPrototype>? DefaultShader => Shader;

    public override bool KeepInView => true;

    public override void ApplyParameters(ShaderInstance shader, float seed, IDependencyCollection dependencies)
    {
        base.ApplyParameters(shader, seed, dependencies);
        shader.SetParameter("diskRadius", DiskRadius);
        shader.SetParameter("photosphereColor", Color);
        shader.SetParameter("coronaColor", CoronaColor);
        shader.SetParameter("coronaSize", CoronaSize);
        shader.SetParameter("rayCount", RayCount);
        shader.SetParameter("rayStrength", RayStrength);
        shader.SetParameter("spikeCount", SpikeCount);
        shader.SetParameter("spikeStrength", SpikeStrength);
        shader.SetParameter("spikeWidth", SpikeWidth);
        shader.SetParameter("limbDarkening", LimbDarkening);
        shader.SetParameter("granulation", Granulation);
        shader.SetParameter("pulseSpeed", PulseSpeed);
        shader.SetParameter("brightness", Brightness);
    }
}
