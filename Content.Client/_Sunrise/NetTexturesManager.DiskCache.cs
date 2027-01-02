using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Content.Client.Gameplay;
using Content.Client.Lobby;
using Content.Shared._Sunrise.NetTextures;
using Robust.Client.State;
using Robust.Shared.ContentPack;
using Robust.Shared.Network;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise;

public sealed partial class NetTexturesManager
{
    /*
     * Дисковый LRU-кэш статических ресурсов в UserData, обработка манифеста хешей,
     * выгрузка ресурсов лобби при входе в раунд и джиттер запросов после рестарта раунда.
     */
    private static readonly ResPath DiskCacheDir = new("/NetTexturesCache");
    private static readonly ResPath DiskCacheBlobsDir = new("/NetTexturesCache/blobs");
    private static readonly ResPath DiskCacheIndexPath = new("/NetTexturesCache/index.tsv");
    private static readonly ResPath DiskCacheIndexTempPath = new("/NetTexturesCache/index.tsv.tmp");

    private const long MaxDiskCacheBytes = 512L * 1024 * 1024;
    private const int MaxSingleDiskCacheFileBytes = (int) NetTextureConstants.MaxTransferFileSize;
    private const double ManifestWaitGraceSeconds = 2.0;
    private const int MaxTransferRetryCount = 2;
    private const double TransferRetryBaseDelaySeconds = 4.0;
    private const double PostRoundRestartJitterMinSeconds = 0.5;
    private const double PostRoundRestartJitterMaxSeconds = 3.0;
    private const double PostRoundRestartJitterWindowSeconds = 8.0;

    private readonly object _manifestLock = new();
    private readonly Dictionary<ResPath, ManifestFileEntry> _serverManifest = new();
    private readonly Dictionary<ResPath, List<ResPath>> _serverDirectoryFiles = new();
    private bool _serverManifestComplete;

    private readonly object _diskCacheLock = new();
    private readonly Dictionary<string, DiskCacheEntry> _diskCacheEntries = new(StringComparer.Ordinal);
    private long _diskCacheTotalBytes;
    private bool _diskCacheInitialized;
    private bool _diskCacheAvailable = true;
    private int _diskTempSequence;
    private int _diskAccessTouchesSinceFlush;

    private readonly Dictionary<string, TimeSpan> _scheduledRequestTimes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _transferRetryCounts = new(StringComparer.Ordinal);
    private TimeSpan _connectedSinceRealTime;
    private TimeSpan _postRoundRestartJitterUntil;
    private bool _isInGameplayRound;

    #region State & Lifecycle Hooks
    private void InitializeDiskCacheAndLifecycle()
    {
        _netManager.RegisterNetMessage<NetTexturesManifestMessage>(OnNetTexturesManifest, accept: NetMessageAccept.Client);
        _netManager.RegisterNetMessage<NetTextureTransferRejectedMessage>(OnNetTextureTransferRejected, accept: NetMessageAccept.Client);
        _stateManager.OnStateChanged += OnClientStateChanged;

        _ = Task.Run(EnsureDiskCacheInitialized);
    }

    private void OnClientStateChanged(StateChangedEventArgs args)
    {
        if (args.NewState is GameplayStateBase)
        {
            _isInGameplayRound = true;
            if (args.OldState is LobbyState)
                EvictLobbyResources();

            return;
        }

        if (args.NewState is LobbyState)
        {
            var returningFromRound = _isInGameplayRound || args.OldState is GameplayStateBase;
            _isInGameplayRound = false;

            if (returningFromRound)
            {
                _postRoundRestartJitterUntil =
                    _gameTiming.RealTime + TimeSpan.FromSeconds(PostRoundRestartJitterWindowSeconds);
            }
        }
    }

