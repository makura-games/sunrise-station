using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Content.Client.Parallax.Data;
using Content.Shared.CCVar;
using Robust.Client.Graphics; // Sunrise-Edit — shader-ресурсы слоёв.
using Robust.Shared.Prototypes;
using Robust.Shared.Configuration;

namespace Content.Client.Parallax.Managers;

// Sunrise-Edit — partial-расширение подготавливает и освобождает shader-ресурсы слоёв.
public sealed partial class ParallaxManager : IParallaxManager
{
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IConfigurationManager _configurationManager = default!;
    [Dependency] private IDependencyCollection _deps = null!;

    private ISawmill _sawmill = Logger.GetSawmill("parallax");

    public Vector2 ParallaxAnchor { get; set; }

    private readonly Dictionary<string, ParallaxLayerPrepared[]> _parallaxesLQ = new();
    private readonly Dictionary<string, ParallaxLayerPrepared[]> _parallaxesHQ = new();

    private readonly Dictionary<string, CancellationTokenSource> _loadingParallaxes = new();

    public bool IsLoaded(string name) => _parallaxesLQ.ContainsKey(name);

    public ParallaxLayerPrepared[] GetParallaxLayers(string name)
    {
        if (_configurationManager.GetCVar(CCVars.ParallaxLowQuality))
        {
            return !_parallaxesLQ.TryGetValue(name, out var lq) ? Array.Empty<ParallaxLayerPrepared>() : lq;
        }

        return !_parallaxesHQ.TryGetValue(name, out var hq) ? Array.Empty<ParallaxLayerPrepared>() : hq;
    }

    public void UnloadParallax(string name)
    {
        if (_loadingParallaxes.TryGetValue(name, out var loading))
        {
            _sawmill.Debug($"Cancelling loading parallax {name}");
            loading.Cancel();
            _loadingParallaxes.Remove(name, out _);
            return;
        }

        _sawmill.Debug($"Unloading parallax {name}");

        // Sunrise added start - общий HQ/LQ-массив владеет ресурсами только один раз.
        _parallaxesLQ.Remove(name, out var layersLq);
        _parallaxesHQ.Remove(name, out var layersHq);

        if (layersLq != null)
            UnloadPreparedLayers(layersLq);

        if (layersHq != null && !ReferenceEquals(layersLq, layersHq))
            UnloadPreparedLayers(layersHq);
        // Sunrise added end
    }

    public async void LoadDefaultParallax()
    {
        _sawmill.Level = LogLevel.Info;
        await LoadParallaxByName("Default");
    }

    public async Task LoadParallaxByName(string name)
    {
        if (_parallaxesLQ.ContainsKey(name) || _loadingParallaxes.ContainsKey(name)) return;

        // Cancel any existing load and setup the new cancellation token
        var token = new CancellationTokenSource();
        _loadingParallaxes[name] = token;
        var cancel = token.Token;

        // Begin (for real)
        _sawmill.Debug($"Loading parallax {name}");

        // Keep a list of layers we did successfully load, in case we have to cancel the load.
        var loadedLayers = new List<ParallaxLayerPrepared>();

        try
        {
            var parallaxPrototype = _prototypeManager.Index<ParallaxPrototype>(name);

            ParallaxLayerPrepared[][] layers;

            if (parallaxPrototype.LayersLQUseHQ)
            {
                layers = new ParallaxLayerPrepared[2][];
                layers[0] = layers[1] = await LoadParallaxLayers(parallaxPrototype.Layers, loadedLayers, cancel);
            }
            else
            {
                // Explicitly allocate params array to avoid sandbox violation since C# 14.
                var tasks = new[]
                {
                    LoadParallaxLayers(parallaxPrototype.Layers, loadedLayers, cancel),
                    LoadParallaxLayers(parallaxPrototype.LayersLQ, loadedLayers, cancel),
                };
                layers = await Task.WhenAll(tasks);
            }

            cancel.ThrowIfCancellationRequested();

            layers = FinalizeLoadedLayers(name, layers); // Sunrise-Edit — пропуск сломанных слоёв, seed, uniforms и время появления.

            _loadingParallaxes.Remove(name);

            _parallaxesLQ[name] = layers[1];
            _parallaxesHQ[name] = layers[0];

            _sawmill.Verbose($"Loading parallax {name} completed");
        }
        catch (OperationCanceledException)
        {
            _sawmill.Verbose($"Loading parallax {name} cancelled");
            UnloadPreparedLayers(loadedLayers); // Sunrise-Edit — освобождаем уже подготовленные ресурсы слоя.
        }
        catch (Exception ex)
        {
            _sawmill.Error($"Failed to load parallax {name}: {ex}");
            UnloadPreparedLayers(loadedLayers); // Sunrise-Edit — ошибка не оставляет загруженные ресурсы и shader instances.
        }
        finally
        {
            // Sunrise-Edit — после ошибки загрузку можно повторить, а отменённая загрузка не снимает запись новой.
            if (_loadingParallaxes.TryGetValue(name, out var current) && current == token)
                _loadingParallaxes.Remove(name);

            token.Dispose();
        }
    }

