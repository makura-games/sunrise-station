using System.IO;
using System.Numerics;
using System.Text;
using Content.Shared.Roles;
using Content.Sunrise.Interfaces.Shared;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.Utility;
using Robust.Shared.ContentPack;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;

namespace Content.Client._Sunrise.SponsorInventory;

/// <summary>
/// Выгружает изображения и тексты предметов каталога в пользовательские данные клиента для загрузки на сайт.
/// Рисовать сущность в текстуру можно только из отрисовки интерфейса, поэтому это элемент корня интерфейса.
/// </summary>
/// <remarks>
/// Папка выгрузки: <c>/SponsorInventoryExport/{проект}/</c>. В ней <c>manifest.json</c> (UTF-8 без BOM)
/// и по одному PNG 128×128 на предмет с изображением.
/// Поля манифеста: <c>formatVersion</c> (число, сейчас 1), <c>project</c>, <c>catalogVersion</c>,
/// <c>exportedAt</c> (UTC, ISO 8601), <c>locale</c>, <c>imageSize</c>, <c>items</c>, <c>usageNames</c>
/// (названия должностей и отделов из ограничений предметов: <c>jobs</c> и <c>departments</c>, идентификатор → название).
/// Поля предмета: <c>id</c>, <c>kind</c> (как в договоре с сайтом), <c>prototype</c>, <c>name</c>, <c>description</c>
/// (из прототипа на языке клиента), <c>image</c> (имя файла или null), <c>prototypeMissing</c>.
/// Цен и другой коммерческой информации в выгрузке нет, в сеть она ничего не отправляет.
/// </remarks>
internal sealed class SponsorInventoryExporter : Control
{
    public const int ImageSize = 128;
    public const string ManifestFileName = "manifest.json";

    public static readonly ResPath ExportRoot = new("/SponsorInventoryExport");

    private const int BatchSize = 8;

    // Обратный вызов чтения пикселей приходит через несколько кадров; столько ждём последние из них.
    private const int ImageWaitFrames = 600;

    private readonly IEntityManager _entManager;
    private readonly IClyde _clyde;
    private readonly IResourceManager _resource;
    private readonly ILocalizationManager _loc;
    private readonly IPrototypeManager _prototype;
    private readonly ISawmill _sawmill;

    private readonly Queue<ExportedItem> _queue = new();
    private readonly List<(ExportedItem Item, EntityUid Entity)> _prepared = new();
    private readonly List<EntityUid> _drawn = new();
    private readonly List<ExportedItem> _items = new();
    private readonly HashSet<string> _fileNames = new();

    private SponsorInventoryItemVisuals _visuals = default!;
    private Action<SponsorInventoryExportResult>? _onFinished;
    private ResPath _directory;
    private string _project = string.Empty;
    private string _catalogVersion = string.Empty;
    private bool _readyToDraw;
    private int _pendingImages;
    private int _waitedFrames;
    private int _waitedDrawFrames;
    private int _run;

    public bool Running { get; private set; }

    public SponsorInventoryExporter()
    {
        _entManager = IoCManager.Resolve<IEntityManager>();
        _clyde = IoCManager.Resolve<IClyde>();
        _resource = IoCManager.Resolve<IResourceManager>();
        _loc = IoCManager.Resolve<ILocalizationManager>();
        _prototype = IoCManager.Resolve<IPrototypeManager>();
        _sawmill = Logger.GetSawmill("sponsor.inventory.export");
    }