    /// <summary>
    /// Выгружает текстуры и сырые буферы лобби из RAM и VRAM при переходе игрока в раунд.
    /// На следующем лобби файлы поднимаются с локального диска без сетевых запросов.
    /// </summary>
    public void EvictLobbyResources()
    {
        var evictedCount = 0;

        foreach (var key in _loadedTextures.Keys.ToList())
        {
            if (!IsLobbyResourceKey(key))
                continue;

            if (_loadedTextures.Remove(key, out var entry))
            {
                entry.EnqueueDisposals(_deferredDisposals);
                evictedCount++;
            }
        }

        foreach (var key in _loadedRsis.Keys.ToList())
        {
            if (!IsLobbyResourceKey(key))
                continue;

            if (_loadedRsis.Remove(key, out var entry))
            {
                entry.EnqueueDisposals(_deferredDisposals);
                evictedCount++;
            }
        }

        foreach (var key in _pendingResources.Keys.ToList())
        {
            if (IsLobbyResourceKey(key))
                _pendingResources.Remove(key);
        }

        foreach (var key in _requestedResources.ToList())
        {
            if (IsLobbyResourceKey(key))
                _requestedResources.Remove(key);
        }

        foreach (var key in _preparingResources.ToList())
        {
            if (IsLobbyResourceKey(key))
                _preparingResources.Remove(key);
        }

        foreach (var key in _failedResources.ToList())
        {
            if (IsLobbyResourceKey(key))
                _failedResources.Remove(key);
        }

        foreach (var key in _scheduledRequestTimes.Keys.ToList())
        {
            if (IsLobbyResourceKey(key))
                _scheduledRequestTimes.Remove(key);
        }

        foreach (var key in _transferRetryCounts.Keys.ToList())
        {
            if (IsLobbyResourceKey(key))
                _transferRetryCounts.Remove(key);
        }

        if (_prepareRequests.Count > 0)
        {
            var retained = new Queue<PreparationRequest>(_prepareRequests.Count);
            while (_prepareRequests.Count > 0)
            {
                var req = _prepareRequests.Dequeue();
                if (!IsLobbyResourceKey(req.ResourceKey))
                    retained.Enqueue(req);
            }

            foreach (var req in retained)
            {
                _prepareRequests.Enqueue(req);
            }
        }

        if (_preparedUploads.Count > 0)
        {
            var retainedUploads = new Queue<PreparedUploadJob>(_preparedUploads.Count);
            while (_preparedUploads.Count > 0)
            {
                var upload = _preparedUploads.Dequeue();
                if (IsLobbyResourceKey(upload.ResourceKey))
                    upload.EnqueueDisposals(_deferredDisposals);
                else
                    retainedUploads.Enqueue(upload);
            }

            foreach (var upload in retainedUploads)
            {
                _preparedUploads.Enqueue(upload);
            }
        }

        foreach (var rsiKey in _rsiCompleteness.Keys.ToList())
        {
            if (IsLobbyRelativePath(rsiKey))
                _rsiCompleteness.Remove(rsiKey);
        }

        RemoveInMemoryFilesWhere(IsLobbyRelativePath);

        if (evictedCount > 0)
            _sawmill.Debug($"Evicted {evictedCount} loaded lobby NetTexture resource(s) on entering round.");
    }

    internal static bool IsLobbyResourceKey(string resourceKey)
    {
        return resourceKey.Contains("/Lobby/", StringComparison.Ordinal);
    }

    private static bool IsLobbyRelativePath(ResPath relativePath)
    {
        var canon = relativePath.CanonPath;
        return canon.StartsWith("NetTextures/Lobby/", StringComparison.Ordinal) ||
               canon.Contains("/Lobby/", StringComparison.Ordinal);
    }

    private void RemoveInMemoryResourceFiles(ResPath resourcePath)
    {
        var relative = resourcePath.Clean().ToRelativePath();
        if (!IsRsiPath(resourcePath))
        {
            _netTexturesContentRoot.RemoveFile(relative);
            return;
        }

        var prefix = relative.CanonPath.TrimEnd('/') + "/";
        RemoveInMemoryFilesWhere(path => path.CanonPath.StartsWith(prefix, StringComparison.Ordinal));
        _rsiCompleteness.Remove(relative);
    }

    private void RemoveInMemoryFilesWhere(Func<ResPath, bool> predicate)
    {
        var toRemove = new List<ResPath>();
        foreach (var path in _netTexturesContentRoot.FindFiles(new ResPath("/NetTextures")))
        {
            var rel = path.Clean().ToRelativePath();
            if (predicate(rel))
                toRemove.Add(rel);
        }

        foreach (var rel in toRemove)
        {
            _netTexturesContentRoot.RemoveFile(rel);
        }
    }
    #endregion

