using System.Linq;
using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Combat.MartialArts.Systems;

public sealed partial class MartialTeachingSystem
{
    private readonly Dictionary<string, HashSet<string>> _courseGroupsByPrototype = new();

    private MartialCourse GetCourse(Entity<SunriseTeachMartialArtComponent> book)
    {
        var prototypeId = MetaData(book.Owner).EntityPrototype?.ID;
        var group = book.Comp.ProgressGroup ?? prototypeId ?? book.Owner.ToString();
        if (prototypeId != null)
        {
            if (!_courseGroupsByPrototype.TryGetValue(prototypeId, out var groups))
                _courseGroupsByPrototype[prototypeId] = groups = new();
            groups.Add(group);
        }

        return new(group, book.Comp.Style, book.Comp.Restricted, book.Comp.LearningSteps);
    }

    private MartialProgress GetProgress(Entity<SunriseTeachMartialArtComponent> book, EntityUid reader)
    {
        return book.Comp.ProgressScope switch
        {
            MartialProgressScope.ReaderAndBook => book.Comp.Readers.GetValueOrDefault(reader),
            MartialProgressScope.Book => book.Comp.SharedProgress,
            MartialProgressScope.Reader => TryComp<MartialReaderComponent>(reader, out var student)
                ? student.Courses.GetValueOrDefault(GetCourse(book))
                : default,
            _ => throw new ArgumentOutOfRangeException(nameof(book.Comp.ProgressScope), book.Comp.ProgressScope,
                "Invalid martial progress scope"),
        };
    }