    /// <summary>
    /// Начинает выгрузку. Прежняя папка проекта удаляется, чтобы в ней не остались изображения снятых предметов.
    /// </summary>
    public void Start(
        string project,
        string catalogVersion,
        IReadOnlyList<SponsorInventoryItemInfo> items,
        Action<SponsorInventoryExportResult> onFinished)
    {
        if (Running)
            return;

        var directory = ExportRoot / SanitizeFileName(project.Length == 0 ? "project" : project);
        var userData = _resource.UserData;
        if (userData.Exists(directory))
            userData.Delete(directory);

        userData.CreateDir(directory);

        Running = true;
        _run++;
        _project = project;
        _catalogVersion = catalogVersion;
        _onFinished = onFinished;
        _visuals = new SponsorInventoryItemVisuals(_prototype, _loc);
        _directory = directory;
        _readyToDraw = false;
        _pendingImages = 0;
        _waitedFrames = 0;
        _waitedDrawFrames = 0;
        _items.Clear();
        _fileNames.Clear();
        _queue.Clear();

        foreach (var item in items)
        {
            var exported = new ExportedItem(item);
            exported.PrototypeMissing = !_visuals.TryGetPrototypeText(
                item.Kind,
                item.Prototype,
                out exported.Name,
                out exported.Description);
            _items.Add(exported);

            var visual = _visuals.GetVisual(item);
            if (!exported.PrototypeMissing && !visual.IsEmpty && !visual.IsKindIcon)
                _queue.Enqueue(exported);
        }
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (!Running)
            return;

        foreach (var entity in _drawn)
        {
            _entManager.DeleteEntity(entity);
        }

        _drawn.Clear();

        // Сущность рисуется через кадр после появления: системам внешнего вида нужен кадр, чтобы собрать спрайт.
        if (_prepared.Count > 0)
        {
            // Пока окно свёрнуто, интерфейс не рисуется: без предела ожидания выгрузка не закончилась бы никогда.
            if (_readyToDraw && _waitedDrawFrames++ >= ImageWaitFrames)
            {
                _sawmill.Warning("Sponsor inventory export stopped: the interface is not being drawn.");
                _queue.Clear();
                Finish();
                return;
            }

            _readyToDraw = true;
            return;
        }

        if (_queue.Count > 0)
        {
            PrepareBatch();
            return;
        }

        if (_pendingImages > 0 && _waitedFrames++ < ImageWaitFrames)
            return;

        Finish();
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        if (!Running || !_readyToDraw)
            return;

        _readyToDraw = false;
        _waitedDrawFrames = 0;

        foreach (var (item, entity) in _prepared)
        {
            try
            {
                DrawItem(handle, item, entity);
            }
            catch (Exception e)
            {
                _sawmill.Error($"Failed to render sponsor inventory item {item.Info.Id}: {e}");
            }

            _drawn.Add(entity);
        }

        _prepared.Clear();
    }

    private void PrepareBatch()
    {
        _readyToDraw = false;

        for (var i = 0; i < BatchSize && _queue.TryDequeue(out var item); i++)
        {
            try
            {
                if (SpawnVisual(_visuals.GetVisual(item.Info)) is { } entity)
                    _prepared.Add((item, entity));
            }
            catch (Exception e)
            {
                _sawmill.Error($"Failed to spawn preview of sponsor inventory item {item.Info.Id}: {e}");
            }
        }
    }

    private EntityUid? SpawnVisual(SponsorInventoryItemVisual visual)
    {
        var spriteSystem = _entManager.System<SpriteSystem>();

        if (visual.EntityPrototype != null)
        {
            var entity = _entManager.SpawnEntity(visual.EntityPrototype, MapCoordinates.Nullspace);
            spriteSystem.ForceUpdate(entity);
            return entity;
        }

        if (visual.Sprites.Count == 0)
            return null;

        // Отметки и облики призрака — голые спрайты: для отрисовки собираем из них временную сущность.
        var holder = _entManager.SpawnEntity(null, MapCoordinates.Nullspace);
        var sprite = _entManager.EnsureComponent<SpriteComponent>(holder);
        foreach (var specifier in visual.Sprites)
        {
            spriteSystem.AddLayer((holder, sprite), specifier);
        }

        spriteSystem.SetColor((holder, sprite), visual.Color);
        return holder;
    }

    private void DrawItem(DrawingHandleScreen handle, ExportedItem item, EntityUid entity)
    {
        if (!_entManager.TryGetComponent(entity, out SpriteComponent? sprite))
            return;

        var size = Vector2i.Zero;
        foreach (var layer in sprite.AllLayers)
        {
            if (layer.Visible)
                size = Vector2i.ComponentMax(size, layer.PixelSize);
        }

        if (size == Vector2i.Zero)
            return;

        var target = _clyde.CreateRenderTarget(
            size,
            new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb),
            name: "sponsor-inventory-export");

        handle.RenderInRenderTarget(
            target,
            () => handle.DrawEntity(entity, target.Size / 2, Vector2.One, Angle.Zero, overrideDirection: Direction.South),
            Color.Transparent);

        var fileName = CreateFileName(item.Info.Id);
        var run = _run;
        _pendingImages++;