    private async Task<ParallaxLayerPrepared[]> LoadParallaxLayers(
        List<ParallaxLayerConfig> layersIn,
        List<ParallaxLayerPrepared> loadedLayers,
        CancellationToken cancel = default)
    {
        // Because this is async, make sure it doesn't change (prototype reloads could muck this up)
        // Since the tasks aren't awaited until the end, this should be fine
        var tasks = new Task<ParallaxLayerPrepared>[layersIn.Count];
        for (var i = 0; i < layersIn.Count; i++)
        {
            tasks[i] = LoadParallaxLayer(layersIn[i], loadedLayers, cancel);
        }
        return await Task.WhenAll(tasks);
    }

    private async Task<ParallaxLayerPrepared> LoadParallaxLayer(
        ParallaxLayerConfig config,
        List<ParallaxLayerPrepared> loadedLayers,
        CancellationToken cancel = default)
    {
        // Sunrise added start - обычные звёзды карт заменяются GPU-слоем, а сломанный слой не роняет весь параллакс.
        var textureSource = config.Texture;
        ShaderInstance? shader = null;
        var ownsShader = false;
        try
        {
            textureSource = ResolveLayerTextureSource(config, out var shaderId);

            // До подключения к серверу сетевых текстур нет: слой откладывается, а остальные рисуются сразу.
            if (ShouldDeferLayer(textureSource))
            {
                return new ParallaxLayerPrepared
                {
                    Texture = Texture.Transparent,
                    TextureSource = textureSource,
                    Config = config,
                    Failed = true,
                    Deferred = true,
                };
            }

            shader = CreateLayerShader(textureSource, shaderId, out ownsShader);

            var texture = await textureSource.GenerateTexture(cancel);
            var prepared = new ParallaxLayerPrepared
            {
                Texture = texture,
                TextureSource = textureSource,
                Config = config,
                TextureSize = GetLayerTextureSize(textureSource, texture),
                Shader = shader,
                OwnsShader = ownsShader,
            };

            loadedLayers.Add(prepared);
            return prepared;
        }
        catch (OperationCanceledException)
        {
            if (ownsShader)
                shader?.Dispose();

            throw;
        }
        catch (Exception ex)
        {
            if (ownsShader)
                shader?.Dispose();

            _sawmill.Error($"Failed to load parallax layer {textureSource.GetType().Name} (shader: {config.Shader ?? "none"}), the layer is skipped: {ex}");
            return new ParallaxLayerPrepared
            {
                Texture = Texture.Transparent,
                TextureSource = textureSource,
                Config = config,
                Failed = true,
            };
        }
        // Sunrise added end
    }
}

