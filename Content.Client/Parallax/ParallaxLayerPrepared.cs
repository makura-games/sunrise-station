using System;
using System.Numerics; // Sunrise-Edit — логический размер процедурного слоя.
using Robust.Client.Graphics;
using Content.Client.Parallax.Data;
using Robust.Shared.Graphics;

namespace Content.Client.Parallax;

/// <summary>
/// A 'prepared' (i.e. texture loaded and ready to use) parallax layer.
/// </summary>
public struct ParallaxLayerPrepared
{
    /// <summary>
    /// The loaded texture for this layer.
    /// </summary>
    public Texture Texture { get; set; }

    /// <summary>
    /// The configuration for this layer.
    /// </summary>
    public ParallaxLayerConfig Config { get; set; }

    // Sunrise added start - данные shader-слоя; partial struct с полями в разных объявлениях даёт CS0282.
    /// <summary>
    /// Actual texture source used to prepare the layer. It can replace the source stored in the prototype config.
    /// </summary>
    public IParallaxTextureSource TextureSource { get; set; }

    /// <summary>
    /// Индекс слоя в YAML до сортировки и отбрасывания незагруженных слоёв. Определяет вариации по seed.
    /// </summary>
    public int SourceIndex { get; set; }

    /// <summary>
    /// Logical source texture size in pixels. A procedural layer can use a 1x1 backing texture.
    /// </summary>
    public Vector2 TextureSize { get; set; }

    /// <summary>
    /// Shader instance prepared for this layer.
    /// </summary>
    public ShaderInstance? Shader { get; set; }

    /// <summary>
    /// Whether this layer owns its shader instance and must dispose it when unloaded.
    /// </summary>
    public bool OwnsShader { get; set; }

    /// <summary>
    /// Real time in seconds when the parallax became visible. Used to fade the layer in.
    /// </summary>
    public float LoadedAt { get; set; }

    /// <summary>
    /// The layer failed to load and is removed from the parallax instead of breaking it entirely.
    /// </summary>
    public bool Failed { get; set; }

    /// <summary>
    /// The layer needs a network texture that is unavailable until the client connects to a server.
    /// </summary>
    public bool Deferred { get; set; }
    // Sunrise added end
}

