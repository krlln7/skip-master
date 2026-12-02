using System.Text.Json;

using Contracts;

using Core;

using Microsoft.Extensions.Configuration;

using StudentClient;

var config = new ConfigurationBuilder()
    .AddJsonFile("appsettings.json")
    .AddEnvironmentVariables()
    .Build();

var historyBase = config["History:Url"] ?? "http://localhost:5001";
var teacherUrls = config.GetSection("Teachers").Get<string[]>()
                   ?? throw new InvalidOperationException("Teachers not configured");
var strategyName = config["Student:Strategy"] ?? "NoSkipStrategy";
var semesterDays = int.Parse(config["Student:SemesterDays"] ?? "20");
var delayMs = int.Parse(config["Student:DelayMs"] ?? "500");
var mode = config["Student:Mode"] ?? "New";

var historyHttp = new HttpClient { BaseAddress = new Uri(historyBase) };
var historyClient = new HistoryClient(historyHttp);

var teacherHttp = teacherUrls.Select(u => new HttpClient { BaseAddress = new Uri(u) }).ToArray();
var teacherClient = new TeacherClient(teacherHttp);

Guid sessionId;
SessionStateDto state;
string lessonsJson;

if (mode == "Continue" && await historyClient.GetUnfinishedAsync() is { Count: > 0 } unfinished)
{
    sessionId = unfinished[0];
    state = await historyClient.GetSessionAsync(sessionId);
    lessonsJson = await historyClient.GetLessonsAsync(sessionId);
    Console.WriteLine($"Resume {sessionId} at day {state.CurrentDay}");
}
else
{
    var lessons = Enum.GetValues<Subject>()
        .Select(s => new Lesson(s, new TrueRandomSource()))
        .ToArray();

    lessonsJson = JsonSerializer.Serialize(lessons.Select(l =>
    {
        var (type, json) = RuleSerialization.Serialize(l.rule, l);
        return new LessonSnapshot((int)l.Subject, type, json, (int)l.SubjectA, (int)l.SubjectB);
    }).ToArray());

    sessionId = await historyClient.CreateSessionAsync(semesterDays, strategyName, lessonsJson);
    state = await historyClient.GetSessionAsync(sessionId);
    Console.WriteLine($"New session {sessionId}");
}

IStrategy strategy = strategyName switch
{
    "NoSkipStrategy" => new NoSkipStrategy(),
    "OneSkipStrategy" => new OneSkipStrategy(),
    _ => throw new NotSupportedException(strategyName)
};

double satisfaction = state.Satisfaction;
bool droppedOut = state.DroppedOut;
bool finished = state.Finished;
int startDay = state.CurrentDay;

var lessonsRestored = JsonSerializer.Deserialize<LessonSnapshot[]>(lessonsJson)!
    .Select(snap =>
    {
        var (rule, a, b) = RuleSerialization.Deserialize(snap.RuleType, snap.ParamsJson, (Subject)snap.Subject);
        return new Lesson((Subject)snap.Subject, rule, a, b);
    }).ToArray();

for (int day = startDay; day < semesterDays && !droppedOut && !finished; day++)
{
    Console.WriteLine($"\n=== Day {day} ===");
    satisfaction += 1;    // pirojok

    var view = new HistoryBackedStudentView(sessionId, historyHttp);
    var decisions = strategy.DecideDay(day, view);

    int called = 0;
    for (int s = 0; s < decisions.Length; s++)
    {
        var subject = (Subject)s;
        bool attend = decisions[s];
        bool skip = !attend;

        if (skip) satisfaction += 1;

        bool asked = await teacherClient.AskAsync(s, sessionId, day, wantsToSkip: skip);
        called++;

        Console.WriteLine($"  {subject}: attend={attend} asked={asked} sat={satisfaction}");

        if (asked && skip)
        {
            Console.WriteLine(" -> DROPOUT");
            satisfaction = 0;
            droppedOut = true;
            break;
        }
    }

    await historyClient.FlushAsync(sessionId, day, expected: called);

    bool dayDone = day + 1 >= semesterDays;
    await historyClient.UpdateStateAsync(new SessionStateDto(
        sessionId, day + 1, satisfaction, droppedOut, dayDone, strategyName));

    if (droppedOut || dayDone)
    {
        Console.WriteLine($"\nFinished: droppedOut={droppedOut}, day={day + 1}");
        break;
    }

    await Task.Delay(delayMs);
}