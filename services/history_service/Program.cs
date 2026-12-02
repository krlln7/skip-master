using Contracts;

using HistoryService;

using MassTransit;

using Microsoft.EntityFrameworkCore;

using System.Text.Json;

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
        cfg.ReceiveEndpoint("history.events", e =>
        {
            e.PrefetchCount = 1;
            e.ConcurrentMessageLimit = 1;
            e.UseMessageRetry(r => r.Interval(5, TimeSpan.FromSeconds(1)));
            e.ConfigureConsumer<AskedEventConsumer>(ctx);
        });
    });
});

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { ok = true }));

// day == day being queried, not the current day
app.MapGet("/history/{sessionId:guid}/{day:int}/{subject:int}",
    async (Guid sessionId, int day, int subject, HistoryDbContext db) =>
    {
        if (day < 0) return Results.Ok(new YesterdayResponse(null));
        bool complete = await db.DayCompletions.AnyAsync(x => x.SessionId == sessionId && x.Day == day);
        if (!complete) return Results.Conflict(new { error = "History for this day is not complete yet" });
        var ev = await db.AskedEvents.AsNoTracking().FirstOrDefaultAsync(x =>
            x.SessionId == sessionId && x.Day == day && x.Subject == (Core.Subject)subject);
        return Results.Ok(new YesterdayResponse(ev?.Asked));
    });

// called after student has received every teacher response in the day
app.MapPost("/days/{sessionId:guid}/{day:int}/complete",
    async (Guid sessionId, int day, int expected, IPublishEndpoint publisher,
           HistoryDbContext db, CancellationToken ct) =>
    {
        if (expected < 1 || expected > Enum.GetValues<Core.Subject>().Length)
            return Results.BadRequest(new { error = "expected must be between 1 and number of subjects" });

        bool already = await db.DayCompletions.AnyAsync(x => x.SessionId == sessionId && x.Day == day, ct);
        if (!already)
            await publisher.Publish(new DayCompletedEvent(sessionId, day, expected), ct);

        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            var done = await db.DayCompletions.AsNoTracking()
                .FirstOrDefaultAsync(x => x.SessionId == sessionId && x.Day == day, ct);
            if (done is not null)
            {
                if (done.ExpectedResults != expected)
                    return Results.Conflict(new { error = "Day was already completed with a different expected count" });
                return Results.Ok(new DayCompletionResponse(sessionId, day, done.ExpectedResults, done.StoredResults));
            }
            await Task.Delay(100, ct);
        }
        return Results.StatusCode(StatusCodes.Status504GatewayTimeout);
    });

app.MapPost("/sessions", async (CreateSessionRequest req, HistoryDbContext db) =>
{
    var snapshots = Enum.GetValues<Core.Subject>().Select(subject =>
    {
        var lesson = new Core.Lesson(subject, new Core.TrueRandomSource());
        var (type, json) = Core.RuleSerialization.Serialize(lesson.rule, lesson);
        return new LessonSnapshot((int)subject, type, json,
            (int)lesson.SubjectA, (int)lesson.SubjectB);
    }).ToArray();
    var lessonsJson = JsonSerializer.Serialize(snapshots);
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
        LessonsJson = lessonsJson
    });
    await db.SaveChangesAsync();
    return Results.Created($"/sessions/{id}", id);
});

app.MapGet("/sessions/{id:guid}", async (Guid id, HistoryDbContext db) =>
{
    var s = await db.Sessions.FindAsync(id);
    return s is null ? Results.NotFound() : Results.Ok(new SessionStateDto(
        s.Id, s.CurrentDay, s.Satisfaction, s.DroppedOut, s.Finished, s.StrategyName));
});

app.MapGet("/sessions/{id:guid}/lessons", async (Guid id, HistoryDbContext db) =>
{
    var s = await db.Sessions.FindAsync(id);
    return s is null ? Results.NotFound() : Results.Content(s.LessonsJson, "application/json");
});

app.MapPut("/sessions/{id:guid}/state", async (Guid id, SessionStateDto st, HistoryDbContext db) =>
{
    var s = await db.Sessions.FindAsync(id);
    if (s is null) return Results.NotFound();
    s.CurrentDay = st.CurrentDay; s.Satisfaction = st.Satisfaction;
    s.DroppedOut = st.DroppedOut; s.Finished = st.Finished;
    await db.SaveChangesAsync();
    return Results.NoContent();
});

app.MapGet("/sessions/unfinished", async (HistoryDbContext db) =>
    Results.Ok(await db.Sessions.Where(s => !s.Finished && !s.DroppedOut)
        .OrderByDescending(s => s.Id).Select(s => s.Id).ToListAsync()));

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<HistoryDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.Run();