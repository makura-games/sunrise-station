using Content.Client._Sunrise.UserInterface.Radial;
using Content.Shared._Sunrise.RadialSelector;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.RadialSelector;

/// <summary>
/// Универсальный BoundUserInterface для радиального выбора.
/// Поддерживает прототипы из RadialSelectorComponent и динамические пункты из RadialSelectorBuiState.
/// </summary>
public sealed partial class RadialSelectorBoundUserInterface : BoundUserInterface
{
    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IResourceCache _resourceCache = default!;
    [Dependency] private IPlayerManager _player = default!;

    private RadialContainer? _menu;
    private bool _selected;
    private List<RadialSelectorEntry>? _lastEntries;

    public RadialSelectorBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        IoCManager.InjectDependencies(this);
    }

    protected override void Open()
    {
        base.Open();
        _selected = false;
        _lastEntries = null;

        // Если RadialSelectorComponent задаёт статические прототипы, строим меню сразу в Open().
        if (_entityManager.TryGetComponent<RadialSelectorComponent>(Owner, out var selector) &&
            selector.Prototypes.Count > 0)
        {
            var entries = new List<RadialSelectorEntry>(selector.Prototypes.Count);
            foreach (var protoId in selector.Prototypes)
            {
                var text = _prototypeManager.TryIndex(protoId, out var prototype) ? prototype.Name : protoId.Id;
                entries.Add(new RadialSelectorEntry(
                    protoId.Id,
                    text,
                    PrototypeId: protoId.Id,
                    Modulate: selector.ButtonModulate));
            }

            BuildMenu(entries);
        }
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not RadialSelectorBuiState selectorState)
            return;

        var entries = selectorState.Entries;
        if (_player.LocalEntity is { } actor &&
            selectorState.PersonalEntries.TryGetValue(_entityManager.GetNetEntity(actor), out var personalEntries))
        {
            entries = personalEntries;
        }

        BuildMenu(entries);
    }

    public void BuildMenu(IEnumerable<RadialSelectorEntry> entries)
    {
        var entryList = entries as List<RadialSelectorEntry> ?? new List<RadialSelectorEntry>(entries);

        if (_menu != null && IsSameEntries(_lastEntries, entryList))
            return;

        _lastEntries = entryList;

        if (_menu != null)
        {
            _menu.Closed = null;
            _menu.Close();
            _menu = null;
        }

        _selected = false;
        _menu = new RadialContainer();
        _menu.Closed += () =>
        {
            if (_selected)
                return;

            Close();
        };

        var spriteSystem = _entityManager.System<SpriteSystem>();

        foreach (var entry in entryList)
        {
            Texture? texture = null;

            if (entry.Icon != null)
            {
                texture = spriteSystem.Frame0(entry.Icon);
            }
            else if (!string.IsNullOrEmpty(entry.PrototypeId) &&
                     _prototypeManager.TryIndex<EntityPrototype>(entry.PrototypeId, out var proto))
            {
                texture = spriteSystem.GetPrototypeIcon(proto).Default;
            }
            else if (!string.IsNullOrEmpty(entry.TexturePath) &&
                     _resourceCache.TryGetResource<TextureResource>(new ResPath(entry.TexturePath), out var textureResource))
            {
                texture = textureResource.Texture;
            }

            var button = _menu.AddButton(entry.Text, texture);

            if (entry.Modulate.HasValue)
            {
                button.BackgroundTexture.Modulate = entry.Modulate.Value;
            }

            var selectedId = entry.Id;
            var keepOpen = entry.KeepOpenOnSelect;
            button.Controller.OnPressed += _ =>
            {
                if (keepOpen)
                {
                    SendMessage(new RadialSelectorSelectedMessage(selectedId));
                    return;
                }
                _selected = true;
                SendMessage(new RadialSelectorSelectedMessage(selectedId));
                if (_menu != null)
                {
                    _menu.Closed = null;
                    _menu.Close();
                    _menu = null;
                }

                Close();
            };
        }

        _menu.OpenAttachedLocalPlayer();
    }

    private static bool IsSameEntries(List<RadialSelectorEntry>? oldEntries, List<RadialSelectorEntry> newEntries)
    {
        if (oldEntries == null || oldEntries.Count != newEntries.Count)
            return false;

        for (var i = 0; i < oldEntries.Count; i++)
        {
            if (oldEntries[i].Id != newEntries[i].Id ||
                oldEntries[i].Text != newEntries[i].Text ||
                oldEntries[i].PrototypeId != newEntries[i].PrototypeId ||
                oldEntries[i].TexturePath != newEntries[i].TexturePath ||
                !Equals(oldEntries[i].Icon, newEntries[i].Icon) ||
                oldEntries[i].Modulate != newEntries[i].Modulate ||
                oldEntries[i].KeepOpenOnSelect != newEntries[i].KeepOpenOnSelect)
            {
                return false;
            }
        }

        return true;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (!disposing)
            return;

        if (_menu != null)
        {
            _menu.Closed = null;
            _menu.Close();
            _menu = null;
        }
    }
}
