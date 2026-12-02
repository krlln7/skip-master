using Core;

namespace Contracts;

public record AskRequest(Guid SessionId, int Day, Subject Subject, bool WantsToSkip);
public record AskResponse(bool Asked);

// only after student has received successful responses from every teacher
public record DayCompletedEvent(Guid SessionId, int Day, int ExpectedResults);
public record DayCompletionResponse(Guid SessionId, int Day, int ExpectedResults, int StoredResults);
public record AskedEvent(
    Guid SessionId,
    int Day,
    Subject Subject,
    bool Asked,
    bool Attended);
public record YesterdayResponse(bool? Asked, bool? Attended);

public record SessionStateDto(
    Guid SessionId, int CurrentDay, double Satisfaction,
    bool DroppedOut, bool Finished, string StrategyName);

public record CreateSessionRequest(int SemesterDays, string StrategyName, string LessonsJson);

public record LessonSnapshot(int Subject, string RuleType, string ParamsJson, int A, int B);