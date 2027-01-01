namespace Content.Server._Sunrise.Silicons;

/// <summary>Снимки сохраняются у автора и у получившего их ИИ независимо от дальнейшей связи.</summary>
[RegisterComponent]
public sealed partial class BorgPhotoAlbumComponent : Component
{
    public readonly List<Content.Shared._Sunrise.Silicons.BorgPhoto> Photos = new();
    // Повторная синхронизация борга не должна восстанавливать удалённые ИИ копии.
    public readonly HashSet<Guid> DeletedCopies = new();
}
