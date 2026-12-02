using Contracts;

using Core;

using Microsoft.Extensions.Configuration;

using StudentClient;

var config = new ConfigurationBuilder()
    .AddJsonFile("appsettings.json", optional: false)
    .AddEnvironmentVariables()
    .Build();

var historyBase = config["History:Url"] ?? "http://localhost:5001";
var teacherUrls = config.GetSection("Teachers").Get<string[]>()
    ?? throw new InvalidOperationException("Teachers not configured");
if (teacherUrls.Length != Enum.GetValues<Subject>().Length)
    throw new InvalidOperationException("Exactly one teacher URL must be configured per subject");

var strategyName = config["Student:Strategy"] ?? "NoSkipStrategy";
var semesterDays = int.Parse(config["Student:SemesterDays"] ?? "100");
var delayMs = int.Parse(config["Student:DelayMs"] ?? "300");
var mode = config["Student:Mode"] ?? "New";

using var historyHttp = new HttpClient
{
    BaseAddress = new Uri(historyBase),
    Timeout = TimeSpan.FromSeconds(30)
};
var history = new HistoryClient(historyHttp);

using var teacherClient = new TeacherClient([.. teacherUrls.Select(url =>
    new HttpClient { BaseAddress = new Uri(url), Timeout = TimeSpan.FromSeconds(30) })]);

Guid sessionId;
SessionStateDto state;
var unfinished = mode.Equals("Continue", StringComparison.OrdinalIgnoreCase)
    ? await history.GetUnfinishedAsync()
    : new List<Guid>();

if (unfinished.Count > 0)
{
    sessionId = unfinished[0];
    state = await history.GetSessionAsync(sessionId);
    strategyName = state.StrategyName;
    Console.WriteLine($"Resume {sessionId} at day {state.CurrentDay}");
}
else
{
    sessionId = await history.CreateSessionAsync(semesterDays, strategyName, "[]");
    state = await history.GetSessionAsync(sessionId);
    Console.WriteLine($"New session {sessionId}");
}

IStrategy strategy = TypesResolver.CreateByName<IStrategy>(strategyName);

double satisfaction = state.Satisfaction;
bool droppedOut = state.DroppedOut;
bool finished = state.Finished;

for (int day = state.CurrentDay; day < semesterDays && !droppedOut && !finished; day++)
{
    Console.WriteLine($"\n=== Day {day} ===");
    satisfaction += 1; // pirojok

    IReadOnlyDictionary<Subject, YesterdayResponse> previous = day == 0
        ? Enum.GetValues<Subject>().ToDictionary(
            subject => subject,
            _ => new YesterdayResponse(null, null))
        : await history.GetDayAsync(sessionId, day - 1);

    var decisions = strategy.DecideDay(day, new HistoryBackedStudentView(previous));
    if (decisions.Length != Enum.GetValues<Subject>().Length)
        throw new InvalidOperationException(
            $"Strategy {strategy.GetType().Name} returned {decisions.Length} decisions; expected {Enum.GetValues<Subject>().Length}");

    int called = 0;
    for (int i = 0; i < decisions.Length; i++)
    {
        var subject = (Subject)i;
        bool attend = decisions[i];
        bool skip = !attend;
        if (skip) satisfaction += 1;

        bool asked = await teacherClient.AskAsync(i, sessionId, day, skip);
        called++;
        Console.WriteLine($"  {subject}: attend={attend} asked={asked} satisfaction={satisfaction}");

        if (asked && skip)
        {
            Console.WriteLine(" -> DROPOUT!!!");
            satisfaction = 0;
            droppedOut = true;
            break;
        }
    }

    await history.CompleteDayAsync(sessionId, day, called);

    bool semesterDone = day + 1 >= semesterDays;
    await history.UpdateStateAsync(new SessionStateDto(
        sessionId, day + 1, satisfaction, droppedOut, semesterDone, strategyName));

    if (droppedOut || semesterDone)
    {
        Console.WriteLine($"\nFinished: droppedOut={droppedOut}, day={day + 1}, satisfaction={satisfaction}");
        break;
    }

    await Task.Delay(delayMs);
}