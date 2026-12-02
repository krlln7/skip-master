using Contracts;

using MassTransit;

using Microsoft.EntityFrameworkCore;

namespace HistoryService;

public class AskedEventConsumer : IConsumer<AskedEvent>
{
    private readonly HistoryDbContext _db;
    private readonly ILogger<AskedEventConsumer> _log;

    public AskedEventConsumer(HistoryDbContext db, ILogger<AskedEventConsumer> log)
        => (_db, _log) = (db, log);

    public async Task Consume(ConsumeContext<AskedEvent> ctx)
    {
        var m = ctx.Message;
        var dup = await _db.AskedEvents
            .AnyAsync(e => e.SessionId == m.SessionId && e.Day == m.Day && e.Subject == m.Subject);
        if (dup) { return; }

        _db.AskedEvents.Add(new AskedEventEntity
        {
            SessionId = m.SessionId,
            Day = m.Day,
            Subject = m.Subject,
            Asked = m.Asked,
        });
        await _db.SaveChangesAsync();
        _log.LogInformation("Stored result {Session}/{Day}/{Subject}={Asked}",
            m.SessionId, m.Day, m.Subject, m.Asked);
    }
    public async Task Consume(ConsumeContext<DayCompletedEvent> ctx)
    {
        var m = ctx.Message;
        var existing = await _db.DayCompletions.FindAsync(m.SessionId, m.Day);
        if (existing is not null) return;

        int count = await _db.AskedEvents.CountAsync(e =>
            e.SessionId == m.SessionId && e.Day == m.Day);
        if (count < m.ExpectedResults)
            throw new InvalidOperationException(
                $"Day barrier arrived too early: expected {m.ExpectedResults}, stored {count}");

        _db.DayCompletions.Add(new DayCompletionEntity
        {
            SessionId = m.SessionId,
            Day = m.Day,
            ExpectedResults = m.ExpectedResults,
            StoredResults = count,
            CompletedAtUtc = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();
        _log.LogInformation("Day barrier completed {Session}/{Day}: {Count}", m.SessionId, m.Day, count);
    }
}