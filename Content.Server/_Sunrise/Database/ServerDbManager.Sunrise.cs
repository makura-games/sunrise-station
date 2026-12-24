using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared._Sunrise.MentorHelp;
using Content.Shared._Sunrise.Tutorial.Prototypes;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Server.Database;

public partial interface IServerDbManager
{
    Task<Dictionary<Guid, string>> GetPlayerNamesBatchAsync(
        IEnumerable<Guid> userIds,
        CancellationToken cancel = default);

    Task AddAHelpMessage(
        Guid senderSessionUserId,
        Guid messageUserId,
        string message,
        DateTimeOffset sentAt,
        bool playSound,
        bool adminOnly);

    Task<List<AHelpMessage>> GetAHelpMessagesByReceiverAsync(Guid receiverUserId);

    Task<List<MentorHelpStatistics>> GetMentorHelpStatisticsAsync(DateTimeOffset? from);
    Task AddMentorHelpTicketAsync(MentorHelpTicket ticket);
    Task<MentorHelpTicket?> GetMentorHelpTicketAsync(int ticketId);
    Task UpdateMentorHelpTicketAsync(MentorHelpTicket ticket);
    Task<List<MentorHelpTicket>> GetMentorHelpTicketsByPlayerAsync(Guid playerId);
    Task<List<MentorHelpTicket>> GetOpenMentorHelpTicketsAsync();
    Task<List<MentorHelpTicket>> GetAssignedMentorHelpTicketsAsync(Guid mentorId);
    Task AddMentorHelpMessageAsync(MentorHelpMessage message);
    Task<List<MentorHelpMessage>> GetMentorHelpMessagesByTicketAsync(int ticketId);
    Task<List<MentorHelpTicket>> GetClosedMentorHelpTicketsAsync();

    Task AddTutorial(Guid player, ProtoId<TutorialSequencePrototype> tutorial, TimeSpan? accountAge = null);
    Task<List<string>> GetTutorial(Guid player, CancellationToken cancel = default);
    Task<bool> IsTutorialCompleted(Guid player, ProtoId<TutorialSequencePrototype> tutorial);
    Task<bool> RemoveTutorial(Guid player, ProtoId<TutorialSequencePrototype> tutorial);
    Task<List<TutorialCompletionMetrics>> GetTutorialCompletionMetricsAsync(
        TimeSpan newAccountThreshold,
        CancellationToken cancel = default);
    Task<int> PruneInvalidTutorialCompletionsAsync(
        IEnumerable<string> validTutorialIds,
        CancellationToken cancel = default);

    /// <summary>
    /// Возвращает по одной строке на каждого игрока, успешно подключавшегося к серверу начиная с <paramref name="since"/>.
    /// </summary>
    Task<List<AudiencePlayer>> GetAudiencePlayersAsync(int serverId, DateTime since, CancellationToken cancel = default);

    /// <summary>
    /// Возвращает успешные подключения к серверу игроков, впервые появившихся в базе в указанном интервале.
    /// </summary>
    Task<List<NewPlayerConnection>> GetNewPlayerConnectionsAsync(
        int serverId,
        DateTime firstSeenFrom,
        DateTime firstSeenTo,
        CancellationToken cancel = default);

    /// <summary>
    /// Записывает шаг первого дня нового игрока на сервере.
    /// Возвращает <c>false</c>, если этот шаг уже был записан раньше.
    /// </summary>
    Task<bool> TryAddNewPlayerOnboardingStepAsync(
        Guid player,
        int serverId,
        string step,
        DateTime reachedAt,
        CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<Dictionary<Guid, string>> GetPlayerNamesBatchAsync(
        IEnumerable<Guid> userIds,
        CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetPlayerNamesBatchAsync(userIds, cancel));
    }

