using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared._Sunrise.CartridgeLoader.Cartridges;
using Content.Shared._Sunrise.NetTextures;
using Robust.Server.Player;
using Robust.Shared.ContentPack;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Network.Transfer;
using Robust.Shared.Player;
using Robust.Shared.Utility;
using ByteHelpers = Robust.Shared.Utility.ByteHelpers;

namespace Content.Server._Sunrise;

/// <summary>
/// Менеджер динамической загрузки сетевых текстур с сервера на клиент.
/// Использует High Bandwidth Transfer (WebSocket), чтобы не блокировать основной игровой трафик,
/// и публикует статический манифест хешей для клиентского дискового кэша.
/// </summary>
public sealed partial class NetTexturesManager
{
    private const string TransferKeyNetTextures = "TransferKeyNetTextures";
    private const int MaxConcurrentTransferWorkers = 2;
    private const long TransferPacingBytesPerSecond = 3L * 1024 * 1024;
    private const long TransferPacingBurstBytes = 256L * 1024;
    private const string AllowedPrefix = "/NetTextures/";
    private static readonly ResPath StaticRootPath = new("/NetTextures");

    [Dependency] private IResourceManager _resourceManager = default!;
    [Dependency] private IServerNetManager _netManager = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private ILogManager _logManager = default!;
    [Dependency] private ITransferManager _transferManager = default!;

    private ISawmill _sawmill = default!;

    /// <summary>
    /// Динамически зарегистрированные in-memory ресурсы текущего раунда (например, фото КПК).
    /// </summary>
    private readonly Dictionary<ResPath, byte[]> _dynamicResources = new();
    private readonly Lock _dynamicResourcesLock = new();

    private readonly Queue<TransferRequest> _pendingTransferRequests = new();
    private readonly HashSet<(INetChannel Channel, ResPath Path)> _queuedTransferKeys = new();
    private readonly HashSet<(INetChannel Channel, ResPath Path)> _activeTransferKeys = new();
    private readonly Lock _transferQueueLock = new();

    private readonly Dictionary<ResPath, StaticTransferBundle> _staticBundles = new();
    private readonly Dictionary<ResPath, Task<StaticTransferBundle?>> _staticBundleTasks = new();
    private readonly Lock _staticBundleLock = new();

    private readonly HashSet<INetChannel> _manifestSentChannels = new();
    private readonly Lock _manifestLock = new();
    private Task<NetTextureManifestEntry[][]>? _staticManifestTask;

    private int _activeTransferWorkers;

    /// <summary>
    /// Callback для обработки снимков. PhotoCartridgeSystem регистрирует здесь себя.
    /// </summary>
    public Action<PdaPhotoCaptureMessage>? OnPhotoCaptureMessage { get; set; }

    /// <summary>
    /// Регистрирует сетевые сообщения, обработчики запросов и фоновую индексацию статического манифеста.
    /// </summary>
    public void Initialize()
    {
        _sawmill = _logManager.GetSawmill("network.textures");
        _netManager.RegisterNetMessage<RequestNetworkResourceMessage>(OnRequestNetworkResource);
        _netManager.RegisterNetMessage<NetTextureResourceChunkMessage>();
        _netManager.RegisterNetMessage<NetTexturesManifestMessage>();
        _netManager.RegisterNetMessage<NetTextureTransferRejectedMessage>();

        _netManager.RegisterNetMessage<PdaPhotoCaptureMessage>(
            msg => OnPhotoCaptureMessage?.Invoke(msg),
            accept: NetMessageAccept.Server);

        _transferManager.RegisterTransferMessage(TransferKeyNetTextures);
        _playerManager.PlayerStatusChanged += OnPlayerStatusChanged;

        _ = EnsureStaticManifestTask();
    }

