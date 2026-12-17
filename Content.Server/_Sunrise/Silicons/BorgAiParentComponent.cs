namespace Content.Server._Sunrise.Silicons;

/// <summary>Логический родитель борга — сам ИИ, а не его сменяемое ядро.</summary>
[RegisterComponent]
public sealed partial class BorgAiParentComponent : Component
{
    [DataField]
    public EntityUid Parent;

    public string? LastName;
    public string? LastModel;
    public EntityUid? LastModule;
    public bool WasConnected;
}

/// <summary>Снимки сохраняются у автора и у получившего их ИИ независимо от дальнейшей связи.</summary>
[RegisterComponent]
public sealed partial class BorgPhotoAlbumComponent : Component
{
    public readonly List<Content.Shared._Sunrise.Silicons.BorgPhoto> Photos = new();
    // Повторная синхронизация борга не должна восстанавливать удалённые ИИ копии.
    public readonly HashSet<Guid> DeletedCopies = new();
}