        target.CopyPixelsToMemory<Rgba32>(image =>
        {
            // Ответ, опоздавший к концу своей выгрузки, не должен писать в папку следующей.
            if (run != _run || !Running)
            {
                image.Dispose();
                target.Dispose();
                return;
            }

            try
            {
                SaveImage(image, fileName);
                item.Image = fileName;
            }
            catch (Exception e)
            {
                _sawmill.Error($"Failed to save image of sponsor inventory item {item.Info.Id}: {e}");
            }
            finally
            {
                _pendingImages--;
                image.Dispose();
                target.Dispose();
            }
        });
    }

    private void SaveImage(Image<Rgba32> source, string fileName)
    {
        using var scaled = Upscale(source);
        var path = _directory / fileName;
        using var file = _resource.UserData.Open(path, FileMode.Create, FileAccess.Write, FileShare.None);
        scaled.SaveAsPng(file);
    }

    // Целое увеличение ближайшим соседом по центру прозрачного кадра; спрайт крупнее кадра так же ужимается.
    private static Image<Rgba32> Upscale(Image<Rgba32> source)
    {
        var result = new Image<Rgba32>(ImageSize, ImageSize);
        var sourceSpan = source.GetPixelSpan();
        var resultSpan = result.GetPixelSpan();
        var sourceWidth = source.Width;
        var sourceHeight = source.Height;
        var maxSide = Math.Max(sourceWidth, sourceHeight);

        float scale = maxSide <= ImageSize
            ? ImageSize / maxSide
            : (float) ImageSize / maxSide;
        var width = Math.Clamp((int) (sourceWidth * scale), 1, ImageSize);
        var height = Math.Clamp((int) (sourceHeight * scale), 1, ImageSize);
        var offsetX = (ImageSize - width) / 2;
        var offsetY = (ImageSize - height) / 2;

        for (var y = 0; y < height; y++)
        {
            var sourceY = Math.Min(sourceHeight - 1, (int) (y / scale));
            for (var x = 0; x < width; x++)
            {
                var sourceX = Math.Min(sourceWidth - 1, (int) (x / scale));
                resultSpan[(offsetY + y) * ImageSize + offsetX + x] = sourceSpan[sourceY * sourceWidth + sourceX];
            }
        }

        return result;
    }

    private void Finish()
    {
        Running = false;

        foreach (var (_, entity) in _prepared)
        {
            _entManager.DeleteEntity(entity);
        }

        _prepared.Clear();
        _queue.Clear();

        var images = 0;
        foreach (var item in _items)
        {
            if (item.Image != null)
                images++;
        }

        var result = new SponsorInventoryExportResult(_directory, _items.Count, images, false);
        try
        {
            WriteManifest();
        }
        catch (Exception e)
        {
            _sawmill.Error($"Failed to write sponsor inventory export manifest: {e}");
            result = result with { Failed = true };
        }

        _items.Clear();
        var onFinished = _onFinished;
        _onFinished = null;
        onFinished?.Invoke(result);
    }

    private void WriteManifest()
    {
        var items = new SponsorInventoryExportManifestItem[_items.Count];
        var infos = new SponsorInventoryItemInfo[_items.Count];
        for (var i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            infos[i] = item.Info;
            items[i] = new SponsorInventoryExportManifestItem(
                item.Info.Id,
                item.Info.Kind,
                item.Info.Prototype,
                item.Name,
                item.Description,
                item.Image,
                item.PrototypeMissing);
        }

        SponsorInventoryExportManifest.CollectUsageNames(
            infos,
            id => _prototype.TryIndex<JobPrototype>(id, out var job) ? _loc.GetString(job.Name) : null,
            id => _prototype.TryIndex<DepartmentPrototype>(id, out var department) ? _loc.GetString(department.Name) : null,
            out var jobNames,
            out var departmentNames);

        var manifest = SponsorInventoryExportManifest.Build(
            _project,
            _catalogVersion,
            DateTime.UtcNow,
            _loc.DefaultCulture?.Name ?? string.Empty,
            ImageSize,
            items,
            jobNames,
            departmentNames);

        using var writer = _resource.UserData.OpenWriteText(_directory / ManifestFileName);
        writer.Write(manifest);
    }

    // Идентификаторы предметов содержат двоеточие и могут различаться только им, поэтому имена проверяются на повтор.
    private string CreateFileName(string itemId)
    {
        var baseName = SanitizeFileName(itemId);
        var fileName = $"{baseName}.png";
        for (var i = 2; !_fileNames.Add(fileName); i++)
        {
            fileName = $"{baseName}-{i}.png";
        }

        return fileName;
    }

    private static string SanitizeFileName(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var symbol in value)
        {
            var allowed = symbol is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_' or '.';
            builder.Append(allowed ? symbol : '_');
        }

        var result = builder.ToString().Trim('.');
        return result.Length == 0 ? "item" : result;
    }

    private sealed class ExportedItem
    {
        public readonly SponsorInventoryItemInfo Info;
        public string Name = string.Empty;
        public string Description = string.Empty;
        public string? Image;
        public bool PrototypeMissing;

        public ExportedItem(SponsorInventoryItemInfo info)
        {
            Info = info;
        }
    }
}

/// <summary>
/// Итог выгрузки каталога: куда записано и сколько предметов получило изображение.
/// </summary>
internal readonly record struct SponsorInventoryExportResult(ResPath Directory, int Items, int Images, bool Failed);