    /// <summary>
    /// Очищает привязанные к раунду динамические ресурсы при рестарте раунда.
    /// Статические бандлы и манифест хешей сохраняются на весь аптайм сервера.
    /// </summary>
    public void ClearRoundCaches()
    {
        HashSet<ResPath>? clearedDynamicPaths = null;
        lock (_dynamicResourcesLock)
        {
            if (_dynamicResources.Count > 0)
            {
                clearedDynamicPaths = new HashSet<ResPath>(_dynamicResources.Keys);
                _dynamicResources.Clear();
            }
        }

        if (clearedDynamicPaths is { Count: > 0 })
        {
            lock (_transferQueueLock)
            {
                if (_pendingTransferRequests.Count > 0)
                {
                    var retained = new Queue<TransferRequest>(_pendingTransferRequests.Count);
                    while (_pendingTransferRequests.Count > 0)
                    {
                        var request = _pendingTransferRequests.Dequeue();
                        if (clearedDynamicPaths.Contains(request.ResourcePath.ToRelativePath()))
                        {
                            _queuedTransferKeys.Remove((request.Channel, request.ResourcePath));
                            continue;
                        }

                        retained.Enqueue(request);
                    }

                    foreach (var request in retained)
                    {
                        _pendingTransferRequests.Enqueue(request);
                    }
                }
            }
        }

        _sawmill.Info("Cleared dynamic NetTextures round caches due to round restart.");
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus is SessionStatus.Connected or SessionStatus.InGame)
        {
            var channel = args.Session.Channel;
            if (channel != null && channel.IsConnected)
            {
                var shouldSendManifest = false;
                lock (_manifestLock)
                {
                    shouldSendManifest = _manifestSentChannels.Add(channel);
                }

                if (shouldSendManifest)
                    _ = SendStaticManifestAsync(args.Session, channel);
            }

            return;
        }

        if (args.NewStatus != SessionStatus.Disconnected)
            return;

        if (args.Session.Channel != null)
        {
            lock (_manifestLock)
            {
                _manifestSentChannels.Remove(args.Session.Channel);
            }
        }

        var removed = 0;
        lock (_transferQueueLock)
        {
            if (_pendingTransferRequests.Count == 0)
                return;

            var retained = new Queue<TransferRequest>(_pendingTransferRequests.Count);
            while (_pendingTransferRequests.Count > 0)
            {
                var request = _pendingTransferRequests.Dequeue();
                if (ReferenceEquals(request.Session, args.Session))
                {
                    _queuedTransferKeys.Remove((request.Channel, request.ResourcePath));
                    removed++;
                    continue;
                }

                retained.Enqueue(request);
            }

            foreach (var request in retained)
            {
                _pendingTransferRequests.Enqueue(request);
            }
        }

