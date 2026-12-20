#nullable enable

using System;
using System.Collections.Generic;
using Content.Client._Sunrise.UserInterface.Systems.JoinWindowQueue;
using NUnit.Framework;
using Queue = Content.Client._Sunrise.UserInterface.Systems.JoinWindowQueue.JoinWindowQueue;

namespace Content.Tests._Sunrise.JoinWindowQueue;

[TestFixture]
[TestOf(typeof(Queue))]
public sealed class JoinWindowQueueTest
{
    [Test]
    public void OpensWindowsSequentiallyByPriorityAndFifo()
    {
        var queue = new Queue();
        queue.SetScope(JoinWindowScope.Lobby);

        var opened = new List<string>();
        Action? activeClose = null;

        queue.Enqueue("sponsors", done =>
        {
            opened.Add("sponsors");
            activeClose = done;
            return true;
        }, JoinWindowPriority.Sponsors, JoinWindowScope.Lobby);

        queue.Enqueue("surveys-2", done =>
        {
            opened.Add("surveys-2");
            activeClose = done;
            return true;
        }, JoinWindowPriority.Surveys, JoinWindowScope.Lobby);

        queue.Enqueue("guidebook", done =>
        {
            opened.Add("guidebook");
            activeClose = done;
            return true;
        }, JoinWindowPriority.Guidebook, JoinWindowScope.Lobby);

        queue.Enqueue("surveys-1", done =>
        {
            opened.Add("surveys-1");
            activeClose = done;
            return true;
        }, JoinWindowPriority.Surveys, JoinWindowScope.Lobby);

        Assert.That(queue.TryProcessNext(), Is.True);
        Assert.That(opened, Is.EqualTo(new[] { "guidebook" }));
        Assert.That(queue.ActiveId, Is.EqualTo("guidebook"));

        // Пока окно открыто, следующее не открывается.
        Assert.That(queue.TryProcessNext(), Is.False);
        Assert.That(opened, Has.Count.EqualTo(1));

        // Повторный вызов колбэка закрытия безопасен.
        var firstClose = activeClose!;
        firstClose();
        firstClose();

        Assert.That(queue.TryProcessNext(), Is.True);
        Assert.That(opened, Is.EqualTo(new[] { "guidebook", "surveys-2" }));

        activeClose!();
        Assert.That(queue.TryProcessNext(), Is.True);
        Assert.That(opened, Is.EqualTo(new[] { "guidebook", "surveys-2", "surveys-1" }));

        activeClose!();
        Assert.That(queue.TryProcessNext(), Is.True);
        Assert.That(opened, Is.EqualTo(new[] { "guidebook", "surveys-2", "surveys-1", "sponsors" }));

        activeClose!();
        Assert.That(queue.TryProcessNext(), Is.False);
        Assert.That(queue.HasActive, Is.False);
        Assert.That(queue.PendingCount, Is.EqualTo(0));
    }

    [Test]
    public void SkipsIneligibleEntriesAndExceptionsWithoutBlockingQueue()
    {
        var queue = new Queue();
        queue.SetScope(JoinWindowScope.Lobby);

        var opened = new List<string>();
        var errors = new List<string>();

        queue.Enqueue("skipped", _ => false, JoinWindowPriority.Tutorial, JoinWindowScope.Lobby);
        queue.Enqueue("broken", _ => throw new InvalidOperationException("boom"), JoinWindowPriority.Guidebook, JoinWindowScope.Lobby);
        queue.Enqueue("valid", _ =>
        {
            opened.Add("valid");
            return true;
        }, JoinWindowPriority.Roadmap, JoinWindowScope.Lobby);

        Assert.That(queue.TryProcessNext((id, _) => errors.Add(id)), Is.True);
        Assert.That(errors, Is.EqualTo(new[] { "broken" }));
        Assert.That(opened, Is.EqualTo(new[] { "valid" }));
        Assert.That(queue.ActiveId, Is.EqualTo("valid"));
    }

    [Test]
    public void DeduplicatesAndSupportsCancel()
    {
        var queue = new Queue();
        queue.SetScope(JoinWindowScope.Lobby);

        var completedEvents = 0;
        queue.ActiveCompleted += () => completedEvents++;

        Assert.That(queue.Enqueue("roadmap", _ => true, JoinWindowPriority.Roadmap, JoinWindowScope.Lobby), Is.True);
        Assert.That(queue.Enqueue("roadmap", _ => true, JoinWindowPriority.Roadmap, JoinWindowScope.Lobby), Is.False);
        Assert.That(queue.Enqueue("sponsors", _ => true, JoinWindowPriority.Sponsors, JoinWindowScope.Lobby), Is.True);

        // Отмена ожидающего окна.
        Assert.That(queue.Cancel("sponsors"), Is.True);
        Assert.That(queue.IsQueuedOrActive("sponsors"), Is.False);

        // Открытие и отмена активного окна освобождает слот.
        Assert.That(queue.TryProcessNext(), Is.True);
        Assert.That(queue.Enqueue("roadmap", _ => true, JoinWindowPriority.Roadmap, JoinWindowScope.Lobby), Is.False);
        Assert.That(queue.Cancel("roadmap"), Is.True);
        Assert.That(queue.HasActive, Is.False);
        Assert.That(completedEvents, Is.EqualTo(1));

        // После завершения окно можно снова поставить в очередь.
        Assert.That(queue.Enqueue("roadmap", _ => true, JoinWindowPriority.Roadmap, JoinWindowScope.Lobby), Is.True);
    }

    [Test]
    public void RespectsScopeAndPreservesAnyScopeAcrossLobbyToGameplayTransition()
    {
        var queue = new Queue();

        var opened = new List<string>();
        queue.Enqueue("lobby-only", _ =>
        {
            opened.Add("lobby-only");
            return true;
        }, JoinWindowPriority.Tutorial, JoinWindowScope.Lobby);

        queue.Enqueue("experimental-notice", _ =>
        {
            opened.Add("experimental-notice");
            return true;
        }, JoinWindowPriority.Sponsors, JoinWindowScope.Any);

        // Вне подключённого состояния ничего не открывается.
        Assert.That(queue.TryProcessNext(), Is.False);

        // Входим в лобби: открывается lobby-only (выше приоритет).
        queue.SetScope(JoinWindowScope.Lobby);
        Assert.That(queue.TryProcessNext(), Is.True);
        Assert.That(opened, Is.EqualTo(new[] { "lobby-only" }));

        // Переходим в игровой процесс, не закрыв лобби-окно: lobby-only сбрасывается, Any остаётся.
        Assert.That(queue.DropScopeEntries(JoinWindowScope.Lobby), Is.True);
        queue.SetScope(JoinWindowScope.Gameplay);

        Assert.That(queue.TryProcessNext(), Is.True);
        Assert.That(opened, Is.EqualTo(new[] { "lobby-only", "experimental-notice" }));
        Assert.That(queue.ActiveId, Is.EqualTo("experimental-notice"));
    }
}
