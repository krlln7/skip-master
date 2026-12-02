using Contracts;

using Core;

using MassTransit;

using TeacherService;

var builder = WebApplication.CreateBuilder(args);
var teacherConfig = builder.Configuration.GetSection("Teacher").Get<TeacherConfig>()
    ?? throw new InvalidOperationException("Teacher config missing");
builder.Services.AddSingleton(teacherConfig);

builder.Services.AddHttpClient<HistoryClient>(client =>
    client.BaseAddress = new Uri(builder.Configuration["History:Url"] ?? "http://localhost:5001"));

builder.Services.AddMassTransit(x => x.UsingRabbitMq((_, rabbit) =>
{
    rabbit.Host(builder.Configuration["Rabbit:Host"] ?? "localhost", "/", host =>
    {
        host.Username(builder.Configuration["Rabbit:User"] ?? "guest");
        host.Password(builder.Configuration["Rabbit:Pass"] ?? "guest");
    });
}));

var app = builder.Build();

app.MapPost("/ask", async (
    AskRequest request,
    TeacherConfig teacher,
    HistoryClient history,
    IPublishEndpoint publisher,
    ILogger<Program> logger,
    CancellationToken ct) =>
{
    if (request.Subject != teacher.Subject)
        return Results.BadRequest($"This teacher serves {teacher.Subject}");
    if (request.Day < 0)
        return Results.BadRequest("Day must be non-negative");

    // previous day is readable only after History Service has marked it complete.
    var previousDay = request.Day == 0
        ? Enum.GetValues<Subject>().ToDictionary(
            subject => subject,
            _ => new YesterdayResponse(null, null))
        : await history.GetDayAsync(request.SessionId, request.Day - 1, ct);

    var historyView = new HistoryBackedStudentView(previousDay);
    var snapshot = await history.GetLessonAsync(request.SessionId, request.Subject, ct);
    var (rule, subjectA, subjectB) = RuleSerialization.Deserialize(
        snapshot.RuleType, snapshot.ParamsJson, request.Subject);
    var lesson = new Lesson(request.Subject, rule, subjectA, subjectB);

    bool asked = rule.Decide(request.Day, historyView, lesson);
    bool attended = !request.WantsToSkip;

    await publisher.Publish(
        new AskedEvent(request.SessionId, request.Day, request.Subject, asked, attended), ct);

    logger.LogInformation(
        "Session={Session} Day={Day} Subject={Subject} Asked={Asked} Attended={Attended}",
        request.SessionId, request.Day, request.Subject, asked, attended);

    return Results.Ok(new AskResponse(asked));
});

app.MapGet("/health", () => Results.Ok(new { ok = true, subject = teacherConfig.Subject }));
app.Run();

