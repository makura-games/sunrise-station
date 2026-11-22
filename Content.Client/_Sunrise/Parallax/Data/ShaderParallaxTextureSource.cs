using System.Numerics;
using JetBrains.Annotations;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемой vanilla-подсистемой.
namespace Content.Client.Parallax.Data;

/// <summary>
/// Процедурный слой с произвольным шейдером из конфига слоя. Параметры берутся из shader-прототипа,
/// кроме <c>seed</c>, который подставляется автоматически.
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class ShaderParallaxTextureSource : ProceduralParallaxTextureSource
{
    public ShaderParallaxTextureSource()
    {
        // Звёздные поля рассчитаны на холст размером с экран 1080p.
        Size = new Vector2(1920f, 1080f);
    }
}
