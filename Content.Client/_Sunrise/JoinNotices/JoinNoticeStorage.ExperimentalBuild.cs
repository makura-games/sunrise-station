using Content.Client._Sunrise.UserInterface.Systems.JoinWindowQueue;
using Content.Shared._Sunrise.JoinNotices;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.JoinNotices;

internal static partial class JoinNoticeStorage
{
    /// <summary>
    /// Собирает все прототипы карточек <see cref="ExperimentalBuildFeaturePrototype"/>,
    /// относящиеся к указанной группе <paramref name="noticeId"/>, в детерминированном порядке.
    /// </summary>
    public static List<ExperimentalBuildFeaturePrototype> CollectFeatures(
        IPrototypeManager prototype,
        ProtoId<ExperimentalBuildNoticePrototype> noticeId)
    {
        var features = new List<ExperimentalBuildFeaturePrototype>();
        foreach (var feature in prototype.EnumeratePrototypes<ExperimentalBuildFeaturePrototype>())
        {
            if (feature.Notice == noticeId)
                features.Add(feature);
        }

        features.Sort(static (a, b) =>
        {
            var orderCompare = a.Order.CompareTo(b.Order);
            return orderCompare != 0
                ? orderCompare
                : string.Compare(a.ID, b.ID, StringComparison.Ordinal);
        });

        return features;
    }

    /// <summary>
    /// Вычисляет стабильный FNV-1a 64-bit хеш содержимого окна экспериментального билда и его карточек.
    /// </summary>
    public static string ComputeHash(
        ExperimentalBuildNoticePrototype proto,
        IReadOnlyList<ExperimentalBuildFeaturePrototype> features)
    {
        var hash = new JoinWindowHashBuilder();
        hash.AppendField(proto.ID);
        hash.AppendField(proto.WindowTitle);
        hash.AppendField(proto.Title);
        hash.AppendField(proto.Description);
        foreach (var feature in features)
        {
            hash.AppendField(feature.ID);
            hash.AppendField(feature.Name);
            hash.AppendField(feature.Description);
            hash.AppendField(feature.Tag);
        }

        return hash.ComputeHash();
    }

    public static string ComputeFeatureHash(ExperimentalBuildFeaturePrototype feature, ILocalizationManager loc)
    {
        var hash = new JoinWindowHashBuilder();
        hash.AppendField(feature.Notice.Id);
        hash.AppendField(ResolveText(loc, feature.Name));
        hash.AppendField(ResolveText(loc, feature.Description));
        hash.AppendField(feature.Tag == null ? null : ResolveText(loc, feature.Tag));
        return hash.ComputeHash();
    }
}