    #region Server Manifest & Scheduling
    private void ResetManifestAndSchedulesOnDisconnect()
    {
        lock (_manifestLock)
        {
            _serverManifest.Clear();
            _serverDirectoryFiles.Clear();
            _serverManifestComplete = false;
        }

        _scheduledRequestTimes.Clear();
        _transferRetryCounts.Clear();
        _postRoundRestartJitterUntil = TimeSpan.Zero;
        _isInGameplayRound = false;
        FlushDiskCacheIndexIfDirty();
    }

    private void OnNetTexturesManifest(NetTexturesManifestMessage message)
    {
        lock (_manifestLock)
        {
            if (message.Reset)
            {
                _serverManifest.Clear();
                _serverDirectoryFiles.Clear();
                _serverManifestComplete = false;
            }

            foreach (var entry in message.Entries)
            {
                if (_serverManifest.Count >= NetTextureConstants.MaxManifestTotalEntries)
                    break;

                if (string.IsNullOrWhiteSpace(entry.RelativePath) ||
                    entry.Hash is not { Length: NetTextureConstants.HashByteLength } ||
                    entry.Length < 0)
                {
                    continue;
                }

                var relPath = new ResPath(entry.RelativePath).Clean().ToRelativePath();
                if (!relPath.CanonPath.StartsWith("NetTextures/", StringComparison.Ordinal))
                    continue;

                var isNewPath = !_serverManifest.ContainsKey(relPath);
                var hashHex = Convert.ToHexString(entry.Hash);
                _serverManifest[relPath] = new ManifestFileEntry(hashHex, entry.Length);

                if (!isNewPath)
                    continue;

                var dir = relPath.Directory.ToRelativePath();
                while (!string.IsNullOrEmpty(dir.CanonPath) &&
                       dir.CanonPath != "." &&
                       dir.CanonPath.StartsWith("NetTextures/", StringComparison.Ordinal))
                {
                    if (!_serverDirectoryFiles.TryGetValue(dir, out var list))
                    {
                        list = new List<ResPath>();
                        _serverDirectoryFiles[dir] = list;
                    }

                    list.Add(relPath);
                    var parent = dir.Directory.ToRelativePath();
                    if (parent == dir)
                        break;

                    dir = parent;
                }
            }

            if (message.IsComplete)
                _serverManifestComplete = true;
        }

        if (message.IsComplete && _pendingResources.Count > 0)
            UpdatePendingResources();
    }

    private void OnNetTextureTransferRejected(NetTextureTransferRejectedMessage message)
    {
        if (string.IsNullOrWhiteSpace(message.ResourcePath))
            return;

        var resourceKey = ToResPath(message.ResourcePath).ToString();
        _requestedResources.Remove(resourceKey);

        if (!message.Retryable)
        {
            _scheduledRequestTimes.Remove(resourceKey);
            _transferRetryCounts.Remove(resourceKey);
            MarkResourceFailed(resourceKey, "Resource rejected or not found on server");
            return;
        }

        var retryCount = _transferRetryCounts.GetValueOrDefault(resourceKey) + 1;
        if (retryCount > MaxTransferRetryCount)
        {
            _scheduledRequestTimes.Remove(resourceKey);
            _transferRetryCounts.Remove(resourceKey);
            MarkResourceFailed(resourceKey, $"Transfer rejected after {MaxTransferRetryCount} retries");
            return;
        }

        _transferRetryCounts[resourceKey] = retryCount;
        var backoffSeconds = TransferRetryBaseDelaySeconds * retryCount + _random.NextDouble(0.25, 1.25);
        _scheduledRequestTimes[resourceKey] = _gameTiming.RealTime + TimeSpan.FromSeconds(backoffSeconds);
        _sawmill.Debug($"Scheduled retry #{retryCount} for NetTexture {resourceKey} in {backoffSeconds:F1}s.");
    }

    private bool ShouldDeferNetworkRequest(string resourceKey)
    {
        if (!_netManager.IsConnected)
            return false;

        var now = _gameTiming.RealTime;

        bool manifestComplete;
        lock (_manifestLock)
        {
            manifestComplete = _serverManifestComplete;
        }

        if (!manifestComplete && (now - _connectedSinceRealTime).TotalSeconds < ManifestWaitGraceSeconds)
            return true;

        if (_scheduledRequestTimes.TryGetValue(resourceKey, out var scheduledAt))
        {
            if (now < scheduledAt)
                return true;

            _scheduledRequestTimes.Remove(resourceKey);
            return false;
        }

        if (now < _postRoundRestartJitterUntil && IsLobbyResourceKey(resourceKey))
        {
            var jitter = _random.NextDouble(PostRoundRestartJitterMinSeconds, PostRoundRestartJitterMaxSeconds);
            _scheduledRequestTimes[resourceKey] = now + TimeSpan.FromSeconds(jitter);
            return true;
        }

        return false;
    }

