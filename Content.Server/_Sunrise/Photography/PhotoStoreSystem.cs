using System.IO;
using System.Linq;
using Content.Shared._Sunrise.Photography;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.GameTicking;
using Robust.Shared.Configuration;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Photography;

public enum PhotoSource : byte
{
    Gallery,
    Paper,
    PrintQueue,
    Silicon,
    Message,
    Article,
    Debug,
}

[RegisterComponent]
public sealed partial class PhotoLinksComponent : Component
{
    public readonly HashSet<PhotoLink> Links = new();
}

/// <summary>
/// Владелец ссылки подтверждает доступ к конкретному вложению.
/// Без подтверждения ссылка закрыта, в том числе для черновиков.
/// </summary>
[ByRefEvent]
public record struct PhotoAccessEvent(EntityUid User, PhotoLink Link, PhotoSource Source, bool Forward)
{
    public bool Allowed;
}

[ByRefEvent]
public record struct PhotoCanAddEvent(PhotoSource Source)
{
    public bool Allowed;
}

public sealed partial class PhotoStoreSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IRobustSerializer _serializer = default!;
    [Dependency] private IGameTiming _timing = default!;
    private const int MaxFrames = 65536;
    private const int MaxLinks = 131072;

    private sealed class Frame(byte[] data, TimeSpan timestamp)
    {
        public readonly byte[] Data = data;
        public readonly TimeSpan Timestamp = timestamp;
        public int References;
    }

    // Буфер используется только синхронно на игровом потоке. Превышение лимита
    // прерывает сериализацию до регистрации ссылки и изменения счётчиков.
    private readonly byte[] _buffer = new byte[PhotoSnapshot.MaxBytes];
    private readonly Dictionary<Guid, Frame> _frames = new();
    private readonly Dictionary<PhotoLink, (EntityUid Owner, PhotoSource Source)> _links = new();
    public long StoredBytes { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PhotoLinksComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRestart);
    }

    private void OnRestart(RoundRestartCleanupEvent args)
    {
        var query = AllEntityQuery<PhotoLinksComponent>();
        while (query.MoveNext(out var uid, out var links))
        {
            links.Links.Clear();
        }
        _links.Clear();
        _frames.Clear();
        StoredBytes = 0;
    }

    private void OnShutdown(Entity<PhotoLinksComponent> ent, ref ComponentShutdown args)
    {
        foreach (var link in ent.Comp.Links.ToArray())
            Release(link);
    }

    public bool TryStore(EntityUid owner, PhotoSource source, PhotoSnapshot scene, out PhotoLink link)
    {
        link = default;
        if (!CanAdd(owner, source) || _frames.Count >= MaxFrames)
            return false;

        var limit = Math.Clamp(_cfg.GetCVar(SunriseCCVars.PhotoFrameBytes), 0, _buffer.Length);
        var candidate = new PhotoLink(Guid.NewGuid(), Guid.NewGuid());
        int bytes;
        try
        {
            using var stream = new MemoryStream(_buffer, 0, limit, true);
            stream.SetLength(0);
            _serializer.Serialize(stream, scene);
            bytes = checked((int) stream.Length);
        }
        catch (NotSupportedException)
        {
            // MemoryStream с фиксированным буфером нельзя расширить.
            return false;
        }
        catch (Exception e)
        {
            Log.Error($"Photo serialization failed: {e}");
            return false;
        }

        if (StoredBytes + bytes > _cfg.GetCVar(SunriseCCVars.PhotoRoundBytes))
            return false;

        var frame = new Frame(_buffer.AsSpan(0, bytes).ToArray(), _timing.CurTime);
        Register(owner, source, candidate, frame);
        _frames.Add(candidate.Id, frame);
        StoredBytes += bytes;
        link = candidate;
        return true;
    }

    private bool CanAdd(EntityUid owner, PhotoSource source)
    {
        if (TerminatingOrDeleted(owner) || _links.Count >= MaxLinks)
            return false;

        if (source == PhotoSource.Debug)
            return true;

        var ev = new PhotoCanAddEvent(source);
        RaiseLocalEvent(owner, ref ev);
        return ev.Allowed;
    }

    private void Register(EntityUid owner, PhotoSource source, PhotoLink link, Frame frame)
    {
        EnsureComp<PhotoLinksComponent>(owner).Links.Add(link);
        _links.Add(link, (owner, source));
        frame.References++;
    }

    /// <summary>
    /// Создаёт дополнительную ссылку на существующий снимок.
    /// Пользовательская пересылка требует отдельной проверки CanForward.
    /// </summary>
    internal bool TryLink(PhotoLink original, EntityUid owner, PhotoSource source, out PhotoLink link)
    {
        link = default;
        if (!_links.ContainsKey(original) || !_frames.TryGetValue(original.Id, out var frame) || !CanAdd(owner, source))
            return false;

        link = new PhotoLink(original.Id, Guid.NewGuid());
        Register(owner, source, link, frame);
        return true;
    }

    public void Release(PhotoLink link)
    {
        if (!_links.Remove(link, out var binding))
            return;

        if (TryComp<PhotoLinksComponent>(binding.Owner, out var links))
            links.Links.Remove(link);

        var frame = _frames[link.Id];
        if (--frame.References != 0)
            return;

        _frames.Remove(link.Id);
        StoredBytes -= frame.Data.Length;
    }

    internal PhotoLink? DebugPhoto(EntityUid user)
    {
        if (TryComp<PhotoLinksComponent>(user, out var links))
        {
            foreach (var link in links.Links)
            {
                if (_links[link].Source == PhotoSource.Debug)
                    return link;
            }
        }

        return null;
    }

    public int Count(EntityUid owner) => TryComp<PhotoLinksComponent>(owner, out var links) ? links.Links.Count : 0;

    internal List<PhotoEntry> Entries(EntityUid program, PhotoSource source)
    {
        var entries = new List<PhotoEntry>();
        if (!TryComp<PhotoLinksComponent>(program, out var links))
            return entries;

        foreach (var link in links.Links)
        {
            if (_links[link].Source == source)
                entries.Add(new PhotoEntry(link, _frames[link.Id].Timestamp));
        }

        entries.Sort(static (a, b) => b.Timestamp.CompareTo(a.Timestamp));
        return entries;
    }

    internal bool TryGetBinding(PhotoLink link, out (EntityUid Owner, PhotoSource Source) binding) =>
        _links.TryGetValue(link, out binding);

    public bool TryForward(EntityUid user, PhotoLink original, EntityUid owner, PhotoSource destination, out PhotoLink link)
    {
        link = default;
        return destination is PhotoSource.Message or PhotoSource.Article &&
               CanForward(user, original) && TryLink(original, owner, destination, out link);
    }

    public bool CanForward(EntityUid user, PhotoLink link)
    {
        return _cfg.GetCVar(SunriseCCVars.PhotoUploadEnabled) && CheckAccess(user, link, true);
    }

    public bool CanRead(EntityUid user, PhotoLink link) => CheckAccess(user, link, false);

    private bool CheckAccess(EntityUid user, PhotoLink link, bool forward)
    {
        if (!_links.TryGetValue(link, out var binding) || TerminatingOrDeleted(binding.Owner) || TerminatingOrDeleted(user))
            return false;

        if (binding.Source == PhotoSource.Debug)
            return !forward && binding.Owner == user;

        var ev = new PhotoAccessEvent(user, link, binding.Source, forward);
        RaiseLocalEvent(binding.Owner, ref ev);
        return ev.Allowed;
    }

    internal byte[]? Read(EntityUid user, PhotoLink link)
    {
        if (!CanRead(user, link) || !_frames.TryGetValue(link.Id, out var frame))
            return null;

        return frame.Data;
    }
}
