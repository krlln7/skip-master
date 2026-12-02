using Contracts;

using Core;

using MassTransit;

using TeacherService;

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration.GetSection("Teacher").Get<TeacherConfig>()
          ?? throw new InvalidOperationException("Teacher config missing");
builder.Services.AddSingleton(cfg);
builder.Services.AddHttpClient<HistoryClient>(c =>
    c.BaseAddress = new Uri(builder.Configuration["History:Url"] ?? "http://localhost:5001"));
builder.Services.AddMassTransit(x => x.UsingRabbitMq((_, r) =>
{
    r.Host(builder.Configuration["Rabbit:Host"] ?? "localhost", "/", h =>
    {
        h.Username(builder.Configuration["Rabbit:User"] ?? "guest");
        h.Password(builder.Configuration["Rabbit:Pass"] ?? "guest");
    });
}));

var app = builder.Build();

app.MapPost("/ask", async (AskRequest req, TeacherConfig teacher, HistoryClient history,
    IPublishEndpoint publisher, ILogger<Program> log, CancellationToken ct) =>
{
    if (req.Subject != teacher.Subject)
        return Results.BadRequest($"This teacher serves {teacher.Subject}");
    if (req.Day < 0) return Results.BadRequest("Day must be positive");

    // student has already completed and flushed the previous day before
    var previous = req.Day == 0
        ? Enum.GetValues<Subject>().ToDictionary(s => s, _ => (bool?)null)
        : await history.GetDayAsync(req.SessionId, req.Day - 1, ct);
    var view = new HistoryBackedStudentView(previous);

    var snapshot = await history.GetLessonAsync(req.SessionId, req.Subject, ct);
    var (rule, subjectA, subjectB) = RuleSerialization.Deserialize(
        snapshot.RuleType, snapshot.ParamsJson, req.Subject);
    var lesson = new Lesson(req.Subject, rule, subjectA, subjectB);
    bool asked = rule.Decide(req.Day, view, lesson);

    await publisher.Publish(new AskedEvent(req.SessionId, req.Day, req.Subject, asked), ct);
    log.LogInformation("Session={Session} Day={Day} Subject={Subject} Asked={Asked} WantsToSkip={Skip}",
        req.SessionId, req.Day, req.Subject, asked, req.WantsToSkip);
    return Results.Ok(new AskResponse(asked));
});

app.MapGet("/health", () => Results.Ok(new { ok = true, subject = cfg.Subject }));
app.Run();