        if (removed > 0)
        {
            _sawmill.Debug(
                $"Dropped {removed} pending NetTextures transfer request(s) for disconnected session {args.Session.Name}.");
        }
    }

    private Task<NetTextureManifestEntry[][]> EnsureStaticManifestTask()
    {
        lock (_manifestLock)
        {
            return _staticManifestTask ??= Task.Run(BuildStaticManifestChunks);
        }
    }

    private NetTextureManifestEntry[][] BuildStaticManifestChunks()
    {
        var sw = Stopwatch.StartNew();
        var entries = new List<NetTextureManifestEntry>();

        foreach (var filePath in _resourceManager.ContentFindFiles(StaticRootPath).OrderBy(p => p.CanonPath, StringComparer.Ordinal))
        {
            if (entries.Count >= NetTextureConstants.MaxManifestTotalEntries)
                break;

            var relativePath = filePath.ToRelativePath();
            var relativeCanon = relativePath.CanonPath;
            if (!relativeCanon.StartsWith("NetTextures/", StringComparison.Ordinal))
                continue;

            if (Encoding.UTF8.GetByteCount(relativeCanon) > NetTextureConstants.MaxTransferPathLength)
                continue;

            if (!_resourceManager.TryContentFileRead(filePath, out var stream))
                continue;

            using (stream)
            {
                if (stream.Length < 0 || stream.Length > NetTextureConstants.MaxTransferFileSize)
                    continue;

                var length = (int) stream.Length;
                var hash = NetTextureHash.ComputeBytes(stream);
                entries.Add(new NetTextureManifestEntry(relativeCanon, length, hash));
            }
        }

        sw.Stop();
        _sawmill.Info($"[NetTextures] Built static hash manifest for {entries.Count} file(s) in {sw.ElapsedMilliseconds}ms.");

        if (entries.Count == 0)
            return [[]];

        var chunkCount = (entries.Count + NetTextureConstants.MaxManifestChunkEntries - 1) / NetTextureConstants.MaxManifestChunkEntries;
        var chunks = new NetTextureManifestEntry[chunkCount][];
        for (var i = 0; i < chunkCount; i++)
        {
            var offset = i * NetTextureConstants.MaxManifestChunkEntries;
            var count = Math.Min(NetTextureConstants.MaxManifestChunkEntries, entries.Count - offset);
            chunks[i] = entries.GetRange(offset, count).ToArray();
        }

        return chunks;
    }

    private async Task SendStaticManifestAsync(ICommonSession session, INetChannel channel)
    {
        NetTextureManifestEntry[][] chunks;
        try
        {
            chunks = await EnsureStaticManifestTask().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _sawmill.Error($"Failed to build static NetTextures manifest: {ex}");
            chunks = [[]];
        }

        for (var i = 0; i < chunks.Length; i++)
        {
            if (!IsCurrentConnection(session, channel))
                return;

            var msg = new NetTexturesManifestMessage
            {
                Reset = i == 0,
                IsComplete = i == chunks.Length - 1,
                Entries = chunks[i]
            };

            if (!TrySendMessage(session, channel, msg))
                return;
        }
    }

    /// <summary>
    /// Обрабатывает клиентский запрос ресурса после определения сессии отправителя и проверки пути.
    /// </summary>
    private void OnRequestNetworkResource(RequestNetworkResourceMessage msg)
    {
        if (!_playerManager.TryGetSessionByChannel(msg.MsgChannel, out var session))
            return;

        var resourcePath = msg.ResourcePath;
        var resPath = resourcePath.StartsWith("/", StringComparison.Ordinal)
            ? new ResPath(resourcePath)
            : new ResPath("/") / resourcePath;

        resPath = resPath.Clean();

        if (!ValidateResourcePath(resPath, out var errorMessage))
        {
            _sawmill.Warning($"Rejected resource request from {session.Name}: {errorMessage} (path: {msg.ResourcePath})");
            return;
        }

        if (IsCurrentConnection(session, msg.MsgChannel))
            EnqueueResourceSend(session, msg.MsgChannel, resPath);
    }

    /// <summary>
    /// Проверяет, что путь ресурса безопасен и находится внутри разрешенных директорий.
    /// </summary>
    private bool ValidateResourcePath(ResPath path, out string? errorMessage)
    {
        errorMessage = null;

        if (!path.IsRooted)
        {
            errorMessage = "Path must be rooted";
            return false;
        }

        var pathStr = path.ToString();
        if (pathStr.Contains("../", StringComparison.Ordinal) ||
            pathStr.Contains("..\\", StringComparison.Ordinal) ||
            pathStr.StartsWith("..", StringComparison.Ordinal))
        {
            errorMessage = "Path contains traversal sequences";
            return false;
        }

        if (!pathStr.StartsWith(AllowedPrefix, StringComparison.Ordinal))
        {
            errorMessage = $"Path must start with {AllowedPrefix}";
            return false;
        }

        var relativePath = path.ToRelativePath();
        var relativePathStr = relativePath.ToString();

        if (!relativePathStr.StartsWith("NetTextures/", StringComparison.Ordinal))
        {
            errorMessage = "Path escapes allowed directory after normalization";
            return false;
        }

        return true;
    }

    /// <summary>
    /// Ставит проверенный запрос отправки ресурса в дедуплицированную очередь worker'ов.
    /// </summary>
    private void EnqueueResourceSend(ICommonSession session, INetChannel channel, ResPath resourcePath)
    {
        var shouldStartWorker = false;
        var key = (channel, resourcePath);

        lock (_transferQueueLock)
        {
            if (_queuedTransferKeys.Contains(key) || _activeTransferKeys.Contains(key))
                return;

            _queuedTransferKeys.Add(key);
            _pendingTransferRequests.Enqueue(new TransferRequest(session, channel, resourcePath));

            if (_activeTransferWorkers < MaxConcurrentTransferWorkers)
            {
                _activeTransferWorkers++;
                shouldStartWorker = true;
            }
        }

        if (shouldStartWorker)
            _ = ProcessTransferQueueWorker();
    }

    /// <summary>
    /// Обрабатывает очередь запросов передачи в пуле worker'ов фиксированного размера.
    /// </summary>
    private async Task ProcessTransferQueueWorker()
    {
        var shouldStartWorker = false;

        try
        {
            while (true)
            {
                TransferRequest request;
                (INetChannel Channel, ResPath Path) key;
                lock (_transferQueueLock)
                {
                    if (_pendingTransferRequests.Count == 0)
                        return;

                    request = _pendingTransferRequests.Dequeue();
                    key = (request.Channel, request.ResourcePath);
                    _queuedTransferKeys.Remove(key);
                    _activeTransferKeys.Add(key);
                }

                try
                {
                    await SendResourceAsync(request);
                }
                catch (Exception ex)
                {
                    if (!IsCurrentConnection(request.Session, request.Channel))
                        continue;

                    _sawmill.Error(
                        $"Unhandled exception while sending NetTextures resource {request.ResourcePath} to {request.Session.Name}: {ex}");
                }
                finally
                {
                    lock (_transferQueueLock)
                    {
                        _activeTransferKeys.Remove(key);
                    }
                }
            }
        }
        finally
        {
            lock (_transferQueueLock)
            {
                _activeTransferWorkers--;

                if (_pendingTransferRequests.Count > 0 &&
                    _activeTransferWorkers < MaxConcurrentTransferWorkers)
                {
                    _activeTransferWorkers++;
                    shouldStartWorker = true;
                }
            }

            if (shouldStartWorker)
                _ = ProcessTransferQueueWorker();
        }
    }

    /// <summary>
    /// Отправляет ресурс (файл или директорию) клиенту через High Bandwidth Transfer (WebSocket).
    /// Для крупных ресурсов при ошибке WebSocket UDP-fallback пропускается, чтобы не забить канал Lidgren.
    /// </summary>
    private async Task SendResourceAsync(TransferRequest request)
    {
        var session = request.Session;
        var channel = request.Channel;
        var resourcePath = request.ResourcePath;

        if (!IsCurrentConnection(session, channel))
            return;

        var startTime = DateTime.UtcNow;
        _sawmill.Debug($"[NetTextures] Starting transfer of {resourcePath} to {session.Name}");

        IReadOnlyList<TransferResourceEntry> filesToSend;
        try
        {
            filesToSend = await CollectFilesToSendAsync(resourcePath);
        }
        catch (Exception ex)
        {
            if (!IsCurrentConnection(session, channel))
                return;

            _sawmill.Warning($"Failed to collect NetTextures resource {resourcePath} for {session.Name}: {ex.Message}");
            TrySendMessage(session, channel, new NetTextureTransferRejectedMessage
            {
                ResourcePath = resourcePath.ToString(),
                Retryable = true
            });
            return;
        }

        if (!IsCurrentConnection(session, channel))
            return;

        if (filesToSend.Count == 0)
        {
            _sawmill.Warning($"Resource not found: {resourcePath}");
            TrySendMessage(session, channel, new NetTextureTransferRejectedMessage
            {
                ResourcePath = resourcePath.ToString(),
                Retryable = false
            });
            return;
        }

        long totalSize = 0;
        foreach (var file in filesToSend)
        {
            totalSize += file.Length;
        }

        try
        {
            var transferStartTime = DateTime.UtcNow;
            await using var transferStream = _transferManager.StartTransfer(channel,
                new TransferStartInfo
                {
                    MessageKey = TransferKeyNetTextures
                });

            await Task.Run(() => WriteFileStream(transferStream, filesToSend, session, channel));

            if (!IsCurrentConnection(session, channel))
                return;

            var totalTime = (DateTime.UtcNow - startTime).TotalMilliseconds;
            var transferTime = (DateTime.UtcNow - transferStartTime).TotalMilliseconds;

            _sawmill.Info($"[NetTextures] Sent {filesToSend.Count} files ({ByteHelpers.FormatBytes(totalSize)}) via High Bandwidth Transfer to {session.Name} in {transferTime:F0}ms (total: {totalTime:F0}ms)");
        }
        catch (Exception ex)
        {
            if (!IsCurrentConnection(session, channel))
                return;

            if (totalSize > NetTextureConstants.MaxFallbackResourceBytes)
            {
                _sawmill.Warning(
                    $"Failed to send large NetTextures resource {resourcePath} ({ByteHelpers.FormatBytes(totalSize)}) via High Bandwidth Transfer to {session.Name}; skipping UDP fallback: {ex.Message}");
                TrySendMessage(session, channel, new NetTextureTransferRejectedMessage
                {
                    ResourcePath = resourcePath.ToString(),
                    Retryable = true
                });
                return;
            }

            _sawmill.Warning($"Failed to send resource via High Bandwidth Transfer to {session.Name}: {ex.Message}");
            var diagnostics = new List<(LogLevel Level, string Message)>();
            await Task.Run(() => SendResourceFallback(session, channel, filesToSend, diagnostics));

            if (!IsCurrentConnection(session, channel))
                return;

            foreach (var (level, message) in diagnostics)
            {
                _sawmill.Log(level, message);
            }
        }
    }

    private async Task<IReadOnlyList<TransferResourceEntry>> CollectFilesToSendAsync(ResPath resourcePath)
    {
        var relativeUploadPath = resourcePath.ToRelativePath();

        lock (_dynamicResourcesLock)
        {
            if (_dynamicResources.TryGetValue(relativeUploadPath, out var dynamicData))
                return new[] { TransferResourceEntry.FromMemory(relativeUploadPath, dynamicData) };
        }

        var bundle = await GetOrCreateStaticBundleAsync(resourcePath);
        return bundle?.Files ?? [];
    }

    private async Task<StaticTransferBundle?> GetOrCreateStaticBundleAsync(ResPath resourcePath)
    {
        Task<StaticTransferBundle?> bundleTask;
        List<(LogLevel Level, string Message)>? diagnostics = null;

        lock (_staticBundleLock)
        {
            if (_staticBundles.TryGetValue(resourcePath, out var cached))
                return cached;

            if (!_staticBundleTasks.TryGetValue(resourcePath, out bundleTask!))
            {
                var buildDiagnostics = new List<(LogLevel Level, string Message)>();
                diagnostics = buildDiagnostics;
                bundleTask = Task.Run(() => BuildStaticTransferBundle(resourcePath, buildDiagnostics));
                _staticBundleTasks[resourcePath] = bundleTask;
            }
        }

        try
        {
            var bundle = await bundleTask;
            if (bundle != null)
            {
                lock (_staticBundleLock)
                {
                    _staticBundles.TryAdd(resourcePath, bundle);
                }
            }

            return bundle;
        }
        finally
        {
            lock (_staticBundleLock)
            {
                if (_staticBundleTasks.TryGetValue(resourcePath, out var existingTask) && existingTask == bundleTask)
                    _staticBundleTasks.Remove(resourcePath);
            }

            if (diagnostics != null)
            {
                foreach (var (level, message) in diagnostics)
                {
                    _sawmill.Log(level, message);
                }
            }
        }
    }

    private StaticTransferBundle? BuildStaticTransferBundle(
        ResPath resourcePath,
        List<(LogLevel Level, string Message)> diagnostics)
    {
        var filesToSend = new List<TransferResourceEntry>();
        var relativeUploadPath = resourcePath.ToRelativePath();
        var files = _resourceManager.ContentFindFiles(resourcePath).ToList();

        if (files.Count == 0)
        {
            if (!_resourceManager.ContentFileExists(resourcePath))
                return null;

            return TryAddContentFile(resourcePath, relativeUploadPath, filesToSend, diagnostics)
                ? new StaticTransferBundle(filesToSend.ToArray())
                : null;
        }

        foreach (var filePath in files)
        {
            if (!filePath.TryRelativeTo(resourcePath, out var relativePath))
                continue;

            TryAddContentFile(filePath, relativeUploadPath / relativePath.Value, filesToSend, diagnostics);
        }

        if (filesToSend.Count == 0)
            return null;

        diagnostics.Add((LogLevel.Debug, $"Collected resource directory {resourcePath} ({filesToSend.Count} files)"));
        return new StaticTransferBundle(filesToSend.ToArray());
    }

    private bool TryAddContentFile(
        ResPath filePath,
        ResPath relativePath,
        List<TransferResourceEntry> filesToSend,
        List<(LogLevel Level, string Message)> diagnostics)
    {
        var relativePathLength = Encoding.UTF8.GetByteCount(relativePath.CanonPath);
        if ((uint) relativePathLength > NetTextureConstants.MaxTransferPathLength)
        {
            diagnostics.Add((LogLevel.Warning,
                $"Skipping NetTexture file with a relative path longer than the supported transfer limit: {relativePath} ({relativePathLength} > {NetTextureConstants.MaxTransferPathLength})"));
            return false;
        }

        if (!_resourceManager.TryContentFileRead(filePath, out var stream))
        {
            diagnostics.Add((LogLevel.Warning, $"Failed to read file: {filePath}"));
            return false;
        }

        using (stream)
        {
            if (stream.Length < 0 || stream.Length > NetTextureConstants.MaxTransferFileSize)
            {
                diagnostics.Add((LogLevel.Warning,
                    $"Skipping NetTexture file larger than the supported transfer size: {filePath} ({stream.Length} > {NetTextureConstants.MaxTransferFileSize})"));
                return false;
            }

            filesToSend.Add(TransferResourceEntry.FromContent(relativePath, filePath, (int) stream.Length));
        }

        return true;
    }

    private void SendResourceFallback(
        ICommonSession session,
        INetChannel channel,
        IReadOnlyList<TransferResourceEntry> files,
        List<(LogLevel Level, string Message)> diagnostics)
    {
        var chunkCount = 0;

        foreach (var file in files)
        {
            if (file.DynamicData != null)
            {
                foreach (var message in CreateFallbackChunks(file.RelativePath, file.DynamicData))
                {
                    if (!TrySendMessage(session, channel, message))
                        return;

                    chunkCount++;
                }

                continue;
            }

            if (!TrySendContentFileFallback(session, channel, file, diagnostics, out var sentChunks))
                return;

            chunkCount += sentChunks;
        }

        diagnostics.Add((LogLevel.Debug, $"Sent {files.Count} files via fallback ({chunkCount} chunk messages) to {session.Name}"));
    }

    private bool TrySendContentFileFallback(
        ICommonSession session,
        INetChannel channel,
        TransferResourceEntry file,
        List<(LogLevel Level, string Message)> diagnostics,
        out int chunkCount)
    {
        chunkCount = 0;

        if (file.ContentPath == null)
            return true;

        if (!_resourceManager.TryContentFileRead(file.ContentPath.Value, out var stream))
        {
            diagnostics.Add((LogLevel.Warning, $"Failed to read fallback NetTexture file: {file.ContentPath.Value}"));
            return true;
        }

        using (stream)
        {
            var totalChunks = Math.Max(1, (file.Length + NetTextureConstants.MaxChunkSize - 1) / NetTextureConstants.MaxChunkSize);

            for (var chunkIndex = 0; chunkIndex < totalChunks; chunkIndex++)
            {
                var offset = chunkIndex * NetTextureConstants.MaxChunkSize;
                var chunkLength = Math.Min(NetTextureConstants.MaxChunkSize, file.Length - offset);
                var chunkData = new byte[chunkLength];
                ReadExactly(stream, chunkData, chunkLength);

                if (!TrySendMessage(session, channel, new NetTextureResourceChunkMessage
                {
                    RelativePath = file.RelativePath.ToString(),
                    ChunkIndex = chunkIndex,
                    TotalChunks = totalChunks,
                    ChunkOffset = offset,
                    TotalLength = file.Length,
                    Data = chunkData
                }))
                {
                    return false;
                }

                chunkCount++;
            }

            return true;
        }
    }

    internal static bool IsCurrentConnection(ICommonSession session, INetChannel channel)
    {
        return ReferenceEquals(session.Channel, channel) &&
               (session.Status is SessionStatus.Connected or SessionStatus.InGame) &&
               channel.IsConnected;
    }

    private static bool TrySendMessage(ICommonSession session, INetChannel channel, NetMessage message)
    {
        if (!IsCurrentConnection(session, channel))
            return false;

        try
        {
            channel.SendMessage(message);
            return true;
        }
        catch (InvalidOperationException) when (!IsCurrentConnection(session, channel))
        {
            return false;
        }
    }

    /// <summary>
    /// Делит один загруженный файл на упорядоченные chunk messages для fallback transport path.
    /// </summary>
    internal static IEnumerable<NetTextureResourceChunkMessage> CreateFallbackChunks(
        ResPath relativePath,
        byte[] data,
        int chunkSize = NetTextureConstants.MaxChunkSize)
    {
        if (chunkSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(chunkSize));

        var totalChunks = Math.Max(1, (data.Length + chunkSize - 1) / chunkSize);

        for (var chunkIndex = 0; chunkIndex < totalChunks; chunkIndex++)
        {
            var offset = chunkIndex * chunkSize;
            var chunkLength = Math.Min(chunkSize, data.Length - offset);
            var chunkData = new byte[chunkLength];
            Buffer.BlockCopy(data, offset, chunkData, 0, chunkLength);

            yield return new NetTextureResourceChunkMessage
            {
                RelativePath = relativePath.ToString(),
                ChunkIndex = chunkIndex,
                TotalChunks = totalChunks,
                ChunkOffset = offset,
                TotalLength = data.Length,
                Data = chunkData
            };
        }
    }

    /// <summary>
    /// Записывает файлы в stream передачи с плавным шейпингом скорости на одного worker'а,
    /// чтобы крупные файлы лобби не забивали сокетные буферы клиента.
    /// </summary>
    private async Task WriteFileStream(
        Stream stream,
        IReadOnlyList<TransferResourceEntry> files,
        ICommonSession session,
        INetChannel channel)
    {
        var continueByte = new byte[1];
        var buffer = ArrayPool<byte>.Shared.Rent(NetTextureConstants.MaxChunkSize);
        var headerBuffer = Array.Empty<byte>();
        var pacer = new TransferPacer();

        try
        {
            var first = true;

            foreach (var file in files)
            {
                if (!IsCurrentConnection(session, channel))
                    return;

                if (!first)
                {
                    continueByte[0] = 1;
                    await stream.WriteAsync(continueByte).ConfigureAwait(false);
                }

                first = false;

                var pathBytes = file.PathBytes;
                var requiredHeaderLength = 8 + pathBytes.Length;
                if (headerBuffer.Length < requiredHeaderLength)
                {
                    if (headerBuffer.Length != 0)
                        ArrayPool<byte>.Shared.Return(headerBuffer);

                    headerBuffer = ArrayPool<byte>.Shared.Rent(requiredHeaderLength);
                }

                BinaryPrimitives.WriteUInt32LittleEndian(headerBuffer.AsSpan(0, 4), (uint) pathBytes.Length);
                BinaryPrimitives.WriteUInt32LittleEndian(headerBuffer.AsSpan(4, 4), (uint) file.Length);
                Array.Copy(pathBytes, 0, headerBuffer, 8, pathBytes.Length);
                await stream.WriteAsync(headerBuffer.AsMemory(0, requiredHeaderLength)).ConfigureAwait(false);
                await WriteTransferData(stream, file, buffer, session, channel, pacer).ConfigureAwait(false);
            }

            if (!IsCurrentConnection(session, channel))
                return;

            continueByte[0] = 0;
            await stream.WriteAsync(continueByte).ConfigureAwait(false);
        }
        finally
        {
            if (headerBuffer.Length != 0)
                ArrayPool<byte>.Shared.Return(headerBuffer);

            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private async Task WriteTransferData(
        Stream stream,
        TransferResourceEntry file,
        byte[] buffer,
        ICommonSession session,
        INetChannel channel,
        TransferPacer pacer)
    {
        if (file.DynamicData != null)
        {
            var offset = 0;
            while (offset < file.DynamicData.Length)
            {
                if (!IsCurrentConnection(session, channel))
                    return;

                var sliceLength = Math.Min(NetTextureConstants.MaxChunkSize, file.DynamicData.Length - offset);
                await stream.WriteAsync(file.DynamicData.AsMemory(offset, sliceLength)).ConfigureAwait(false);
                offset += sliceLength;
                await pacer.PaceAsync(sliceLength).ConfigureAwait(false);
            }

            return;
        }

        if (file.ContentPath == null)
            throw new InvalidOperationException($"NetTextures transfer file {file.RelativePath} has no content source");

        using var contentStream = _resourceManager.ContentFileRead(file.ContentPath.Value);
        while (true)
        {
            if (!IsCurrentConnection(session, channel))
                return;

            var read = await contentStream.ReadAsync(buffer.AsMemory(0, buffer.Length)).ConfigureAwait(false);
            if (read == 0)
                break;

            await stream.WriteAsync(buffer.AsMemory(0, read)).ConfigureAwait(false);
            await pacer.PaceAsync(read).ConfigureAwait(false);
        }
    }

    private static void ReadExactly(Stream stream, byte[] buffer, int count)
    {
        var offset = 0;
        while (offset < count)
        {
            var read = stream.Read(buffer, offset, count - offset);
            if (read == 0)
                throw new InvalidDataException("Unexpected end of NetTextures content stream");

            offset += read;
        }
    }

    /// <summary>
    /// Регистрирует динамическую in-memory сетевую текстуру, которой нет на диске.
    /// </summary>
    public void RegisterDynamicResource(string resourcePath, byte[] data)
    {
        var path = resourcePath.StartsWith("/", StringComparison.Ordinal)
            ? new ResPath(resourcePath)
            : new ResPath("/") / resourcePath;

        path = path.Clean();

        if (!ValidateResourcePath(path, out var error))
        {
            _sawmill.Warning($"Failed to register dynamic NetTexture {resourcePath}: {error}");
            return;
        }

        var relativeUploadPath = path.ToRelativePath();
        lock (_dynamicResourcesLock)
        {
            _dynamicResources[relativeUploadPath] = data;
        }

        _sawmill.Debug($"Registered dynamic NetTexture resource: {relativeUploadPath}");
    }

    /// <summary>
    /// Удаляет регистрацию динамической in-memory сетевой текстуры.
    /// </summary>
    public void UnregisterDynamicResource(string resourcePath)
    {
        var path = resourcePath.StartsWith('/')
            ? new ResPath(resourcePath)
            : new ResPath("/") / resourcePath;

        path = path.Clean();
        var relativeUploadPath = path.ToRelativePath();

        lock (_dynamicResourcesLock)
        {
            if (_dynamicResources.Remove(relativeUploadPath))
            {
                _sawmill.Debug($"Unregistered dynamic NetTexture resource: {relativeUploadPath}");
            }
        }
    }

    private sealed class TransferPacer
    {
        private readonly Stopwatch _stopwatch = Stopwatch.StartNew();
        private long _bytesSent;

        public async ValueTask PaceAsync(int chunkBytes)
        {
            _bytesSent += chunkBytes;
            if (_bytesSent <= TransferPacingBurstBytes)
                return;

            var throttledBytes = _bytesSent - TransferPacingBurstBytes;
            var expectedMs = throttledBytes * 1000.0 / TransferPacingBytesPerSecond;
            var delayMs = expectedMs - _stopwatch.Elapsed.TotalMilliseconds;
            if (delayMs >= 12.0)
                await Task.Delay((int) delayMs).ConfigureAwait(false);
        }
    }

    private sealed class TransferRequest(ICommonSession session, INetChannel channel, ResPath resourcePath)
    {
        public ICommonSession Session { get; } = session;
        public INetChannel Channel { get; } = channel;
        public ResPath ResourcePath { get; } = resourcePath;
    }

    private sealed class StaticTransferBundle(TransferResourceEntry[] files)
    {
        public TransferResourceEntry[] Files { get; } = files;
    }

    private sealed class TransferResourceEntry(ResPath relativePath, int length, ResPath? contentPath, byte[]? dynamicData, byte[] pathBytes)
    {
        public ResPath RelativePath { get; } = relativePath;
        public int Length { get; } = length;
        public ResPath? ContentPath { get; } = contentPath;
        public byte[]? DynamicData { get; } = dynamicData;
        public byte[] PathBytes { get; } = pathBytes;

        public static TransferResourceEntry FromContent(ResPath relativePath, ResPath contentPath, int length)
        {
            return new TransferResourceEntry(relativePath, length, contentPath, null, Encoding.UTF8.GetBytes(relativePath.CanonPath));
        }

        public static TransferResourceEntry FromMemory(ResPath relativePath, byte[] data)
        {
            return new TransferResourceEntry(relativePath, data.Length, null, data, Encoding.UTF8.GetBytes(relativePath.CanonPath));
        }
    }
}
