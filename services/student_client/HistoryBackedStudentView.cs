using Contracts;

using Core;

namespace StudentClient;

public sealed class HistoryBackedStudentView : IReadOnlyStudentHistory
{
    private readonly IReadOnlyDictionary<Subject, YesterdayResponse> _previousDay;

    public HistoryBackedStudentView(
        IReadOnlyDictionary<Subject, YesterdayResponse> previousDay)
        => _previousDay = previousDay;

    public bool Attended(int day, Subject subject)
    {
        if (day < 0 || !_previousDay.TryGetValue(subject, out var result))
            return false;

        return result.Attended ?? false;
    }

    public bool? WasAsked(int day, Subject subject)
    {
        if (day < 0 || !_previousDay.TryGetValue(subject, out var result))
            return null;

        return result.Asked;
    }
}

