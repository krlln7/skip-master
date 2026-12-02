using Contracts;

using MassTransit;

using Microsoft.EntityFrameworkCore;

namespace HistoryService;

public class AskedEventConsumer : IConsumer<AskedEvent>, IConsumer<DayCompletedEvent>
{
    private readonly HistoryDbContext _db;
    private readonly ILogger<AskedEventConsumer> _log;

    public AskedEventConsumer(HistoryDbContext db, ILogger<AskedEventConsumer> log)
        => (_db, _log) = (db, log);

    public async Task Consume(ConsumeContext<AskedEvent> ctx)
    {
        var message = ctx.Message;
        var existing = await _db.AskedEvents.FirstOrDefaultAsync(e =>
            e.SessionId == message.SessionId &&
            e.Day == message.Day &&
            e.Subject == message.Subject,
            ctx.CancellationToken);

        if (existing is not null)
        {
            if (existing.Asked != message.Asked || existing.Attended != message.Attended)
                throw new InvalidOperationException(
                    $"Conflicting duplicate result for {message.SessionId}/{message.Day}/{message.Subject}");
            return;
        }

        _db.AskedEvents.Add(new AskedEventEntity
        {
            SessionId = message.SessionId,
            Day = message.Day,
            Subject = message.Subject,
            Asked = message.Asked,
            Attended = message.Attended
        });

        await _db.SaveChangesAsync(ctx.CancellationToken);
        _log.LogInformation(
            "Stored result {Session}/{Day}/{Subject}: Asked={Asked}, Attended={Attended}",
            message.SessionId, message.Day, message.Subject, message.Asked, message.Attended);
    }

    public async Task Consume(ConsumeContext<DayCompletedEvent> ctx)
    {
        var message = ctx.Message;
        var existing = await _db.DayCompletions.FindAsync(
            new object[] { message.SessionId, message.Day }, ctx.CancellationToken);

        if (existing is not null)
        {
            if (existing.ExpectedResults != message.ExpectedResults)
                throw new InvalidOperationException("Duplicate day-completion event has a different expected count");
            return;
        }

        var count = await _db.AskedEvents.CountAsync(e =>
            e.SessionId == message.SessionId && e.Day == message.Day,
            ctx.CancellationToken);

        if (count != message.ExpectedResults)
            throw new InvalidOperationException(
                $"Day barrier mismatch: expected {message.ExpectedResults}, stored {count}");

        _db.DayCompletions.Add(new DayCompletionEntity
        {
            SessionId = message.SessionId,
            Day = message.Day,
            ExpectedResults = message.ExpectedResults,
            StoredResults = count,
            CompletedAtUtc = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ctx.CancellationToken);
        _log.LogInformation("Day barrier completed {Session}/{Day}: {Count}",
            message.SessionId, message.Day, count);
    }
}