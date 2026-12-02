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

builder.Services.AddMassTransit(x =>
    x.UsingRabbitMq((_, r) =>
    {
        r.Host(builder.Configuration["Rabbit:Host"] ?? "localhost", "/", h =>
        {
            h.Username(builder.Configuration["Rabbit:User"] ?? "guest");
            h.Password(builder.Configuration["Rabbit:Pass"] ?? "guest");
        });
    }));

var app = builder.Build();

app.MapPost("/ask", async (
    AskRequest req, TeacherConfig cfg, HistoryClient history,
    IPublishEndpoint pub, ILogger<Program> log) =>
{
    if (req.Subject != cfg.Subject)
        return Results.BadRequest($"This teacher serves {cfg.Subject}");

    IRule rule = cfg.Rule switch
    {
        "FixedRule" => new FixedRule { Result = cfg.FixedResult },
        "FifthyRule" => new FifthyRule { Seed = cfg.Seed },
        "ARule" => new ARule(),
        "ABRule" => new ABRule(),
        _ => throw new NotSupportedException(cfg.Rule),
    };

    var lesson = new Lesson(req.Subject, rule, cfg.A ?? req.Subject, cfg.B ?? req.Subject);
    var view = new HistoryBackedStudentView(req.SessionId, history);

    bool asked = rule.Decide(req.Day, view, lesson);

    await pub.Publish(new AskedEvent(req.SessionId, req.Day, req.Subject, asked));
    log.LogInformation("S={S} D={D} Subj={Subj} asked={A} skip={K}",
                       req.SessionId, req.Day, req.Subject, asked, req.WantsToSkip);

    return Results.Ok(new AskResponse(asked));
});

app.MapGet("/health", () => Results.Ok(new { ok = true, subject = cfg.Subject }));
app.Run();