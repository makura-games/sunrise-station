using System.Numerics;
using Content.Client._Sunrise;
using Content.Client._Sunrise.Parallax;
using Content.Client.Parallax.Data;
using Content.Shared._Sunrise.Parallax;
using Robust.Client;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым vanilla-менеджером.
namespace Content.Client.Parallax.Managers;

public sealed partial class ParallaxManager : IPostInjectInit
{
    [Dependency] private NetTexturesManager _netTexturesManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IBaseClient _baseClient = default!;

    // Параллаксы, у которых часть слоёв ждёт подключения к серверу.
    private readonly HashSet<string> _deferredParallaxes = new();

    /// <summary>
    /// Заменяет слой CPU-генератора звёзд vanilla на звёздное небо, если какой-либо
    /// <see cref="ParallaxStarfieldPrototype"/> явно объявил замену этого конфига.
    /// Так upstream-прототипы карт остаются нетронутыми, а замена видна в YAML.
    /// </summary>
    private IParallaxTextureSource ResolveLayerTextureSource(
        ParallaxLayerConfig config,
        out string? shader)
    {
        shader = config.Shader;
        if (config.Texture is not GeneratedParallaxTextureSource generated)
            return config.Texture;

        foreach (var starfield in _prototypeManager.EnumeratePrototypes<ParallaxStarfieldPrototype>())
        {
            if (!starfield.ReplacesGenerated.Contains(generated.ParallaxConfigPath))
                continue;

            // Шейдер слоя vanilla рассчитан на сгенерированную текстуру, у неба свой.
            shader = null;
            return SkyParallaxTextureSource.CreateReplacement(starfield.ID);
        }

        return config.Texture;
    }

    private ShaderInstance? CreateLayerShader(
        IParallaxTextureSource textureSource,
        string? shader,
        out bool ownsShader)
    {
        ownsShader = false;
        if (textureSource is ProceduralParallaxTextureSource procedural)
        {
            // Процедурный слой без своего шейдера в конфиге использует шейдер источника.
            if (string.IsNullOrEmpty(shader) || string.Equals(shader, "unshaded", StringComparison.Ordinal))
                shader = procedural.DefaultShader;

            if (string.IsNullOrEmpty(shader))
            {
                throw new InvalidOperationException(
                    $"{textureSource.GetType().Name} requires an explicit shader prototype");
            }

            // Uniforms процедурного слоя меняются, поэтому экземпляр всегда уникальный.
            ownsShader = true;
            return _prototypeManager.Index<ShaderPrototype>(shader).InstanceUnique();
        }

        if (string.IsNullOrEmpty(shader))
            return null;

        return _prototypeManager.Index<ShaderPrototype>(shader).Instance();
    }

    private static Vector2 GetLayerTextureSize(IParallaxTextureSource textureSource, Texture texture)
    {
        return textureSource is ProceduralParallaxTextureSource source
            ? Vector2.Max(source.Size, Vector2.One)
            : texture.Size;
    }

    /// <summary>
    /// Завершает подготовку загруженных слоёв: переносит параметры процедурных источников в шейдеры
    /// и запоминает время появления для плавного проявления.
    /// Seed без явного значения выводится из id параллакса и индекса слоя.
    /// </summary>
    private ParallaxLayerPrepared[][] FinalizeLoadedLayers(string name, ParallaxLayerPrepared[][] layerSets)
    {
        var now = (float) _timing.RealTime.TotalSeconds;
        var result = new ParallaxLayerPrepared[layerSets.Length][];
        for (var set = 0; set < layerSets.Length; set++)
        {
            var layers = layerSets[set];

            // HQ и LQ могут ссылаться на один массив, его достаточно настроить один раз.
            if (set > 0 && ReferenceEquals(layers, layerSets[set - 1]))
            {
                result[set] = result[set - 1];
                continue;
            }

            var kept = new List<ParallaxLayerPrepared>(layers.Length);
            for (var i = 0; i < layers.Length; i++)
            {
                var layer = layers[i];

                // После подключения параллакс с отложенными слоями загрузится заново.
                if (layer.Deferred)
                    _deferredParallaxes.Add(name);

                // Сломанный слой уже залогирован при загрузке и просто выпадает из параллакса.
                if (layer.Failed)
                    continue;

                layer.SourceIndex = i;
                layer.LoadedAt = now;
                if (layer.TextureSource is ProceduralParallaxTextureSource procedural && layer.Shader != null)
                    procedural.ApplyParameters(layer.Shader, procedural.Seed ?? GetLayerSeed(name, i), _deps);

                kept.Add(layer);
            }

            ParallaxDrawOrder.SortLayers(kept);
            result[set] = kept.ToArray();
        }

        return result;
    }