    private bool TryGetManifestEntry(ResPath relativePath, out ManifestFileEntry entry)
    {
        var normalized = relativePath.Clean().ToRelativePath();
        lock (_manifestLock)
        {
            return _serverManifest.TryGetValue(normalized, out entry);
        }
    }

    private bool IsResourceCompleteInDiskCache(ResPath resourcePath)
    {
        var relativePath = resourcePath.Clean().ToRelativePath();

        if (!IsRsiPath(resourcePath))
        {
            return TryGetManifestEntry(relativePath, out var entry) &&
                   HasDiskCachedBlob(entry.HashHex, entry.Length);
        }

        List<ResPath>? filesSnapshot = null;
        lock (_manifestLock)
        {
            if (_serverDirectoryFiles.TryGetValue(relativePath, out var dirFiles) && dirFiles.Count > 0)
                filesSnapshot = new List<ResPath>(dirFiles);
        }

        if (filesSnapshot == null || filesSnapshot.Count == 0)
            return false;

        var hasMeta = false;
        foreach (var fileRelPath in filesSnapshot)
        {
            if (fileRelPath.Filename.Equals("meta.json", StringComparison.Ordinal))
                hasMeta = true;

            if (!TryGetManifestEntry(fileRelPath, out var fileEntry) ||
                !HasDiskCachedBlob(fileEntry.HashHex, fileEntry.Length))
            {
                return false;
            }
        }

        return hasMeta;
    }
    #endregion

    #region UserData Disk Cache Operations
    private void EnsureDiskCacheInitialized()
    {
        lock (_diskCacheLock)
        {
            if (_diskCacheInitialized)
                return;

            _diskCacheInitialized = true;

            try
            {
                var userData = _resourceManager.UserData;
                userData.CreateDir(DiskCacheDir);
                userData.CreateDir(DiskCacheBlobsDir);

                var existingBlobs = new HashSet<string>(StringComparer.Ordinal);
                foreach (var entryName in userData.DirectoryEntries(DiskCacheBlobsDir))
                {
                    if (entryName.Contains(".tmp.", StringComparison.Ordinal))
                    {
                        userData.Delete(DiskCacheBlobsDir / entryName);
                        continue;
                    }

                    if (!entryName.EndsWith(".bin", StringComparison.Ordinal))
                        continue;

                    var hashPart = entryName[..^4];
                    if (NetTextureHash.IsValidHex(hashPart))
                        existingBlobs.Add(hashPart);
                    else
                        userData.Delete(DiskCacheBlobsDir / entryName);
                }

                _diskCacheEntries.Clear();
                _diskCacheTotalBytes = 0;

                if (userData.Exists(DiskCacheIndexPath) &&
                    userData.TryReadAllText(DiskCacheIndexPath, out var indexText))
                {
                    using var reader = new StringReader(indexText);
                    while (reader.ReadLine() is { } line)
                    {
                        if (string.IsNullOrWhiteSpace(line))
                            continue;

                        var parts = line.Split('\t');
                        if (parts.Length != 3)
                            continue;

                        var hash = parts[0];
                        if (!NetTextureHash.IsValidHex(hash) || !existingBlobs.Remove(hash))
                            continue;

                        if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var size) ||
                            size <= 0 ||
                            size > MaxSingleDiskCacheFileBytes)
                        {
                            userData.Delete(GetBlobPath(hash));
                            continue;
                        }

                        if (!long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var lastAccess))
                            lastAccess = 0;

                        _diskCacheEntries[hash] = new DiskCacheEntry(size, lastAccess);
                        _diskCacheTotalBytes += size;
                    }
                }

                var needsIndexRewrite = existingBlobs.Count > 0;
                foreach (var orphanHash in existingBlobs)
                {
                    userData.Delete(GetBlobPath(orphanHash));
                }