    public Task AddAHelpMessage(
        Guid senderUserId,
        Guid receiverUserId,
        string message,
        DateTimeOffset sentAt,
        bool playSound,
        bool adminOnly)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() =>
            _db.AddAHelpMessage(senderUserId, receiverUserId, message, sentAt, playSound, adminOnly));
    }

    public Task<List<AHelpMessage>> GetAHelpMessagesByReceiverAsync(Guid receiverUserId)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.GetAHelpMessagesByReceiverAsync(receiverUserId));
    }

    public Task AddMentorHelpTicketAsync(MentorHelpTicket ticket)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddMentorHelpTicketAsync(ticket));
    }

    public Task<List<MentorHelpStatistics>> GetMentorHelpStatisticsAsync(DateTimeOffset? from)
    {
        return RunDbCommand(() => _db.GetMentorHelpStatisticsAsync(from));
    }

    public Task<MentorHelpTicket?> GetMentorHelpTicketAsync(int ticketId)
    {
        return RunDbCommand(() => _db.GetMentorHelpTicketAsync(ticketId));
    }

    public Task UpdateMentorHelpTicketAsync(MentorHelpTicket ticket)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.UpdateMentorHelpTicketAsync(ticket));
    }

    public Task<List<MentorHelpTicket>> GetMentorHelpTicketsByPlayerAsync(Guid playerId)
    {
        return RunDbCommand(() => _db.GetMentorHelpTicketsByPlayerAsync(playerId));
    }

    public Task<List<MentorHelpTicket>> GetOpenMentorHelpTicketsAsync()
    {
        return RunDbCommand(() => _db.GetOpenMentorHelpTicketsAsync());
    }

    public Task<List<MentorHelpTicket>> GetAssignedMentorHelpTicketsAsync(Guid mentorId)
    {
        return RunDbCommand(() => _db.GetAssignedMentorHelpTicketsAsync(mentorId));
    }

    public Task AddMentorHelpMessageAsync(MentorHelpMessage message)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddMentorHelpMessageAsync(message));
    }

    public Task<List<MentorHelpMessage>> GetMentorHelpMessagesByTicketAsync(int ticketId)
    {
        return RunDbCommand(() => _db.GetMentorHelpMessagesByTicketAsync(ticketId));
    }

    public Task<List<MentorHelpTicket>> GetClosedMentorHelpTicketsAsync()
    {
        return RunDbCommand(() => _db.GetClosedMentorHelpTicketsAsync());
    }

    public Task AddTutorial(
        Guid player,
        ProtoId<TutorialSequencePrototype> tutorial,
        TimeSpan? accountAge = null)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddTutorial(player, tutorial, accountAge));
    }

    public Task<List<string>> GetTutorial(Guid player, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetTutorial(player, cancel));
    }

    public Task<bool> IsTutorialCompleted(Guid player, ProtoId<TutorialSequencePrototype> tutorial)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.IsTutorialCompleted(player, tutorial));
    }

    public Task<bool> RemoveTutorial(Guid player, ProtoId<TutorialSequencePrototype> tutorial)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.RemoveTutorial(player, tutorial));
    }

    public Task<List<TutorialCompletionMetrics>> GetTutorialCompletionMetricsAsync(
        TimeSpan newAccountThreshold,
        CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetTutorialCompletionMetricsAsync(newAccountThreshold, cancel));
    }

    public Task<int> PruneInvalidTutorialCompletionsAsync(
        IEnumerable<string> validTutorialIds,
        CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.PruneInvalidTutorialCompletionsAsync(validTutorialIds, cancel));
    }

    public Task<List<AudiencePlayer>> GetAudiencePlayersAsync(
        int serverId,
        DateTime since,
        CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetAudiencePlayersAsync(serverId, since, cancel));
    }

    public Task<List<NewPlayerConnection>> GetNewPlayerConnectionsAsync(
        int serverId,
        DateTime firstSeenFrom,
        DateTime firstSeenTo,
        CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() =>
            _db.GetNewPlayerConnectionsAsync(serverId, firstSeenFrom, firstSeenTo, cancel));
    }

    public Task<bool> TryAddNewPlayerOnboardingStepAsync(
        Guid player,
        int serverId,
        string step,
        DateTime reachedAt,
        CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() =>
            _db.TryAddNewPlayerOnboardingStepAsync(player, serverId, step, reachedAt, cancel));
    }
}
