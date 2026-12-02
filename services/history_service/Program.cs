using Contracts;

using HistoryService;

using MassTransit;

using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<HistoryDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Postgres")));

builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<AskedEventConsumer>();
    x.UsingRabbitMq((ctx, cfg) =>
    {
        cfg.Host(builder.Configuration["Rabbit:Host"] ?? "localhost", "/", h =>
        {
            h.Username(builder.Configuration["Rabbit:User"] ?? "guest");
            h.Password(builder.Configuration["Rabbit:Pass"] ?? "guest");
        });
        cfg.ReceiveEndpoint("history.asked", e =>
        {
            e.ConfigureConsumer<AskedEventConsumer>(ctx);
            e.PrefetchCount = 16;
            e.UseMessageRetry(r => r.Interval(3, TimeSpan.FromMilliseconds(200)));
        });
    });
});

var app = builder.Build();

app.MapGet("/history/{sessionId:guid}/{day:int}/{subject:int}",
    async (Guid sessionId, int day, int subject, HistoryDbContext db) =>
{
    var ev = await db.AskedEvents.FirstOrDefaultAsync(x =>
        x.SessionId == sessionId && x.Day == day && x.Subject == (Core.Subject)subject);
    return Results.Ok(new YesterdayResponse(ev?.Asked));
});

app.MapPost("/flush/{sessionId:guid}/{day:int}",
    async (Guid sessionId, int day, int expected, HistoryDbContext db, ILogger<Program> log) =>
{
    var deadline = DateTime.UtcNow.AddSeconds(10);
    while (DateTime.UtcNow < deadline)
    {
        var count = await db.AskedEvents
            .CountAsync(x => x.SessionId == sessionId && x.Day == day);
        if (count >= expected)
        {
            log.LogInformation("Flush OK: {S}/{D} count={C}", sessionId, day, count);
            return Results.Ok(new { flushed = true, count });
        }
        await Task.Delay(50);
    }
    log.LogWarning("Flush TIMEOUT: {S}/{D}", sessionId, day);
    return Results.StatusCode(504);
});

app.MapPost("/sessions", async (CreateSessionRequest req, HistoryDbContext db) =>
{
    var id = Guid.NewGuid();
    db.Sessions.Add(new SessionState
    {
        Id = id,
        CurrentDay = 0,
        Satisfaction = 0,
        DroppedOut = false,
        Finished = false,
        StrategyName = req.StrategyName,
        SemesterDays = req.SemesterDays,
        LessonsJson = req.LessonsJson,
    });
    await db.SaveChangesAsync();
    return Results.Created($"/sessions/{id}", id);
});

app.MapGet("/sessions/{id:guid}", async (Guid id, HistoryDbContext db) =>
{
    var s = await db.Sessions.FindAsync(id);
    return s is null ? Results.NotFound()
        : Results.Ok(new SessionStateDto(s.Id, s.CurrentDay, s.Satisfaction,
                                         s.DroppedOut, s.Finished, s.StrategyName));
});

app.MapGet("/sessions/{id:guid}/lessons", async (Guid id, HistoryDbContext db) =>
{
    var s = await db.Sessions.FindAsync(id);
    return s is null ? Results.NotFound() : Results.Ok(s.LessonsJson);
});

app.MapPut("/sessions/{id:guid}/state",
    async (Guid id, SessionStateDto st, HistoryDbContext db) =>
{
    var s = await db.Sessions.FindAsync(id);
    if (s is null) return Results.NotFound();
    s.CurrentDay = st.CurrentDay;
    s.Satisfaction = st.Satisfaction;
    s.DroppedOut = st.DroppedOut;
    s.Finished = st.Finished;
    await db.SaveChangesAsync();
    return Results.NoContent();
});

app.MapGet("/sessions/unfinished", async (HistoryDbContext db) =>
{
    var ids = await db.Sessions
        .Where(s => !s.Finished && !s.DroppedOut)
        .OrderByDescending(s => s.Id)
        .Select(s => s.Id)
        .ToListAsync();
    return Results.Ok(ids);
});

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<HistoryDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.Run();