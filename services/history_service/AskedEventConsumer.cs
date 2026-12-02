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
        if (dup) { _log.LogDebug("Dup ignored: {M}", m); return; }

        _db.AskedEvents.Add(new AskedEventEntity
        {
            SessionId = m.SessionId,
            Day = m.Day,
            Subject = m.Subject,
            Asked = m.Asked,
        });
        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateException) { }
    }
}