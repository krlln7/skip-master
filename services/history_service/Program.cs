using Contracts;

using HistoryService;
using HistoryService.Database;

using MassTransit;

using Microsoft.EntityFrameworkCore;

using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHistoryDatabase(builder.Configuration);

builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<AskedEventConsumer>();
    x.UsingRabbitMq((context, rabbit) =>
    {
        rabbit.Host(builder.Configuration["Rabbit:Host"] ?? "localhost", "/", host =>
        {
            host.Username(builder.Configuration["Rabbit:User"] ?? "guest");
            host.Password(builder.Configuration["Rabbit:Pass"] ?? "guest");
        });

        rabbit.ReceiveEndpoint("history.events", endpoint =>
        {
            endpoint.PrefetchCount = 1;
            endpoint.ConcurrentMessageLimit = 1;
            endpoint.UseMessageRetry(retry => retry.Interval(5, TimeSpan.FromSeconds(1)));
            endpoint.ConfigureConsumer<AskedEventConsumer>(context);
        });
    });
});

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { ok = true }));

// day == day requested, not current simulation day
app.MapGet("/history/{sessionId:guid}/{day:int}/{subject:int}", async (
    Guid sessionId, int day, int subject, HistoryDbContext db, CancellationToken ct) =>
{
    if (subject < 0 || !Enum.IsDefined(typeof(Core.Subject), subject))
        return (IResult)Results.BadRequest(new { error = "Unknown subject" });

    if (day < 0)
        return (IResult)Results.Ok(new YesterdayResponse(null, null));

    bool completed = await db.DayCompletions.AsNoTracking().AnyAsync(
        item => item.SessionId == sessionId && item.Day == day, ct);
    if (!completed)
        return (IResult)Results.Conflict(new { error = "History for this day is not complete yet" });

    var result = await db.AskedEvents.AsNoTracking().FirstOrDefaultAsync(item =>
        item.SessionId == sessionId && item.Day == day && item.Subject == (Core.Subject)subject, ct);

    return (IResult)Results.Ok(new YesterdayResponse(result?.Asked, result?.Attended));
});

// student calls this after receiving responses from all teachers
app.MapPost("/days/{sessionId:guid}/{day:int}/complete", async (
    Guid sessionId,
    int day,
    int expected,
    IPublishEndpoint publisher,
    HistoryDbContext db,
    CancellationToken ct) =>
{
    if (day < 0)
        return (IResult)Results.BadRequest(new { error = "day must be non-negative" });

    if (expected < 1 || expected > Enum.GetValues<Core.Subject>().Length)
        return (IResult)Results.BadRequest(new { error = "expected must be between 1 and number of subjects" });

    bool alreadyCompleted = await db.DayCompletions.AsNoTracking().AnyAsync(
        item => item.SessionId == sessionId && item.Day == day, ct);

    if (!alreadyCompleted)
        await publisher.Publish(new DayCompletedEvent(sessionId, day, expected), ct);

    var deadline = DateTime.UtcNow.AddSeconds(25);
    while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
    {
        var completion = await db.DayCompletions.AsNoTracking().FirstOrDefaultAsync(
            item => item.SessionId == sessionId && item.Day == day, ct);

        if (completion is not null)
        {
            if (completion.ExpectedResults != expected || completion.StoredResults != expected)
                return (IResult)Results.Conflict(new { error = "Day was completed with an unexpected result count" });

            return (IResult)Results.Ok(new DayCompletionResponse(
                sessionId, day, completion.ExpectedResults, completion.StoredResults));
        }

        await Task.Delay(100, ct);
    }

    return (IResult)Results.StatusCode(StatusCodes.Status504GatewayTimeout);
});

app.MapPost("/sessions", async (CreateSessionRequest request, HistoryDbContext db, CancellationToken ct) =>
{
    if (request.SemesterDays < 1)
        return (IResult)Results.BadRequest(new { error = "SemesterDays must be positive" });

    try
    {
        _ = Core.TypesResolver.ResolveByName<Core.IStrategy>(request.StrategyName);
    }
    catch (InvalidOperationException exception)
    {
        return (IResult)Results.BadRequest(new { error = exception.Message });
    }

    var snapshots = Enum.GetValues<Core.Subject>().Select(subject =>
    {
        var lesson = new Core.Lesson(subject, new Core.TrueRandomSource());
        var (type, json) = Core.RuleSerialization.Serialize(lesson.rule, lesson);
        return new LessonSnapshot(
            (int)subject, type, json, (int)lesson.SubjectA, (int)lesson.SubjectB);
    }).ToArray();

    var sessionId = Guid.NewGuid();
    db.Sessions.Add(new SessionState
    {
        Id = sessionId,
        CurrentDay = 0,
        Satisfaction = 0,
        DroppedOut = false,
        Finished = false,
        StrategyName = request.StrategyName,
        SemesterDays = request.SemesterDays,
        LessonsJson = JsonSerializer.Serialize(snapshots)
    });

    await db.SaveChangesAsync(ct);
    return (IResult)Results.Created($"/sessions/{sessionId}", sessionId);
});

app.MapGet("/sessions/{id:guid}", async (Guid id, HistoryDbContext db, CancellationToken ct) =>
{
    var session = await db.Sessions.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id, ct);
    return session is null
        ? (IResult)Results.NotFound()
        : Results.Ok(new SessionStateDto(
            session.Id, session.CurrentDay, session.Satisfaction,
            session.DroppedOut, session.Finished, session.StrategyName));
});

app.MapGet("/sessions/{id:guid}/lessons", async (Guid id, HistoryDbContext db, CancellationToken ct) =>
{
    var session = await db.Sessions.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id, ct);
    return session is null
        ? (IResult)Results.NotFound()
        : Results.Content(session.LessonsJson, "application/json");
});

app.MapPut("/sessions/{id:guid}/state", async (
    Guid id, SessionStateDto state, HistoryDbContext db, CancellationToken ct) =>
{
    if (id != state.SessionId)
        return (IResult)Results.BadRequest(new { error = "Session ID mismatch" });

    var session = await db.Sessions.FirstOrDefaultAsync(item => item.Id == id, ct);
    if (session is null)
        return (IResult)Results.NotFound();

    session.CurrentDay = state.CurrentDay;
    session.Satisfaction = state.Satisfaction;
    session.DroppedOut = state.DroppedOut;
    session.Finished = state.Finished;
    await db.SaveChangesAsync(ct);
    return (IResult)Results.NoContent();
});

app.MapGet("/sessions/unfinished", async (HistoryDbContext db, CancellationToken ct) =>
    Results.Ok(await db.Sessions.AsNoTracking()
        .Where(session => !session.Finished && !session.DroppedOut)
        .OrderBy(session => session.CurrentDay)
        .Select(session => session.Id)
        .ToListAsync(ct)));

await app.Services.InitializeHistoryDatabaseAsync();

app.Run();