                if (EvictDiskCacheIfNeededLocked() || needsIndexRewrite)
                    WriteDiskCacheIndexLocked();
            }
            catch (Exception ex)
            {
                _diskCacheAvailable = false;
                _diskCacheEntries.Clear();
                _diskCacheTotalBytes = 0;
                _sawmill.Warning($"NetTextures disk cache is unavailable, falling back to memory only: {ex.Message}");
            }
        }
    }

    private bool HasDiskCachedBlob(string hashHex, int expectedSize)
    {
        if (expectedSize <= 0 || !NetTextureHash.IsValidHex(hashHex))
            return false;

        EnsureDiskCacheInitialized();

        lock (_diskCacheLock)
        {
            if (!_diskCacheAvailable)
                return false;

            return _diskCacheEntries.TryGetValue(hashHex, out var entry) && entry.Size == expectedSize;
        }
    }

    private bool TryOpenDiskCachedFile(ResPath relativePath, [NotNullWhen(true)] out Stream? stream)
    {
        stream = null;
        if (!TryGetManifestEntry(relativePath, out var manifestEntry))
            return false;

        if (!TryReadDiskCachedBlob(manifestEntry.HashHex, manifestEntry.Length, out var bytes))
            return false;

        stream = new MemoryStream(bytes, writable: false);
        return true;
    }

    private bool TryReadDiskCachedBlob(string hashHex, int expectedSize, [NotNullWhen(true)] out byte[]? data)
    {
        data = null;
        if (expectedSize <= 0 || !NetTextureHash.IsValidHex(hashHex))
            return false;

        EnsureDiskCacheInitialized();

        lock (_diskCacheLock)
        {
            if (!_diskCacheAvailable ||
                !_diskCacheEntries.TryGetValue(hashHex, out var entry) ||
                entry.Size != expectedSize)
            {
                return false;
            }
        }

        byte[] readBytes;
        try
        {
            readBytes = _resourceManager.UserData.ReadAllBytes(GetBlobPath(hashHex));
        }
        catch (Exception ex)
        {
            _sawmill.Debug($"Failed to read NetTextures cached blob {hashHex}: {ex.Message}");
            InvalidateDiskCachedBlob(hashHex);
            return false;
        }

        if (readBytes.Length != expectedSize ||
            !string.Equals(NetTextureHash.ComputeHex(readBytes), hashHex, StringComparison.Ordinal))
        {
            _sawmill.Warning($"Detected corrupted NetTextures cached blob {hashHex}, invalidating.");
            InvalidateDiskCachedBlob(hashHex);
            throw new DiskCacheCorruptedException($"Cached NetTexture blob {hashHex} failed integrity check.");
        }

        lock (_diskCacheLock)
        {
            if (_diskCacheEntries.TryGetValue(hashHex, out var existing))
            {
                existing.LastAccessUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                _diskAccessTouchesSinceFlush++;
                if (_diskAccessTouchesSinceFlush >= 16)
                {
                    _diskAccessTouchesSinceFlush = 0;
                    WriteDiskCacheIndexLocked();
                }
            }
        }

        data = readBytes;
        return true;
    }

    private void TryCacheReceivedFileOnDisk(ResPath relativePath, byte[] data)
    {
        if (data.Length <= 0 || data.Length > MaxSingleDiskCacheFileBytes)
            return;

        if (!TryGetManifestEntry(relativePath, out var manifestEntry))
            return;

        if (manifestEntry.Length != data.Length)
            return;

        var computedHex = NetTextureHash.ComputeHex(data);
        if (!string.Equals(computedHex, manifestEntry.HashHex, StringComparison.Ordinal))
            return;

        StoreDiskCachedBlob(manifestEntry.HashHex, data);
    }

    private void StoreDiskCachedBlob(string hashHex, byte[] data)
    {
        if (data.Length <= 0 || data.Length > MaxSingleDiskCacheFileBytes || data.Length > MaxDiskCacheBytes)
            return;

        EnsureDiskCacheInitialized();

        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        int tempId;

        lock (_diskCacheLock)
        {
            if (!_diskCacheAvailable)
                return;

            if (_diskCacheEntries.TryGetValue(hashHex, out var existing) && existing.Size == data.Length)
            {
                existing.LastAccessUnixSeconds = nowUnix;
                _diskAccessTouchesSinceFlush++;
                return;
            }

            tempId = ++_diskTempSequence;
        }

        var userData = _resourceManager.UserData;
        var tempPath = DiskCacheBlobsDir / $"{hashHex}.tmp.{tempId}";
        var blobPath = GetBlobPath(hashHex);

        try
        {
            userData.WriteAllBytes(tempPath, data);

            lock (_diskCacheLock)
            {
                if (!_diskCacheAvailable)
                {
                    userData.Delete(tempPath);
                    return;
                }

                if (_diskCacheEntries.Remove(hashHex, out var replaced))
                    _diskCacheTotalBytes -= replaced.Size;

                if (userData.Exists(blobPath))
                    userData.Delete(blobPath);

                userData.Rename(tempPath, blobPath);
                _diskCacheEntries[hashHex] = new DiskCacheEntry(data.Length, nowUnix);
                _diskCacheTotalBytes += data.Length;
                _diskAccessTouchesSinceFlush = 0;

                EvictDiskCacheIfNeededLocked();
                WriteDiskCacheIndexLocked();
            }
        }
        catch (Exception ex)
        {
            try
            {
                if (userData.Exists(tempPath))
                    userData.Delete(tempPath);
            }
            catch
            {
                // Игнорируем ошибку очистки временного файла.
            }

            _sawmill.Debug($"Failed to persist NetTexture blob {hashHex} to disk cache: {ex.Message}");
        }
    }

    private void InvalidateDiskCachedBlob(string hashHex)
    {
        lock (_diskCacheLock)
        {
            if (_diskCacheEntries.Remove(hashHex, out var removed))
                _diskCacheTotalBytes -= removed.Size;

            try
            {
                _resourceManager.UserData.Delete(GetBlobPath(hashHex));
                WriteDiskCacheIndexLocked();
            }
            catch
            {
                // Игнорируем сбой удаления повреждённого файла.
            }
        }
    }

    private bool EvictDiskCacheIfNeededLocked()
    {
        if (_diskCacheTotalBytes <= MaxDiskCacheBytes || _diskCacheEntries.Count == 0)
            return false;

        var ordered = _diskCacheEntries
            .OrderBy(kv => kv.Value.LastAccessUnixSeconds)
            .Select(kv => kv.Key)
            .ToList();

        var evictedAny = false;
        foreach (var hash in ordered)
        {
            if (_diskCacheTotalBytes <= MaxDiskCacheBytes)
                break;

            if (!_diskCacheEntries.Remove(hash, out var removed))
                continue;

            _diskCacheTotalBytes -= removed.Size;
            evictedAny = true;

            try
            {
                _resourceManager.UserData.Delete(GetBlobPath(hash));
            }
            catch
            {
                // Игнорируем ошибку удаления при вытеснении LRU.
            }
        }

        if (_diskCacheTotalBytes < 0)
            _diskCacheTotalBytes = 0;

        return evictedAny;
    }

    private void FlushDiskCacheIndexIfDirty()
    {
        lock (_diskCacheLock)
        {
            if (!_diskCacheInitialized || !_diskCacheAvailable || _diskAccessTouchesSinceFlush == 0)
                return;

            _diskAccessTouchesSinceFlush = 0;
            WriteDiskCacheIndexLocked();
        }
    }

    private void WriteDiskCacheIndexLocked()
    {
        try
        {
            var userData = _resourceManager.UserData;
            using (var writer = userData.OpenWriteText(DiskCacheIndexTempPath))
            {
                foreach (var (hash, entry) in _diskCacheEntries)
                {
                    writer.Write(hash);
                    writer.Write('\t');
                    writer.Write(entry.Size.ToString(CultureInfo.InvariantCulture));
                    writer.Write('\t');
                    writer.WriteLine(entry.LastAccessUnixSeconds.ToString(CultureInfo.InvariantCulture));
                }
            }

            if (userData.Exists(DiskCacheIndexPath))
                userData.Delete(DiskCacheIndexPath);

            userData.Rename(DiskCacheIndexTempPath, DiskCacheIndexPath);
        }
        catch (Exception ex)
        {
            _sawmill.Debug($"Failed to write NetTextures disk cache index: {ex.Message}");
        }
    }

    private static ResPath GetBlobPath(string hashHex)
    {
        return DiskCacheBlobsDir / $"{hashHex}.bin";
    }

    private readonly record struct ManifestFileEntry(string HashHex, int Length);

    private sealed class DiskCacheEntry(int size, long lastAccessUnixSeconds)
    {
        public int Size { get; } = size;
        public long LastAccessUnixSeconds { get; set; } = lastAccessUnixSeconds;
    }

    private sealed class DiskCacheCorruptedException(string message) : Exception(message);
    #endregion
}
