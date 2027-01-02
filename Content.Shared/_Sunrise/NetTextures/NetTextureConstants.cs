namespace Content.Shared._Sunrise.NetTextures;

/// <summary>
/// Общие лимиты протокола и кэширования для конвейера NetTextures.
/// </summary>
public static class NetTextureConstants
{
    public const int MaxChunkSize = 64 * 1024;
    public const uint MaxTransferPathLength = 4 * 1024;
    public const uint MaxTransferFileSize = 128 * 1024 * 1024;
    public const uint MaxTransferPayloadLength = MaxTransferPathLength + MaxTransferFileSize;
    public const int MaxFallbackChunkCount =
        (int) ((MaxTransferFileSize + (uint) MaxChunkSize - 1u) / (uint) MaxChunkSize);

    /// <summary>
    /// Максимальный суммарный размер ресурса, для которого разрешён fallback через игровой UDP-канал Lidgren.
    /// Тяжёлые ресурсы лобби при сбое WebSocket не отправляются через UDP, чтобы не обрывать соединение игрока.
    /// </summary>
    public const long MaxFallbackResourceBytes = 256 * 1024;

    public const int HashByteLength = 32;
    public const int HashHexLength = HashByteLength * 2;
    public const int MaxManifestChunkEntries = 256;
    public const int MaxManifestTotalEntries = 16384;
}
