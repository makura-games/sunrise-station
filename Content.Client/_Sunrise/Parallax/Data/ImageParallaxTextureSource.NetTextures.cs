using System.Threading;
using System.Threading.Tasks;
using Content.Client._Sunrise;
using Robust.Client;
using Robust.Client.Graphics;
using Robust.Shared.Utility;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемой vanilla-подсистемой.
namespace Content.Client.Parallax.Data;

public sealed partial class ImageParallaxTextureSource
{
    private const string NetworkTexturePrefix = "/NetTextures/";

    /// <summary>
    /// Проверяет, что текстура по этому пути приходит с сервера через NetTextures.
    /// </summary>
    internal static bool IsNetworkPath(ResPath path)
    {
        return path.ToString().StartsWith(NetworkTexturePrefix, StringComparison.Ordinal);
    }

    internal static bool TryGenerateNetworkTexture(
        ResPath path,
        CancellationToken cancel,
        out Task<Texture> texture)
    {
        var resourcePath = path.ToString();
        if (!resourcePath.StartsWith(NetworkTexturePrefix, StringComparison.Ordinal))
        {
            texture = default!;
            return false;
        }

        texture = GenerateNetworkTexture(resourcePath, cancel);
        return true;
    }

    private static async Task<Texture> GenerateNetworkTexture(string resourcePath, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        await WaitForSession(IoCManager.Resolve<IBaseClient>(), cancel);
        cancel.ThrowIfCancellationRequested();

        var textureManager = IoCManager.Resolve<NetTexturesManager>();
        if (textureManager.TryGetTexture(resourcePath, out var cachedTexture) && cachedTexture != null)
            return cachedTexture;

        var completion = new TaskCompletionSource<Texture>(); // TaskCreationOptions запрещён sandbox-ом.

        void OnResourceLoaded(string loadedPath)
        {
            if (loadedPath == resourcePath &&
                textureManager.TryGetTexture(resourcePath, out var loadedTexture) &&
                loadedTexture != null)
            {
                completion.TrySetResult(loadedTexture);
            }
        }

        void OnResourceLoadFailed(string failedPath)
        {
            if (failedPath == resourcePath)
                completion.TrySetResult(Texture.Transparent);
        }

        textureManager.ResourceLoaded += OnResourceLoaded;
        textureManager.ResourceLoadFailed += OnResourceLoadFailed;
        try
        {
            textureManager.EnsureResource(resourcePath);

            if (textureManager.TryGetTexture(resourcePath, out cachedTexture) && cachedTexture != null)
                return cachedTexture;

            if (textureManager.IsResourceLoadFailed(resourcePath))
                return Texture.Transparent;

            return await completion.Task.WaitAsync(cancel);
        }
        finally
        {
            textureManager.ResourceLoaded -= OnResourceLoaded;
            textureManager.ResourceLoadFailed -= OnResourceLoadFailed;
        }
    }

    /// <summary>
    /// Ждёт, пока сессия игрока будет полностью построена.
    /// </summary>
    /// <remarks>
    /// Сетевое событие подключения приходит раньше, чем сервер готов отвечать на запросы NetTextures.
    /// Запрос, отправленный в этот момент, теряется, а повторно клиент его не шлёт, поэтому параллакс,
    /// загружаемый при старте клиента (Default, фон меню), навсегда оставался чёрным.
    /// </remarks>
    private static async Task WaitForSession(IBaseClient client, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        if (IsSessionReady(client.RunLevel))
            return;

        var completion = new TaskCompletionSource(); // TaskCreationOptions запрещён sandbox-ом.

        void OnRunLevelChanged(object? _, RunLevelChangedEventArgs args)
        {
            if (IsSessionReady(args.NewLevel))
                completion.TrySetResult();
        }

        client.RunLevelChanged += OnRunLevelChanged;
        try
        {
            if (!IsSessionReady(client.RunLevel))
                await completion.Task.WaitAsync(cancel);
        }
        finally
        {
            client.RunLevelChanged -= OnRunLevelChanged;
        }
    }

    private static bool IsSessionReady(ClientRunLevel runLevel)
    {
        return runLevel is ClientRunLevel.Connected or ClientRunLevel.InGame;
    }
}
