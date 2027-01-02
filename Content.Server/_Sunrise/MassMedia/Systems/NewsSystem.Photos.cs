using System.Linq;
using Content.Server._Sunrise.Photography;
using Content.Shared._Sunrise.Photography;
using Content.Shared.MassMedia.Components;

// ReSharper disable once CheckNamespace
namespace Content.Server.MassMedia.Systems;

public sealed partial class NewsSystem
{
    [Dependency] private PhotoGallerySystem _photoGallery = default!;

    private void OnCanAddPhoto(Entity<StationNewsComponent> ent, ref PhotoCanAddEvent args)
    {
        if (args.Source == PhotoSource.Article)
            args.Allowed = true;
    }

    private void OnPhotoAccess(Entity<StationNewsComponent> ent, ref PhotoAccessEvent args)
    {
        var link = args.Link;
        if (args.Source == PhotoSource.Article)
            args.Allowed = ent.Comp.Articles.Any(article => article.Photos?.Contains(link) == true);
    }

    private bool TryPublishPhotos(EntityUid user, EntityUid station, List<PhotoLink> originals, out List<PhotoLink> published)
    {
        published = new List<PhotoLink>();
        if (originals.Count > 10 || originals.Distinct().Count() != originals.Count)
            return false;

        foreach (var original in originals)
        {
            if (_photoGallery.CanAttach(user, original) && _photoStore.TryForward(user, original, station, PhotoSource.Article, out var copy))
            {
                published.Add(copy);
                continue;
            }

            foreach (var link in published)
                _photoStore.Release(link);
            published.Clear();
            return false;
        }

        return true;
    }
}
