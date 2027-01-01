using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;

namespace Content.Server._Sunrise.Photography;

public sealed partial class PhotoAppearanceSystem
{
    // На сервере Sprite не регистрируется как компонент.
    // Игнорируемые компоненты могут остаться только в описании родителя.
    private readonly Dictionary<(string Id, string Component, string? Field), MappingDataNode?> _visuals = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => _visuals.Clear());
    }

    private MappingDataNode? VisualMapping(string id, string componentName, string? field = null)
    {
        var key = (id, componentName, field);
        if (!_visuals.TryGetValue(key, out var mapping))
            _visuals[key] = mapping = FindMapping(id, componentName, field);

        return mapping;
    }

    private MappingDataNode? FindMapping(string id, string componentName, string? field = null)
    {
        foreach (var (parentId, prototype) in _prototypes.EnumerateAllParents<EntityPrototype>(id, includeSelf: true))
        {
            if (prototype != null)
            {
                if (_prototypes.GetPrototypeData(prototype).TryGetValue(componentName, out var data) &&
                    (field == null || data.ContainsKey(field)))
                    return data;

                continue;
            }

            // У абстрактного родителя нет экземпляра EntityPrototype.
            if (!_prototypes.TryGetMapping<EntityPrototype>(parentId, out var mapping) ||
                !mapping.TryGet<SequenceDataNode>("components", out var components))
                continue;

            foreach (var node in components)
            {
                if (node is MappingDataNode component && component.TryGet<ValueDataNode>("type", out var type) &&
                    type.Value == componentName && (field == null || component.ContainsKey(field)))
                    return component;
            }
        }

        return null;
    }

    internal bool HasSprite(string id)
    {
        var sprite = VisualMapping(id, "Sprite");
        return sprite != null && (!sprite.TryGet<ValueDataNode>("visible", out var visible) ||
                                  !bool.TryParse(visible.Value, out var enabled) || enabled);
    }
}