    private void SaveProgress(Entity<SunriseTeachMartialArtComponent> book, EntityUid reader, MartialProgress progress)
    {
        switch (book.Comp.ProgressScope)
        {
            case MartialProgressScope.ReaderAndBook:
            {
                var student = EnsureComp<MartialReaderComponent>(reader);
                book.Comp.Readers[reader] = progress;
                student.Books.Add(book.Owner);
                break;
            }
            case MartialProgressScope.Book:
                book.Comp.SharedProgress = progress;
                break;
            case MartialProgressScope.Reader:
                EnsureComp<MartialReaderComponent>(reader).Courses[GetCourse(book)] = progress;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(book.Comp.ProgressScope), book.Comp.ProgressScope,
                    "Invalid martial progress scope");
        }
    }

    private void ClearProgress(Entity<SunriseTeachMartialArtComponent> book, EntityUid reader)
    {
        switch (book.Comp.ProgressScope)
        {
            case MartialProgressScope.ReaderAndBook:
                book.Comp.Readers.Remove(reader);
                if (TryComp<MartialReaderComponent>(reader, out var student))
                    student.Books.Remove(book.Owner);
                break;
            case MartialProgressScope.Book:
                book.Comp.SharedProgress = default;
                break;
            case MartialProgressScope.Reader:
                if (TryComp<MartialReaderComponent>(reader, out student))
                    student.Courses.Remove(GetCourse(book));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(book.Comp.ProgressScope), book.Comp.ProgressScope,
                    "Invalid martial progress scope");
        }

        PruneReader(reader);
    }

    private void ClearPersonalProgress(EntityUid reader, ProtoId<MartialArtPrototype> style, bool restricted)
    {
        if (!TryComp<MartialReaderComponent>(reader, out var student))
            return;

        foreach (var course in student.Courses.Keys
                     .Where(course => course.Style == style && (!restricted || course.Restricted)).ToArray())
            student.Courses.Remove(course);

        foreach (var bookUid in student.Books.ToArray())
        {
            if (!TryComp<SunriseTeachMartialArtComponent>(bookUid, out var book)
                || book.Style != style || restricted && !book.Restricted)
                continue;

            book.Readers.Remove(reader);
            student.Books.Remove(bookUid);
        }

        PruneReader(reader);
    }

    private void PruneReader(EntityUid reader)
    {
        if (TryComp<MartialReaderComponent>(reader, out var student)
            && student.Books.Count == 0 && student.Courses.Count == 0)
            RemCompDeferred<MartialReaderComponent>(reader);
    }

    private void OnReaderShutdown(Entity<MartialReaderComponent> reader, ref ComponentShutdown args)
    {
        foreach (var bookUid in reader.Comp.Books.ToArray())
        {
            if (TryComp<SunriseTeachMartialArtComponent>(bookUid, out var book))
                book.Readers.Remove(reader.Owner);
        }
    }

    private void OnBookShutdown(Entity<SunriseTeachMartialArtComponent> book, ref ComponentShutdown args)
    {
        foreach (var readerUid in book.Comp.Readers.Keys.ToArray())
        {
            if (TryComp<MartialReaderComponent>(readerUid, out var reader))
            {
                reader.Books.Remove(book.Owner);
                PruneReader(readerUid);
            }
        }
    }

    private void OnReaderUnpaused(Entity<MartialReaderComponent> reader, ref EntityUnpausedEvent args)
    {
        foreach (var (course, progress) in reader.Comp.Courses.ToArray())
            reader.Comp.Courses[course] = ShiftProgress(progress, args.PausedTime);
    }

    private void OnBookUnpaused(Entity<SunriseTeachMartialArtComponent> book, ref EntityUnpausedEvent args)
    {
        if (book.Comp.ProgressScope == MartialProgressScope.Book && book.Comp.SharedProgress.Steps > 0)
        {
            var progress = book.Comp.SharedProgress;
            book.Comp.SharedProgress = ShiftProgress(progress, args.PausedTime);
        }

        if (book.Comp.ProgressScope != MartialProgressScope.ReaderAndBook)
            return;

        foreach (var (reader, progress) in book.Comp.Readers.ToArray())
            book.Comp.Readers[reader] = ShiftProgress(progress, args.PausedTime);
    }

    private static MartialProgress ShiftProgress(MartialProgress progress, TimeSpan pausedTime)
        => progress with { ReadyAt = progress.ReadyAt + pausedTime };

    private void OnProgressPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<EntityPrototype>())
        {
            if (args.TryGetModified<EntityPrototype>(out var modifiedBooks))
            {
                var affectedGroups = new HashSet<string>(modifiedBooks);
                foreach (var id in modifiedBooks)
                {
                    if (_courseGroupsByPrototype.Remove(id, out var previousGroups))
                        affectedGroups.UnionWith(previousGroups);

                    if (_prototypes.TryIndex<EntityPrototype>(id, out var prototype)
                        && prototype.TryGetComponent<SunriseTeachMartialArtComponent>(out var data))
                    {
                        var group = data.ProgressGroup ?? id;
                        affectedGroups.Add(group);
                        if (!_courseGroupsByPrototype.TryGetValue(id, out var groups))
                            _courseGroupsByPrototype[id] = groups = new();
                        groups.Add(group);
                    }
                }

                var books = EntityQueryEnumerator<SunriseTeachMartialArtComponent>();
                while (books.MoveNext(out var uid, out var book))
                {
                    if (MetaData(uid).EntityPrototype?.ID is not { } id || !modifiedBooks.Contains(id))
                        continue;

                    if (book.ProgressGroup is { } group)
                        affectedGroups.Add(group);
                    ResetBookProgress(uid, book);
                }

                var readerQuery = EntityQueryEnumerator<MartialReaderComponent>();
                while (readerQuery.MoveNext(out var reader, out var student))
                {
                    foreach (var course in student.Courses.Keys.Where(course => affectedGroups.Contains(course.Group)).ToArray())
                        student.Courses.Remove(course);
                    PruneReader(reader);
                }
            }
        }

        if (args.TryGetModified<MartialArtPrototype>(out var styles))
        {
            var readerQuery = EntityQueryEnumerator<MartialReaderComponent>();
            while (readerQuery.MoveNext(out var reader, out var student))
            {
                foreach (var course in student.Courses.Keys.Where(course => styles.Contains(course.Style.Id)).ToArray())
                    student.Courses.Remove(course);
                PruneReader(reader);
            }

            var bookQuery = EntityQueryEnumerator<SunriseTeachMartialArtComponent>();
            while (bookQuery.MoveNext(out var uid, out var book))
            {
                if (!styles.Contains(book.Style.Id))
                    continue;
                ResetBookProgress(uid, book);
            }
        }
    }

    private void ResetBookProgress(EntityUid uid, SunriseTeachMartialArtComponent book)
    {
        foreach (var reader in book.Readers.Keys.ToArray())
        {
            if (TryComp<MartialReaderComponent>(reader, out var student))
            {
                student.Books.Remove(uid);
                PruneReader(reader);
            }
        }
        book.Readers.Clear();
        book.SharedProgress = default;
    }
}