    /// <summary>
    /// Стабильный между запусками seed. <see cref="string.GetHashCode()"/> не подходит:
    /// он рандомизируется для каждого процесса.
    /// </summary>
    private static float GetLayerSeed(string name, int index)
    {
        // FNV-1a по имени, затем перемешивание с индексом слоя.
        var hash = 2166136261u;
        foreach (var character in name)
        {
            hash ^= character;
            hash *= 16777619u;
        }

        hash ^= (uint) (index + 1) * 0x9E3779B9u;
        hash *= 16777619u;

        // Хеши в шейдерах работают в домене 4096 ячеек, больший seed только теряет точность.
        return hash % 4096u;
    }

    private void UnloadPreparedLayers(IEnumerable<ParallaxLayerPrepared> layers)
    {
        foreach (var layer in layers)
        {
            layer.TextureSource.Unload(_deps);
            if (layer.OwnsShader)
                layer.Shader?.Dispose();
        }
    }

    private void OnNetworkTexturesInvalidated()
    {
        var names = new HashSet<string>(_parallaxesLQ.Keys);
        names.UnionWith(_parallaxesHQ.Keys);
        names.UnionWith(_loadingParallaxes.Keys);

        foreach (var name in names)
        {
            UnloadParallax(name);
        }

        // Повторно эти параллаксы никто не запросит: Default грузится один раз при старте, фон меню — при создании контрола.
        // Без перезагрузки карты без ParallaxComponent и меню остались бы чёрными. Слои с NetTextures дождутся нового подключения.
        foreach (var name in names)
        {
            _ = LoadParallaxByName(name);
        }
    }

    /// <summary>
    /// Слой с сетевой текстурой нельзя загрузить, пока сессия на сервере не построена.
    /// Раньше такой слой ждал подключения и держал чёрным весь параллакс, например фон главного меню.
    /// </summary>
    private bool ShouldDeferLayer(IParallaxTextureSource textureSource)
    {
        if (IsSessionReady(_baseClient.RunLevel))
            return false;

        return textureSource switch
        {
            ImageParallaxTextureSource image => ImageParallaxTextureSource.IsNetworkPath(image.Path),
            NebulaParallaxTextureSource nebula => ImageParallaxTextureSource.IsNetworkPath(nebula.Mask),
            _ => false,
        };
    }

    private void OnRunLevelChanged(object? sender, RunLevelChangedEventArgs args)
    {
        if (!IsSessionReady(args.NewLevel) || IsSessionReady(args.OldLevel) || _deferredParallaxes.Count == 0)
            return;

        // Сессия готова: параллаксы с отложенными слоями загружаются заново уже целиком.
        var names = new List<string>(_deferredParallaxes);
        _deferredParallaxes.Clear();
        foreach (var name in names)
        {
            UnloadParallax(name);
            _ = LoadParallaxByName(name);
        }
    }

    private static bool IsSessionReady(ClientRunLevel runLevel)
    {
        return runLevel is ClientRunLevel.Connected or ClientRunLevel.InGame;
    }

    void IPostInjectInit.PostInject()
    {
        _netTexturesManager.ResourcesInvalidated += OnNetworkTexturesInvalidated;
        _baseClient.RunLevelChanged += OnRunLevelChanged;
    }
}
